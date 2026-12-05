namespace StoreManager.Application.Interfaces;

/// <summary>
/// Cache abstraction. The implementation is hybrid: Redis when a Redis
/// server is reachable, otherwise an in-memory cache — the API works
/// identically either way (see Infrastructure.Caching).
/// </summary>
public interface ICacheService
{
    Task<T?> GetAsync<T>(string key, CancellationToken ct = default);
    Task SetAsync<T>(string key, T value, TimeSpan? ttl = null, CancellationToken ct = default);
    Task RemoveAsync(string key, CancellationToken ct = default);

    /// <summary>Removes every cached entry whose key starts with the prefix.</summary>
    Task RemoveByPrefixAsync(string prefix, CancellationToken ct = default);

    /// <summary>True when the Redis backend is actually connected.</summary>
    bool IsRedisConnected { get; }
}
