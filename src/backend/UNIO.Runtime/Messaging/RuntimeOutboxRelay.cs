using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using UNIO.Contracts;
using UNIO.Messaging;
using UNIO.Runtime.Persistence;

namespace UNIO.Runtime.Messaging;

/// <summary>
/// Runtime -> Control: drains the runtime outbox (config acks) to RabbitMQ with publisher confirms. At-least-once; the Control inbox
/// deduplicates by MessageId. If the broker or Control is down, acks accumulate and the runtime keeps executing.
/// </summary>
public sealed class RuntimeOutboxRelay(IDbContextFactory<RuntimeDbContext> dbs, IOptions<MessagingOptions> options, ILogger<RuntimeOutboxRelay> log) : BackgroundService
{
    private const int Batch = 50;

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        var o = options.Value;
        var backoff = TimeSpan.FromSeconds(1);
        while (!stop.IsCancellationRequested)
        {
            try
            {
                await using var conn = await RabbitTopology.Factory(o).CreateConnectionAsync(stop);
                await using var ch = await conn.CreateChannelAsync(new CreateChannelOptions(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true), stop);
                await RabbitTopology.DeclareAsync(ch, stop);
                backoff = TimeSpan.FromSeconds(1);
                while (!stop.IsCancellationRequested)
                    if (await DrainOnceAsync(ch, o.SigningKey, stop) == 0) await Task.Delay(500, stop);
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
            catch (Exception ex)
            {
                log.LogWarning(ex, "Runtime outbox relay failed; retrying in {Delay}s (acks keep accumulating)", backoff.TotalSeconds);
                try { await Task.Delay(backoff, stop); } catch (OperationCanceledException) { }
                backoff = TimeSpan.FromSeconds(Math.Min(backoff.TotalSeconds * 2, 30));
            }
        }
    }

    private async Task<int> DrainOnceAsync(IChannel ch, string key, CancellationToken ct)
    {
        await using var strategyDb = await dbs.CreateDbContextAsync(ct);
        return await strategyDb.Database.CreateExecutionStrategy().ExecuteAsync(async token =>
        {
            await using var db = await dbs.CreateDbContextAsync(token);
            await using var tx = await db.Database.BeginTransactionAsync(token);
            var rows = await db.Outbox
                .FromSqlRaw("SELECT * FROM runtime.outbox_message WHERE published_at IS NULL ORDER BY occurred_at, id LIMIT {0} FOR UPDATE SKIP LOCKED", Batch)
                .ToListAsync(token);
            if (rows.Count == 0) return 0;

            foreach (var m in rows)
            {
                var env = new MessageEnvelope(m.Id, m.Type, m.Version, m.TenantId, m.CorrelationId, null, m.OccurredAt, JsonSerializer.Deserialize<JsonElement>(m.Payload));
                await RuntimePublisher.PublishAsync(ch, env, m.RoutingKey, key, token, onFailure: async ex =>
                {
                    m.Attempts++; m.LastError = ex.Message.Length > 500 ? ex.Message[..500] : ex.Message;
                    await db.SaveChangesAsync(token); await tx.CommitAsync(token);
                });
                m.PublishedAt = DateTimeOffset.UtcNow;
            }
            await db.SaveChangesAsync(token);
            await tx.CommitAsync(token);
            return rows.Count;
        }, ct);
    }
}

internal static class RuntimePublisher
{
    public static async Task PublishAsync(IChannel ch, MessageEnvelope env, string routingKey, string signingKey, CancellationToken ct, Func<Exception, Task>? onFailure = null)
    {
        var body = JsonSerializer.SerializeToUtf8Bytes(env, EnvelopeJson.Options);
        var props = new BasicProperties
        {
            MessageId = env.MessageId.ToString(), CorrelationId = env.CorrelationId, Type = env.Type, ContentType = "application/json",
            DeliveryMode = DeliveryModes.Persistent, Timestamp = new AmqpTimestamp(env.OccurredAt.ToUnixTimeSeconds()),
            Headers = new Dictionary<string, object?> { [MessageSigner.Header] = MessageSigner.Sign(body, signingKey), ["x-unio-version"] = env.Version },
        };
        try { await ch.BasicPublishAsync(Topology.RuntimeExchange, routingKey, mandatory: true, props, body, ct); }
        catch (Exception ex) { if (onFailure is not null) await onFailure(ex); throw; }
    }
}
