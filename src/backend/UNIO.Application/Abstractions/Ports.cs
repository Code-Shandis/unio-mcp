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
