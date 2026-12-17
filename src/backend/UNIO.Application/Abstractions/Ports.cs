using UNIO.Domain.Common;
using UNIO.Shared;

namespace UNIO.Application.Abstractions;

/// <summary>The tenant of the current request. Resolved from the authenticated principal only.</summary>
public interface ITenantContext
{
    TenantId TenantId { get; }
    bool HasTenant { get; }
}

public interface IUnitOfWork
{
    Task<int> SaveChangesAsync(CancellationToken ct);
}

/// <summary>
/// Cache-aside over a distributed cache. Implementations MUST fail open: a cache outage
/// degrades to a direct load, it never fails the request. The cache is never a source of truth.
/// </summary>
public interface ICacheService
{
    Task<T?> GetOrCreateAsync<T>(string key, Func<CancellationToken, Task<T?>> factory, TimeSpan ttl, CancellationToken ct)
        where T : class;
    Task RemoveAsync(string key, CancellationToken ct);
}

/// <summary>SSRF guard for user-configured outbound endpoints.</summary>
public interface IEndpointGuard
{
    Task<Result> ValidateAsync(Uri endpoint, CancellationToken ct);
}

/// <summary>
/// Read model of what the Runtime plane has reported back to Control (acknowledgements, worker liveness).
/// Control never calls the runtime: this is data the runtime pushed over the message channel.
/// </summary>
public interface IRuntimeStateReader
{
    Task<UNIO.Application.Runtime.RuntimeStatusDto> GetStatusAsync(CancellationToken ct);
    Task<IReadOnlyList<UNIO.Application.Runtime.RuntimeServerSyncDto>> GetServerSyncAsync(int limit, CancellationToken ct);
    /// <summary>Null when the server does not exist for the current tenant; a catalog with Discovered=false when it exists but nothing was reported yet.</summary>
    Task<UNIO.Application.Runtime.ServerCatalogDto?> GetServerCatalogAsync(Guid serverId, CancellationToken ct);
}
