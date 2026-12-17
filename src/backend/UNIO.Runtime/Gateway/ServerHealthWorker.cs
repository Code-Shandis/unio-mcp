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
    private static readonly TimeSpan CatalogRefreshEvery = TimeSpan.FromHours(1);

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
            targets = await db.McpServerConfigs.AsNoTracking().Where(x => x.Enabled && !x.Removed && (x.Transport == "StreamableHttp" || x.Transport == "Stdio")).ToListAsync(ct);
            // Drop health rows for servers that are gone or no longer probed so stale "healthy" never lingers.
            var ids = targets.Select(t => t.ServerId).ToList();
            await db.ServerHealth.Where(h => !ids.Contains(h.ServerId)).ExecuteDeleteAsync(ct);
            await db.Catalogs.Where(c => !ids.Contains(c.ServerId)).ExecuteDeleteAsync(ct);
        }
        await Parallel.ForEachAsync(targets, new ParallelOptions { MaxDegreeOfParallelism = MaxParallel, CancellationToken = ct }, async (t, token) =>
        {
            // A STDIO probe starts a process, so it runs far less often than an HTTP probe (but immediately after a configuration change).
            if (t.Transport == "Stdio")
            {
                await using var peek = await dbs.CreateDbContextAsync(token);
                var last = await peek.ServerHealth.AsNoTracking().FirstOrDefaultAsync(h => h.ServerId == t.ServerId, token);
                if (last is not null && last.ConfigVersion == t.ConfigVersion && DateTimeOffset.UtcNow - last.CheckedAt < TimeSpan.FromMinutes(Math.Max(1, options.Value.StdioProbeIntervalMinutes))) return;
            }
            var r = await prober.ProbeAsync(t, token);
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
            if (r.Discovery is { } d) await RecordCatalogAsync(db, t, d, now, token);
            await db.SaveChangesAsync(token);
        });
    }

    /// <summary>Stores the discovered catalog and queues it for Control only when it changed (or hourly), so an idle server costs no traffic.</summary>
    private static async Task RecordCatalogAsync(RuntimeDbContext db, McpServerConfigRecord t, Discovery d, DateTimeOffset now, CancellationToken ct)
    {
        var content = JsonSerializer.Serialize(new { d.ProtocolVersion, d.ServerName, d.ServerVersion, d.Tools, d.Resources, d.Prompts }, EnvelopeJson.Options);
        var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(content))).ToLowerInvariant();
        var row = await db.Catalogs.FindAsync([t.ServerId], ct);
        var send = row is null || row.ContentHash != hash || row.ConfigVersion != t.ConfigVersion || row.ReportedAt is null || now - row.ReportedAt >= CatalogRefreshEvery;
        if (row is null) { row = new McpServerCatalog { ServerId = t.ServerId }; db.Catalogs.Add(row); }
        row.TenantId = t.TenantId; row.ConfigVersion = t.ConfigVersion; row.ContentHash = hash;
        row.ProtocolVersion = d.ProtocolVersion; row.ServerName = d.ServerName; row.ServerVersion = d.ServerVersion;
        row.Tools = JsonSerializer.Serialize(d.Tools, EnvelopeJson.Options); row.Resources = JsonSerializer.Serialize(d.Resources, EnvelopeJson.Options); row.Prompts = JsonSerializer.Serialize(d.Prompts, EnvelopeJson.Options);
        row.DiscoveredAt = now;
        if (!send) return;
        row.ReportedAt = now;
        var msg = new McpServerCatalogV1(t.ServerId, t.TenantId, t.ConfigVersion, d.ProtocolVersion, d.ServerName, d.ServerVersion, d.Tools, d.Resources, d.Prompts, now);
        db.Outbox.Add(new RuntimeOutboxMessage
        {
            Id = Guid.NewGuid(), TenantId = t.TenantId, Type = MessageTypes.McpServerCatalog, Version = McpServerCatalogV1.Version,
            RoutingKey = MessageTypes.RoutingKey(MessageTypes.McpServerCatalog, McpServerCatalogV1.Version),
            Payload = JsonSerializer.Serialize(msg, EnvelopeJson.Options), CorrelationId = Guid.NewGuid().ToString("N"), OccurredAt = now,
        });
    }
}
