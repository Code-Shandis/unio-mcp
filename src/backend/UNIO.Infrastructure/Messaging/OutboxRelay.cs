using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using UNIO.Contracts;
using UNIO.Infrastructure.Persistence;
using UNIO.Messaging;

namespace UNIO.Infrastructure.Messaging;

/// <summary>
/// Control-plane worker: drains the outbox to RabbitMQ with publisher confirms. At-least-once delivery
/// (a crash between confirm and mark leaves the row to be republished with the SAME MessageId, which the runtime inbox deduplicates).
/// If the broker is down, rows simply accumulate and the relay backs off — the API is never affected.
/// </summary>
public sealed class OutboxRelayService(IServiceScopeFactory scopes, IOptions<MessagingOptions> options, ILogger<OutboxRelayService> log) : BackgroundService
{
    private const int Batch = 50;
    private static readonly TimeSpan Idle = TimeSpan.FromMilliseconds(500);

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        var o = options.Value;
        if (string.IsNullOrWhiteSpace(o.SigningKey)) throw new InvalidOperationException("Messaging:SigningKey is required.");
        var backoff = TimeSpan.FromSeconds(1);

        while (!stop.IsCancellationRequested)
        {
            try
            {
                await using var conn = await RabbitTopology.Factory(o).CreateConnectionAsync(stop);
                await using var ch = await conn.CreateChannelAsync(new CreateChannelOptions(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true), stop);
                await RabbitTopology.DeclareAsync(ch, stop);
                backoff = TimeSpan.FromSeconds(1);
                log.LogInformation("Outbox relay connected");

                while (!stop.IsCancellationRequested)
                {
                    var sent = await DrainOnceAsync(ch, o.SigningKey, stop);
                    if (sent == 0) await Task.Delay(Idle, stop);
                }
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
            catch (Exception ex)
            {
                log.LogWarning(ex, "Outbox relay failed; retrying in {Delay}s (outbox keeps accumulating)", backoff.TotalSeconds);
                try { await Task.Delay(backoff, stop); } catch (OperationCanceledException) { }
                backoff = TimeSpan.FromSeconds(Math.Min(backoff.TotalSeconds * 2, 30));
            }
        }
    }

    public async Task<int> DrainOnceAsync(IChannel ch, string signingKey, CancellationToken ct)
    {
        using var strategyScope = scopes.CreateScope();
        var strategy = strategyScope.ServiceProvider.GetRequiredService<UnioDbContext>().Database.CreateExecutionStrategy();
        // Retrying execution strategy requires user transactions to run inside ExecuteAsync; fresh scope/context per attempt.
        return await strategy.ExecuteAsync(async token =>
        {
            using var scope = scopes.CreateScope();
            return await DrainBatchAsync(scope.ServiceProvider.GetRequiredService<UnioDbContext>(), ch, signingKey, token);
        }, ct);
    }

    private static async Task<int> DrainBatchAsync(UnioDbContext db, IChannel ch, string signingKey, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var rows = await db.Set<OutboxMessage>()
            .FromSqlRaw("SELECT * FROM outbox_message WHERE published_at IS NULL ORDER BY occurred_at, id LIMIT {0} FOR UPDATE SKIP LOCKED", Batch)
            .ToListAsync(ct);
        if (rows.Count == 0) return 0;

        foreach (var m in rows)
        {
            var envelope = new MessageEnvelope(m.Id, m.Type, m.Version, m.TenantId, m.CorrelationId, m.TraceParent, m.OccurredAt,
                JsonSerializer.Deserialize<JsonElement>(m.Payload));
            var body = JsonSerializer.SerializeToUtf8Bytes(envelope, EnvelopeJson.Options);
            var props = new BasicProperties
            {
                MessageId = m.Id.ToString(), CorrelationId = m.CorrelationId, Type = m.Type, ContentType = "application/json",
                DeliveryMode = DeliveryModes.Persistent, Timestamp = new AmqpTimestamp(m.OccurredAt.ToUnixTimeSeconds()),
                Headers = new Dictionary<string, object?>
                {
                    [MessageSigner.Header] = MessageSigner.Sign(body, signingKey),
                    ["traceparent"] = m.TraceParent, ["x-unio-version"] = m.Version,
                },
            };
            try
            {
                await ch.BasicPublishAsync(Topology.ControlExchange, m.RoutingKey, mandatory: true, props, body, ct);
                m.PublishedAt = DateTimeOffset.UtcNow;
            }
            catch (Exception ex)
            {
                m.Attempts++; m.LastError = ex.Message.Length > 500 ? ex.Message[..500] : ex.Message;
                await db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
                throw; // reconnect + backoff in the outer loop; remaining rows stay unpublished and ordered
            }
        }
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return rows.Count;
    }
}
