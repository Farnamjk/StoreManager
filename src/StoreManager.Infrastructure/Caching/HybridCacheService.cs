using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;using StackExchange.Redis;
using StoreManager.Application.Interfaces;

namespace StoreManager.Infrastructure.Caching;

/// <summary>
/// Cache with a Redis backend when one is reachable, otherwise an
/// in-memory cache — the API behaves identically either way. A failed
/// Redis connection is remembered (no retry storm) and the fallback is
/// used silently. Keys are tracked in a registry so prefix invalidation
/// works on both backends (Redis SCAN would need admin access).
/// </summary>
public sealed class HybridCacheService : ICacheService, IDisposable
{
    private readonly IMemoryCache _memory;
    private readonly ILogger<HybridCacheService> _logger;
    private readonly string _connectionString;
    private readonly bool _redisEnabled;
    private readonly ConcurrentDictionary<string, byte> _keys = new();
    private IConnectionMultiplexer? _redis;
    private bool _redisTried;
    private bool _redisAvailable;

    public HybridCacheService(IConfiguration configuration, IMemoryCache memory, ILogger<HybridCacheService> logger)
    {
        _memory = memory;
        _logger = logger;
        _connectionString = configuration["Redis:ConnectionString"] ?? "localhost:6379";
        _redisEnabled = configuration.GetValue("Redis:Enabled", true);
    }

    public bool IsRedisConnected => _redisAvailable && _redis?.IsConnected == true;

    public async Task<T?> GetAsync<T>(string key, CancellationToken ct = default)
    {
        var redis = await TryGetRedisAsync();
        if (redis is not null)
        {
            var raw = await redis.GetDatabase().StringGetAsync(key);
            if (raw.HasValue)
                return JsonSerializer.Deserialize<T>(raw.ToString());
            return default;
        }

        return _memory.TryGetValue(key, out T? value) ? value : default;
    }

    public async Task SetAsync<T>(string key, T value, TimeSpan? ttl = null, CancellationToken ct = default)
    {
        _keys.TryAdd(key, 0);
        var redis = await TryGetRedisAsync();
        if (redis is not null)
        {
            await redis.GetDatabase().StringSetAsync(
                key, JsonSerializer.Serialize(value), ttl);
            return;
        }

        _memory.Set(key, value, ttl ?? TimeSpan.FromMinutes(5));
    }

    public async Task RemoveAsync(string key, CancellationToken ct = default)
    {
        _keys.TryRemove(key, out _);
        var redis = await TryGetRedisAsync();
        if (redis is not null)
        {
            await redis.GetDatabase().KeyDeleteAsync(key);
            return;
        }

        _memory.Remove(key);
    }

    public async Task RemoveByPrefixAsync(string prefix, CancellationToken ct = default)
    {
        var matches = _keys.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal)).ToList();
        foreach (var key in matches)
            await RemoveAsync(key, ct);
    }

    private async Task<IConnectionMultiplexer?> TryGetRedisAsync()
    {
        if (!_redisEnabled)
            return null;
        if (_redisTried)
            return _redisAvailable ? _redis : null;

        _redisTried = true;
        try
        {
            var options = ConfigurationOptions.Parse(_connectionString);
            options.AbortOnConnectFail = false;
            options.ConnectTimeout = 1000;
            options.ConnectRetry = 1;
            _redis = await ConnectionMultiplexer.ConnectAsync(options);
            _redisAvailable = _redis.IsConnected;
            if (_redisAvailable)
                _logger.LogInformation("Cache: connected to Redis at {Endpoint}", _connectionString);
            else
                _logger.LogWarning("Cache: Redis at {Endpoint} unreachable — using in-memory cache", _connectionString);
        }
        catch (Exception ex)
        {
            _redisAvailable = false;
            _logger.LogWarning(ex, "Cache: Redis at {Endpoint} unreachable — using in-memory cache", _connectionString);
        }
        return _redisAvailable ? _redis : null;
    }

    public void Dispose()
    {
        _redis?.Dispose();
    }
}
