using ElectroShop.Ordering.Bll.Dtos;

namespace ElectroShop.Ordering.Bll.Abstractions;

public interface IOrderService
{
    Task<OrderDto> GetByIdAsync(long id, CancellationToken ct = default);

    Task<IReadOnlyList<OrderDto>> GetByCustomerAsync(long customerId, string? status, int page, int pageSize, CancellationToken ct = default);

    /// <summary>Транзакційне створення: замовлення + позиції зі знімками цін (+ акція).</summary>
    Task<OrderDto> CreateAsync(CreateOrderDto dto, CancellationToken ct = default);

    /// <summary>
    /// Бізнес-операція «підтвердити замовлення»: резервування залишків і перехід
    /// статусу в StockConfirmed — дві таблиці в ОДНІЙ транзакції.
    /// </summary>
    Task ConfirmAsync(long orderId, CancellationToken ct = default);

    Task ChangeStatusAsync(long orderId, ChangeOrderStatusDto dto, CancellationToken ct = default);

    Task<IReadOnlyList<OrderStatusHistoryDto>> GetHistoryAsync(long orderId, CancellationToken ct = default);
}
