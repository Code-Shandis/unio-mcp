using System.Text.Json;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using UNIO.Application.Abstractions;

namespace UNIO.Infrastructure.Caching;

/// <summary>Cache-aside that fails open: any cache error is logged and the call falls through to the source of truth.</summary>
internal sealed class DistributedCacheService(IDistributedCache cache, ILogger<DistributedCacheService> log) : ICacheService
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<T?> GetOrCreateAsync<T>(string key, Func<CancellationToken, Task<T?>> factory, TimeSpan ttl, CancellationToken ct)
        where T : class
    {
        try
        {
            var bytes = await cache.GetAsync(key, ct);
            if (bytes is not null) return JsonSerializer.Deserialize<T>(bytes, Json);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogWarning(ex, "Cache read failed for {CacheKey}; falling back to source", key);
        }

        var value = await factory(ct);
        if (value is null) return null; // never cache misses: avoids serving stale "not found" after creation

        try
        {
            await cache.SetAsync(key, JsonSerializer.SerializeToUtf8Bytes(value, Json),
                new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = ttl }, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogWarning(ex, "Cache write failed for {CacheKey}", key);
        }
        return value;
    }

    public async Task RemoveAsync(string key, CancellationToken ct)
    {
        try { await cache.RemoveAsync(key, ct); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogWarning(ex, "Cache invalidation failed for {CacheKey}; entry expires by TTL", key);
        }
    }
}
