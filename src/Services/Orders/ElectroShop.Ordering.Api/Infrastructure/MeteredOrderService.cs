using ElectroShop.Ordering.Bll.Abstractions;
using ElectroShop.Ordering.Bll.Dtos;
using ElectroShop.ServiceDefaults.Metrics;

namespace ElectroShop.Ordering.Api.Infrastructure;

/// <summary>
/// Лаб. 07: декоратор, що знімає бізнес-метрики з операцій сервісу замовлень.
/// Бізнес-логіка з Лаб. 02 не змінювалася.
///
/// Лічильники зростають ПІСЛЯ успішної операції; тривалість записується для
/// ВСІХ виконань, включно з невдалими, — інакше картина продуктивності
/// була б викривлена (повільні помилки просто зникли б зі статистики).
/// </summary>
public sealed class MeteredOrderService : IOrderService
{
    private readonly IOrderService _inner;
    private readonly BusinessMetrics _metrics;

    public MeteredOrderService(IOrderService inner, BusinessMetrics metrics)
    {
        _inner = inner;
        _metrics = metrics;
    }

    public Task<OrderDto> GetByIdAsync(long id, CancellationToken ct = default)
        => _inner.GetByIdAsync(id, ct);

    public Task<IReadOnlyList<OrderDto>> GetByCustomerAsync(
        long customerId, string? status, int page, int pageSize, CancellationToken ct = default)
        => _inner.GetByCustomerAsync(customerId, status, page, pageSize, ct);

    public async Task<OrderDto> CreateAsync(CreateOrderDto dto, CancellationToken ct = default)
    {
        using var timer = _metrics.MeasureOperation("order.create");

        var created = await _inner.CreateAsync(dto, ct);

        _metrics.OrderCreated(created.Status, created.Items.Count);
        return created;
    }

    public async Task ConfirmAsync(long orderId, CancellationToken ct = default)
    {
        using var timer = _metrics.MeasureOperation("order.confirm");

        await _inner.ConfirmAsync(orderId, ct);

        _metrics.OrderConfirmed();
    }

    public async Task ChangeStatusAsync(long orderId, ChangeOrderStatusDto dto, CancellationToken ct = default)
    {
        using var timer = _metrics.MeasureOperation("order.change-status");

        await _inner.ChangeStatusAsync(orderId, dto, ct);

        if (string.Equals(dto.Status, "Cancelled", StringComparison.OrdinalIgnoreCase))
            _metrics.OrderCancelled(dto.Reason ?? "не вказано");
    }

    public Task<IReadOnlyList<OrderStatusHistoryDto>> GetHistoryAsync(long orderId, CancellationToken ct = default)
        => _inner.GetHistoryAsync(orderId, ct);
}
