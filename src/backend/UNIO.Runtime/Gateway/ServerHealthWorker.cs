using System.Diagnostics.Metrics;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using UNIO.Contracts;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using UNIO.Runtime.Persistence;

namespace UNIO.Runtime.Gateway;

/// <summary>Periodically probes every enabled Streamable HTTP server from the runtime's own configuration copy. Needs no Control-plane access.</summary>
public sealed class ServerHealthWorker(IDbContextFactory<RuntimeDbContext> dbs, McpProber prober, IOptions<GatewayOptions> options, ILogger<ServerHealthWorker> log) : BackgroundService
{
    private static readonly Meter Meter = new("UNIO.Runtime");
    private static readonly Counter<long> Probes = Meter.CreateCounter<long>("unio_runtime_probes_total");
    private static readonly Histogram<double> Latency = Meter.CreateHistogram<double>("unio_runtime_probe_duration_ms");
    private const int MaxParallel = 8;
    private static readonly TimeSpan HeartbeatEvery = TimeSpan.FromMinutes(5);

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Math.Max(5, options.Value.ProbeIntervalSeconds)));
        do
        {
            try { await RunOnceAsync(stop); }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
            catch (Exception ex) { log.LogWarning(ex, "Probe cycle failed; will retry next interval"); }
        } while (await WaitAsync(timer, stop));
    }

    private static async Task<bool> WaitAsync(PeriodicTimer t, CancellationToken ct) { try { return await t.WaitForNextTickAsync(ct); } catch (OperationCanceledException) { return false; } }

    public async Task RunOnceAsync(CancellationToken ct)
    {
        List<McpServerConfigRecord> targets;
        await using (var db = await dbs.CreateDbContextAsync(ct))
        {
            targets = await db.McpServerConfigs.AsNoTracking().Where(x => x.Enabled && !x.Removed && x.Transport == "StreamableHttp").ToListAsync(ct);
            // Drop health rows for servers that are gone or no longer probed so stale "healthy" never lingers.
            var ids = targets.Select(t => t.ServerId).ToList();
            await db.ServerHealth.Where(h => !ids.Contains(h.ServerId)).ExecuteDeleteAsync(ct);
        }
        await Parallel.ForEachAsync(targets, new ParallelOptions { MaxDegreeOfParallelism = MaxParallel, CancellationToken = ct }, async (t, token) =>
        {
            var r = await prober.ProbeAsync(t.Endpoint, t.ConnectTimeoutSeconds, token);
            Probes.Add(1, new KeyValuePair<string, object?>("status", r.Status));
            Latency.Record(r.LatencyMs);
            await using var db = await dbs.CreateDbContextAsync(token);
            var row = await db.ServerHealth.FindAsync([t.ServerId], token);
            var now = DateTimeOffset.UtcNow;
            // Report on change, and as a heartbeat so Control can tell "still healthy" from "runtime stopped probing".
            var report = row is null || row.Status != r.Status || row.ToolCount != r.ToolCount || row.Error != r.Error || row.ConfigVersion != t.ConfigVersion
                || row.ReportedAt is null || now - row.ReportedAt >= HeartbeatEvery;
            if (row is null) { row = new McpServerHealth { ServerId = t.ServerId }; db.ServerHealth.Add(row); }
            row.TenantId = t.TenantId; row.ConfigVersion = t.ConfigVersion; row.Status = r.Status; row.Error = r.Error;
            row.ToolCount = r.ToolCount; row.LatencyMs = r.LatencyMs; row.CheckedAt = now;
            if (report)
            {
                row.ReportedAt = now;
                var msg = new McpServerHealthV1(t.ServerId, t.TenantId, t.ConfigVersion, r.Status, r.Error, r.ToolCount, r.LatencyMs, now);
                db.Outbox.Add(new RuntimeOutboxMessage
                {
                    Id = Guid.NewGuid(), TenantId = t.TenantId, Type = MessageTypes.McpServerHealth, Version = McpServerHealthV1.Version,
                    RoutingKey = MessageTypes.RoutingKey(MessageTypes.McpServerHealth, McpServerHealthV1.Version),
                    Payload = JsonSerializer.Serialize(msg, EnvelopeJson.Options), CorrelationId = Guid.NewGuid().ToString("N"), OccurredAt = now,
                });
            }
            await db.SaveChangesAsync(token);
        });
    }
}
