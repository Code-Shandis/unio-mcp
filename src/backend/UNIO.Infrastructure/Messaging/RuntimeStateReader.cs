using Microsoft.EntityFrameworkCore;
using UNIO.Application.Abstractions;
using UNIO.Application.Runtime;
using UNIO.Infrastructure.Persistence;

namespace UNIO.Infrastructure.Messaging;

internal sealed class RuntimeStateReader(UnioDbContext db) : IRuntimeStateReader
{
    /// <summary>A worker reports every 10s; three missed reports = offline. Uses Control's own clock (last_seen_at), never the worker's.</summary>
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
        return rows.Select(x => new RuntimeServerSyncDto(x.Id, x.Name, x.Environment, x.Desired, x.Acked, x.AckedAt,
            x.Acked is { } a && a >= x.Desired ? SyncStates.InSync : SyncStates.Pending)).ToList();
    }

    // Both sides carry the tenant filter (EF) and RLS (PostgreSQL); the left join keeps servers the runtime has never acknowledged.
    private IQueryable<SyncRow> SyncQuery() =>
        from s in db.McpServers.AsNoTracking()
        join a in db.RuntimeServerStates.AsNoTracking() on s.Id equals a.ServerId into acks
        from a in acks.DefaultIfEmpty()
        select new SyncRow { Id = s.Id, Name = s.Name, Environment = s.Environment.ToString(), Desired = s.ConfigVersion, Acked = a == null ? (long?)null : a.AckedConfigVersion, AckedAt = a == null ? (DateTimeOffset?)null : a.AckedAt };

    private sealed class SyncRow
    {
        public Guid Id { get; init; }
        public string Name { get; init; } = "";
        public string Environment { get; init; } = "";
        public long Desired { get; init; }
        public long? Acked { get; init; }
        public DateTimeOffset? AckedAt { get; init; }
    }
}
