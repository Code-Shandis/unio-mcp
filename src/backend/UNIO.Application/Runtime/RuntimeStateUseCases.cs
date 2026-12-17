using UNIO.Application.Abstractions;
using UNIO.Shared;

namespace UNIO.Application.Runtime;

public static class HealthStates
{
    /// <summary>No probe result has been reported (never probed, disabled, or a transport the runtime does not probe yet).</summary>
    public const string Unknown = "unknown";
    /// <summary>The last report is older than the runtime heartbeat allows: the runtime stopped reporting.</summary>
    public const string Stale = "stale";
}

public static class SyncStates
{
    public const string InSync = "InSync";
    /// <summary>Control has a newer configuration version than the runtime has acknowledged (or the runtime has never acknowledged it).</summary>
    public const string Pending = "Pending";
}

/// <summary>Platform-level worker figures are aggregates only: instance ids are infrastructure detail and are not exposed to tenants.</summary>
public sealed record RuntimeStatusDto(int WorkersOnline, int WorkersTotal, DateTimeOffset? LastWorkerSeenAt, int ServersTotal, int ServersInSync, int ServersPending);

public sealed record RuntimeServerSyncDto(Guid ServerId, string Name, string Environment, long DesiredConfigVersion, long? AckedConfigVersion, DateTimeOffset? AckedAt, string SyncState,
    string Health, string? HealthError, int? ToolCount, long? LatencyMs, DateTimeOffset? HealthCheckedAt);

public sealed record CatalogEntryDto(string Name, string? Description);

/// <summary>What a server offers, as last discovered by the runtime. Stale means the runtime has not refreshed it within the allowed window.</summary>
public sealed record ServerCatalogDto(Guid ServerId, bool Discovered, bool Stale, string? ProtocolVersion, string? ServerName, string? ServerVersion,
    IReadOnlyList<CatalogEntryDto> Tools, IReadOnlyList<CatalogEntryDto> Resources, IReadOnlyList<CatalogEntryDto> Prompts, DateTimeOffset? DiscoveredAt);

public sealed record GetServerCatalogQuery(Guid ServerId) : IQuery<ServerCatalogDto>;

public sealed record GetRuntimeStatusQuery : IQuery<RuntimeStatusDto>;
public sealed record ListRuntimeServerSyncQuery(int Limit = 100) : IQuery<IReadOnlyList<RuntimeServerSyncDto>>;

internal sealed class GetRuntimeStatusHandler(IRuntimeStateReader reader) : IQueryHandler<GetRuntimeStatusQuery, RuntimeStatusDto>
{
    public async Task<Result<RuntimeStatusDto>> HandleAsync(GetRuntimeStatusQuery q, CancellationToken ct) => await reader.GetStatusAsync(ct);
}

internal sealed class GetServerCatalogHandler(IRuntimeStateReader reader) : IQueryHandler<GetServerCatalogQuery, ServerCatalogDto>
{
    public async Task<Result<ServerCatalogDto>> HandleAsync(GetServerCatalogQuery q, CancellationToken ct)
    {
        var c = await reader.GetServerCatalogAsync(q.ServerId, ct);
        return c is null ? Error.NotFound("mcp_server.not_found", "MCP server not found.") : c;
    }
}

internal sealed class ListRuntimeServerSyncHandler(IRuntimeStateReader reader) : IQueryHandler<ListRuntimeServerSyncQuery, IReadOnlyList<RuntimeServerSyncDto>>
{
    public async Task<Result<IReadOnlyList<RuntimeServerSyncDto>>> HandleAsync(ListRuntimeServerSyncQuery q, CancellationToken ct)
        => Result<IReadOnlyList<RuntimeServerSyncDto>>.Success(await reader.GetServerSyncAsync(Math.Clamp(q.Limit, 1, 500), ct));
}
