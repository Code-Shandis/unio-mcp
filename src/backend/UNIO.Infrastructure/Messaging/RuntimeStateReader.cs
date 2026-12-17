using Microsoft.EntityFrameworkCore;
using UNIO.Application.Abstractions;
using UNIO.Application.Runtime;
using UNIO.Infrastructure.Persistence;

namespace UNIO.Infrastructure.Messaging;

internal sealed class RuntimeStateReader(UnioDbContext db) : IRuntimeStateReader
{
    /// <summary>A worker reports every 10s; three missed reports = offline. Uses Control's own clock (last_seen_at), never the worker's.</summary>
    /// <summary>The runtime re-reports health at least every 5 minutes; three missed heartbeats = stale.</summary>
    private static readonly TimeSpan HealthFreshness = TimeSpan.FromMinutes(15);

    /// <summary>Catalogs are refreshed at least hourly while the server is healthy; two missed refreshes = stale.</summary>
    private static readonly TimeSpan CatalogFreshness = TimeSpan.FromHours(2);

    private static readonly TimeSpan OnlineWindow = TimeSpan.FromSeconds(30);

    public async Task<RuntimeStatusDto> GetStatusAsync(CancellationToken ct)
    {
        var cutoff = DateTimeOffset.UtcNow - OnlineWindow;
        var workers = db.RuntimeWorkers.AsNoTracking();
        var workersTotal = await workers.CountAsync(ct);
        var workersOnline = await workers.CountAsync(w => w.LastSeenAt >= cutoff, ct);
        var lastSeen = await workers.MaxAsync(w => (DateTimeOffset?)w.LastSeenAt, ct);

        var total = await SyncQuery().CountAsync(ct);
        var inSync = await SyncQuery().CountAsync(x => x.Acked != null && x.Acked >= x.Desired, ct);
        return new RuntimeStatusDto(workersOnline, workersTotal, lastSeen, total, inSync, total - inSync);
    }

    public async Task<IReadOnlyList<RuntimeServerSyncDto>> GetServerSyncAsync(int limit, CancellationToken ct)
    {
        var rows = await SyncQuery()
            .OrderBy(x => x.Acked != null && x.Acked >= x.Desired).ThenBy(x => x.Name)   // pending first
            .Take(limit).ToListAsync(ct);
        var now = DateTimeOffset.UtcNow;
        return rows.Select(x =>
        {
            var health = x.HealthStatus is null ? HealthStates.Unknown : now - x.HealthCheckedAt > HealthFreshness ? HealthStates.Stale : x.HealthStatus;
            return new RuntimeServerSyncDto(x.Id, x.Name, x.Environment, x.Desired, x.Acked, x.AckedAt,
                x.Acked is { } a && a >= x.Desired ? SyncStates.InSync : SyncStates.Pending,
                health, x.HealthError, x.ToolCount, x.LatencyMs, x.HealthCheckedAt);
        }).ToList();
    }

    public async Task<ServerCatalogDto?> GetServerCatalogAsync(Guid serverId, CancellationToken ct)
    {
        // McpServers carries the tenant filter: another tenant's server id is indistinguishable from a missing one.
        if (!await db.McpServers.AsNoTracking().AnyAsync(s => s.Id == serverId, ct)) return null;
        var c = await db.RuntimeServerCatalogs.AsNoTracking().FirstOrDefaultAsync(x => x.ServerId == serverId, ct);
        if (c is null) return new ServerCatalogDto(serverId, false, false, null, null, null, [], [], [], null);
        static IReadOnlyList<CatalogEntryDto> Parse(string json) =>
            System.Text.Json.JsonSerializer.Deserialize<List<CatalogEntryDto>>(json, UNIO.Contracts.EnvelopeJson.Options) ?? [];
        return new ServerCatalogDto(serverId, true, DateTimeOffset.UtcNow - c.DiscoveredAt > CatalogFreshness, c.ProtocolVersion, c.ServerName, c.ServerVersion,
            Parse(c.Tools), Parse(c.Resources), Parse(c.Prompts), c.DiscoveredAt);
    }

    // Both sides carry the tenant filter (EF) and RLS (PostgreSQL); the left join keeps servers the runtime has never acknowledged.
    private IQueryable<SyncRow> SyncQuery() =>
        from s in db.McpServers.AsNoTracking()
        join a in db.RuntimeServerStates.AsNoTracking() on s.Id equals a.ServerId into acks
        from a in acks.DefaultIfEmpty()
        join h in db.RuntimeServerHealths.AsNoTracking() on s.Id equals h.ServerId into hs
        from h in hs.DefaultIfEmpty()
        select new SyncRow { Id = s.Id, Name = s.Name, Environment = s.Environment.ToString(), Desired = s.ConfigVersion, Acked = a == null ? (long?)null : a.AckedConfigVersion, AckedAt = a == null ? (DateTimeOffset?)null : a.AckedAt,
            HealthStatus = h == null ? null : h.Status, HealthError = h == null ? null : h.Error, ToolCount = h == null ? (int?)null : h.ToolCount,
            LatencyMs = h == null ? (long?)null : h.LatencyMs, HealthCheckedAt = h == null ? (DateTimeOffset?)null : h.CheckedAt };

    private sealed class SyncRow
    {
        public Guid Id { get; init; }
        public string Name { get; init; } = "";
        public string Environment { get; init; } = "";
        public long Desired { get; init; }
        public long? Acked { get; init; }
        public DateTimeOffset? AckedAt { get; init; }
        public string? HealthStatus { get; init; }
        public string? HealthError { get; init; }
        public int? ToolCount { get; init; }
        public long? LatencyMs { get; init; }
        public DateTimeOffset? HealthCheckedAt { get; init; }
    }
}
