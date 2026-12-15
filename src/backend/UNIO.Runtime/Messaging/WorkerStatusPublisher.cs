using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using System.Text.Json;
using UNIO.Contracts;
using UNIO.Messaging;
using UNIO.Runtime.Persistence;

namespace UNIO.Runtime.Messaging;

/// <summary>
/// Worker registration + liveness. Publishes a signed status message every interval (the first one is the registration).
/// Latest-wins telemetry, so it is deliberately NOT outboxed: if the broker is down we skip a beat rather than queue stale ones.
/// </summary>
public sealed class WorkerStatusPublisher(RuntimeIdentity identity, McpConfigConsumer consumer, IDbContextFactory<RuntimeDbContext> dbs,
    IOptions<MessagingOptions> options, ILogger<WorkerStatusPublisher> log) : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(10);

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
                using var timer = new PeriodicTimer(Interval);
                do { await PublishOnceAsync(ch, o.SigningKey, stop); } while (await timer.WaitForNextTickAsync(stop));
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
            catch (Exception ex)
            {
                log.LogWarning(ex, "Worker status publisher failed; retrying in {Delay}s", backoff.TotalSeconds);
                try { await Task.Delay(backoff, stop); } catch (OperationCanceledException) { }
                backoff = TimeSpan.FromSeconds(Math.Min(backoff.TotalSeconds * 2, 30));
            }
        }
    }

    private async Task PublishOnceAsync(IChannel ch, string key, CancellationToken ct)
    {
        int configured;
        try { await using var db = await dbs.CreateDbContextAsync(ct); configured = await db.McpServerConfigs.CountAsync(x => !x.Removed, ct); }
        catch (Exception ex) when (ex is not OperationCanceledException) { configured = -1; log.LogWarning(ex, "Could not count configured servers for status report"); }

        var now = DateTimeOffset.UtcNow;
        var status = new WorkerStatusV1(identity.InstanceId, RuntimeIdentity.Role, RuntimeIdentity.BuildVersion, identity.StartedAt, now, consumer.Connected, Math.Max(configured, 0));
        var env = new MessageEnvelope(Guid.NewGuid(), MessageTypes.WorkerStatus, WorkerStatusV1.Version, Guid.Empty, identity.InstanceId.ToString("N"), null, now,
            JsonSerializer.SerializeToElement(status, EnvelopeJson.Options));
        await RuntimePublisher.PublishAsync(ch, env, MessageTypes.RoutingKey(MessageTypes.WorkerStatus, WorkerStatusV1.Version), key, ct);
    }
}
