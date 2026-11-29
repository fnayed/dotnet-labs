using System.Diagnostics;
using System.Text.Json;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;

namespace ElectroShop.ServiceDefaults.Caching;

/// <summary>Контракт дворівневого кешу: L1 (пам'ять) → L2 (Redis) → джерело даних.</summary>
public interface ITwoLevelCache
{
    /// <summary>
    /// Cache-aside: перевірити L1 → L2 → викликати factory (база даних).
    /// Проміжні рівні заповнюються на зворотному шляху.
    /// </summary>
    Task<T?> GetOrCreateAsync<T>(
        string key,
        Func<CancellationToken, Task<T?>> factory,
        TimeSpan? l1Ttl = null,
        TimeSpan? l2Ttl = null,
        CancellationToken ct = default) where T : class;

    /// <summary>Видаляє ключ з обох рівнів (інвалідація при записі).</summary>
    Task RemoveAsync(string key, CancellationToken ct = default);

    /// <summary>Видаляє групу ключів (наприклад, усі списки сервісу).</summary>
    Task RemoveManyAsync(IEnumerable<string> keys, CancellationToken ct = default);
}

/// <summary>
/// Дворівневий кеш.
///
///   L1 — IMemoryCache: найшвидший, але живе лише в межах одного екземпляра;
///   L2 — IDistributedCache поверх Redis: спільний для всіх реплік, повільніший
///        (мережевий виклик).
///
/// TTL рівня L1 ЗАВЖДИ коротший за TTL рівня L2 — інакше застарілі дані в
/// пам'яті пережили б оновлення в Redis.
///
/// Недоступність Redis не валить сервіс: помилка логується, і запит іде
/// в базу даних (деградація за швидкістю, а не за доступністю).
/// </summary>
public sealed class TwoLevelCache : ITwoLevelCache
{
    private static readonly TimeSpan DefaultL1Ttl = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan DefaultL2Ttl = TimeSpan.FromMinutes(10);

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly IMemoryCache _memory;
    private readonly IDistributedCache _distributed;
    private readonly CacheMetrics _metrics;
    private readonly ILogger<TwoLevelCache> _logger;

    public TwoLevelCache(
        IMemoryCache memory,
        IDistributedCache distributed,
        CacheMetrics metrics,
        ILogger<TwoLevelCache> logger)
    {
        _memory = memory;
        _distributed = distributed;
        _metrics = metrics;
        _logger = logger;
    }

    public async Task<T?> GetOrCreateAsync<T>(
        string key,
        Func<CancellationToken, Task<T?>> factory,
        TimeSpan? l1Ttl = null,
        TimeSpan? l2Ttl = null,
        CancellationToken ct = default) where T : class
    {
        var stopwatch = Stopwatch.StartNew();
        var prefix = KeyPrefix(key);

        // --- L1: кеш у пам'яті -------------------------------------------
        if (_memory.TryGetValue(key, out T? fromMemory) && fromMemory is not null)
        {
            stopwatch.Stop();
            _metrics.RecordHit("L1", prefix);
            _metrics.RecordDuration(stopwatch.Elapsed.TotalMilliseconds, "get");
            _logger.LogDebug("Cache HIT L1: {CacheKey} ({ElapsedMs} мс)", key, stopwatch.ElapsedMilliseconds);
            return fromMemory;
        }

        // --- L2: Redis ----------------------------------------------------
        T? value = null;
        try
        {
            var payload = await _distributed.GetStringAsync(key, ct);
            if (payload is not null)
            {
                value = JsonSerializer.Deserialize<T>(payload, JsonOptions);
                if (value is not null)
                {
                    SetMemory(key, value, l1Ttl ?? DefaultL1Ttl);   // заповнюємо L1 на зворотному шляху
                    stopwatch.Stop();
                    _metrics.RecordHit("L2", prefix);
                    _metrics.RecordDuration(stopwatch.Elapsed.TotalMilliseconds, "get");
                    _logger.LogDebug("Cache HIT L2: {CacheKey} ({ElapsedMs} мс)", key, stopwatch.ElapsedMilliseconds);
                    return value;
                }
            }
        }
        catch (Exception ex)
        {
            // Redis недоступний — працюємо далі без L2.
            _logger.LogWarning(ex, "Redis недоступний під час читання {CacheKey} — читаємо з джерела", key);
        }

        // --- Джерело даних -------------------------------------------------
        _metrics.RecordMiss(prefix);
        _logger.LogDebug("Cache MISS: {CacheKey} — звертаємося до джерела даних", key);

        value = await factory(ct);
        if (value is null)
        {
            stopwatch.Stop();
            _metrics.RecordDuration(stopwatch.Elapsed.TotalMilliseconds, "get");
            return null;
        }

        SetMemory(key, value, l1Ttl ?? DefaultL1Ttl);

        try
        {
            await _distributed.SetStringAsync(
                key,
                JsonSerializer.Serialize(value, JsonOptions),
                new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = l2Ttl ?? DefaultL2Ttl },
                ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Redis недоступний під час запису {CacheKey}", key);
        }

        stopwatch.Stop();
        _metrics.RecordDuration(stopwatch.Elapsed.TotalMilliseconds, "get");
        _logger.LogDebug("Cache SET: {CacheKey}, L1 TTL {L1Ttl}, L2 TTL {L2Ttl}",
            key, l1Ttl ?? DefaultL1Ttl, l2Ttl ?? DefaultL2Ttl);

        return value;
    }

    public async Task RemoveAsync(string key, CancellationToken ct = default)
    {
        _memory.Remove(key);

        try
        {
            await _distributed.RemoveAsync(key, ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Redis недоступний під час інвалідації {CacheKey}", key);
        }

        _metrics.RecordInvalidation(KeyPrefix(key));
        _logger.LogInformation("Cache INVALIDATE: {CacheKey}", key);
    }

    public async Task RemoveManyAsync(IEnumerable<string> keys, CancellationToken ct = default)
    {
        foreach (var key in keys)
            await RemoveAsync(key, ct);
    }

    private void SetMemory<T>(string key, T value, TimeSpan ttl) =>
        _memory.Set(key, value, new MemoryCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = ttl,
            SlidingExpiration = TimeSpan.FromSeconds(Math.Max(15, ttl.TotalSeconds / 2)),
            Size = 1,                                   // потрібно при SizeLimit
            Priority = CacheItemPriority.Normal
        });

    private static string KeyPrefix(string key)
    {
        var index = key.IndexOf(':');
        return index > 0 ? key[..index] : key;
    }
}
