using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using UNIO.Contracts;
using UNIO.Runtime.Persistence;

namespace UNIO.Runtime.Messaging;

/// <summary>
/// At startup, re-acknowledges every configuration the runtime holds. Heals acknowledgements that were lost (crash between apply and
/// publish, broker/Control data loss) and covers configuration applied before acknowledgements existed. Safe to repeat: Control's
/// version-guarded upsert ignores anything it already knows.
/// </summary>
public sealed class AckReconciler(IDbContextFactory<RuntimeDbContext> dbs, RuntimeIdentity identity, ILogger<AckReconciler> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        for (var attempt = 1; attempt <= 5 && !stop.IsCancellationRequested; attempt++)
        {
            try
            {
                await using var db = await dbs.CreateDbContextAsync(stop);
                var held = await db.McpServerConfigs.AsNoTracking().Select(x => new { x.ServerId, x.TenantId, x.ConfigVersion }).ToListAsync(stop);
                var now = DateTimeOffset.UtcNow;
                foreach (var h in held)
                {
                    var ack = new McpServerConfigAckV1(h.ServerId, h.TenantId, h.ConfigVersion, McpServerConfigAckV1.Applied, identity.InstanceId, now);
                    db.Outbox.Add(new RuntimeOutboxMessage
                    {
                        Id = Guid.NewGuid(), TenantId = h.TenantId, Type = MessageTypes.McpServerConfigAck, Version = McpServerConfigAckV1.Version,
                        RoutingKey = MessageTypes.RoutingKey(MessageTypes.McpServerConfigAck, McpServerConfigAckV1.Version),
                        Payload = JsonSerializer.Serialize(ack, EnvelopeJson.Options), CorrelationId = $"reconcile-{identity.InstanceId:N}", OccurredAt = now,
                    });
                }
                await db.SaveChangesAsync(stop);
                log.LogInformation("Queued {Count} startup acknowledgements", held.Count);
                return;
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { return; }
            catch (Exception ex)
            {
                log.LogWarning(ex, "Startup acknowledgement reconcile failed (attempt {Attempt}/5)", attempt);
                try { await Task.Delay(TimeSpan.FromSeconds(2 * attempt), stop); } catch (OperationCanceledException) { return; }
            }
        }
    }
}
