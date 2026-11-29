using System.Diagnostics.Metrics;

namespace ElectroShop.ServiceDefaults.Caching;

/// <summary>
/// Власні метрики ефективності кешу. Meter реєструється в ServiceDefaults, тож
/// лічильники видно у вкладці Metrics Aspire Dashboard.
///
///   cache.hits        — попадання, з тегом level (L1/L2)
///   cache.misses      — промахи
///   cache.invalidations — інвалідації при записі
///   cache.duration    — тривалість операцій з кешем, мс
/// </summary>
public sealed class CacheMetrics
{
    public const string MeterName = "ElectroShop.Caching";

    private readonly Counter<long> _hits;
    private readonly Counter<long> _misses;
    private readonly Counter<long> _invalidations;
    private readonly Histogram<double> _duration;

    public CacheMetrics(IMeterFactory meterFactory)
    {
        var meter = meterFactory.Create(MeterName);

        _hits = meter.CreateCounter<long>("cache.hits", "count", "Попадання в кеш");
        _misses = meter.CreateCounter<long>("cache.misses", "count", "Промахи кешу");
        _invalidations = meter.CreateCounter<long>("cache.invalidations", "count", "Інвалідації кешу");
        _duration = meter.CreateHistogram<double>("cache.duration", "ms", "Тривалість операцій з кешем");
    }

    public void RecordHit(string level, string keyPrefix)
        => _hits.Add(1, new KeyValuePair<string, object?>("level", level),
                        new KeyValuePair<string, object?>("key_prefix", keyPrefix));

    public void RecordMiss(string keyPrefix)
        => _misses.Add(1, new KeyValuePair<string, object?>("key_prefix", keyPrefix));

    public void RecordInvalidation(string keyPrefix, int keysRemoved = 1)
        => _invalidations.Add(keysRemoved, new KeyValuePair<string, object?>("key_prefix", keyPrefix));

    public void RecordDuration(double milliseconds, string operation)
        => _duration.Record(milliseconds, new KeyValuePair<string, object?>("operation", operation));
}
