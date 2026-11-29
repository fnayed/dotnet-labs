using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace ElectroShop.ServiceDefaults.Metrics;

/// <summary>
/// Бізнес-метрики платформи через OpenTelemetry Meter API.
///
///   Counter   — лише зростає (скільки замовлень створено);
///   Histogram — розподіл значень (тривалість операції);
///   Gauge     — знімок поточного стану (скільки замовлень очікує обробки).
///
/// Теги обираються так, щоб не роздувати КАРДИНАЛЬНІСТЬ: статус, результат,
/// назва операції — так; ідентифікатори користувачів чи замовлень — ні
/// (кожна унікальна комбінація тегів = окремий часовий ряд).
/// </summary>
public sealed class BusinessMetrics : IDisposable
{
    public const string MeterName = "ElectroShop.Business";

    private readonly Meter _meter;

    private readonly Counter<long> _ordersCreated;
    private readonly Counter<long> _ordersConfirmed;
    private readonly Counter<long> _ordersCancelled;
    private readonly Counter<long> _productsUpdated;
    private readonly Counter<long> _reviewsPublished;
    private readonly Histogram<double> _operationDuration;

    private Func<int>? _pendingOrdersProvider;

    public BusinessMetrics(IMeterFactory meterFactory)
    {
        _meter = meterFactory.Create(MeterName);

        _ordersCreated = _meter.CreateCounter<long>(
            "orders.created", "count", "Кількість створених замовлень");

        _ordersConfirmed = _meter.CreateCounter<long>(
            "orders.confirmed", "count", "Кількість підтверджених замовлень");

        _ordersCancelled = _meter.CreateCounter<long>(
            "orders.cancelled", "count", "Кількість скасованих замовлень");

        _productsUpdated = _meter.CreateCounter<long>(
            "catalog.products.updated", "count", "Кількість змін товарів");

        _reviewsPublished = _meter.CreateCounter<long>(
            "reviews.published", "count", "Кількість опублікованих відгуків");

        _operationDuration = _meter.CreateHistogram<double>(
            "orders.operation.duration", "ms", "Тривалість критичних бізнес-операцій");

        // Gauge: значення читається callback'ом у момент збирання метрик.
        _meter.CreateObservableGauge(
            "orders.pending",
            () => _pendingOrdersProvider?.Invoke() ?? 0,
            "count",
            "Замовлення в очікуванні обробки (AwaitingValidation)");
    }

    /// <summary>Джерело значення для gauge задає сам сервіс (запит до БД або лічильник у пам'яті).</summary>
    public void SetPendingOrdersProvider(Func<int> provider) => _pendingOrdersProvider = provider;

    public void OrderCreated(string status, int itemsCount)
        => _ordersCreated.Add(1,
            new KeyValuePair<string, object?>("order.status", status),
            new KeyValuePair<string, object?>("order.size", Bucket(itemsCount)));

    public void OrderConfirmed() => _ordersConfirmed.Add(1);

    public void OrderCancelled(string reason) =>
        _ordersCancelled.Add(1, new KeyValuePair<string, object?>("reason", reason));

    public void ProductUpdated(string operation) =>
        _productsUpdated.Add(1, new KeyValuePair<string, object?>("operation", operation));

    public void ReviewPublished() => _reviewsPublished.Add(1);

    /// <summary>
    /// Тривалість записується для ВСІХ виконань, включно з невдалими —
    /// інакше картина продуктивності викривлена.
    /// </summary>
    public IDisposable MeasureOperation(string operation) => new OperationTimer(this, operation);

    private void RecordDuration(string operation, double milliseconds, bool success)
        => _operationDuration.Record(milliseconds,
            new KeyValuePair<string, object?>("operation", operation),
            new KeyValuePair<string, object?>("result", success ? "success" : "failure"));

    /// <summary>Групування за «кошиками» замість точних значень — тримає кардинальність низькою.</summary>
    private static string Bucket(int count) => count switch
    {
        <= 1 => "1",
        <= 5 => "2-5",
        <= 20 => "6-20",
        _ => "20+"
    };

    public void Dispose() => _meter.Dispose();

    private sealed class OperationTimer : IDisposable
    {
        private readonly BusinessMetrics _metrics;
        private readonly string _operation;
        private readonly Stopwatch _stopwatch = Stopwatch.StartNew();

        public OperationTimer(BusinessMetrics metrics, string operation)
        {
            _metrics = metrics;
            _operation = operation;
        }

        /// <summary>Позначити операцію невдалою (за замовчуванням вважається успішною).</summary>
        public bool Failed { get; set; }

        public void Dispose()
        {
            _stopwatch.Stop();
            _metrics.RecordDuration(_operation, _stopwatch.Elapsed.TotalMilliseconds, !Failed);
        }
    }
}
