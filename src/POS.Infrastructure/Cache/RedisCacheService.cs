using System.Text.Json;
using Microsoft.Extensions.Logging;
using POS.Application.Abstractions.Caching;
using StackExchange.Redis;

namespace POS.Infrastructure.Cache;

public class RedisCacheService : ICacheService
{
    private readonly IConnectionMultiplexer _redis;
    private readonly ILogger<RedisCacheService> _logger;
    private static readonly TimeSpan CacheOperationTimeout = TimeSpan.FromSeconds(1);
    private bool _cacheUnavailable;

    public RedisCacheService(IConnectionMultiplexer redis, ILogger<RedisCacheService> logger)
    {
        _redis = redis;
        _logger = logger;
    }

    private IDatabase Db => _redis.GetDatabase();

    public async Task<T?> GetAsync<T>(string key, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_cacheUnavailable) return default;
        try
        {
            var value = await Db.StringGetAsync(key).WaitAsync(CacheOperationTimeout, cancellationToken);
            if (!value.HasValue) return default;
            return JsonSerializer.Deserialize<T>((string)value!);
        }
        catch (Exception ex) when (ex is RedisException or TimeoutException)
        {
            _cacheUnavailable = true;
            _logger.LogWarning(ex, "Redis cache read unavailable; using database for this request.");
            return default;
        }
    }

    public async Task SetAsync<T>(string key, T value, TimeSpan? expiry = null, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_cacheUnavailable) return;
        var json = JsonSerializer.Serialize(value);
        try
        {
            await Db.StringSetAsync(key, json, expiry ?? TimeSpan.FromMinutes(10))
                .WaitAsync(CacheOperationTimeout, cancellationToken);
        }
        catch (Exception ex) when (ex is RedisException or TimeoutException)
        {
            _cacheUnavailable = true;
            _logger.LogWarning(ex, "Redis cache write unavailable; database result remains authoritative.");
        }
    }

    public Task RemoveAsync(string key, CancellationToken cancellationToken = default) =>
        Db.KeyDeleteAsync(key);

    public async Task RemoveRangeAsync(IEnumerable<string> keys, CancellationToken cancellationToken = default)
    {
        var redisKeys = keys.Select(k => (RedisKey)k).ToArray();
        if (redisKeys.Length == 0) return;
        await Db.KeyDeleteAsync(redisKeys);
    }
}
