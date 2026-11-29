using ElectroShop.Ordering.Domain.Models;

namespace ElectroShop.Ordering.Dal.Abstractions;

/// <summary>Репозиторій замовлень (Dapper) — успадковує узагальнений CRUD і додає свої запити.</summary>
public interface IOrderRepository : IGenericRepository<Order>
{
    /// <summary>Замовлення з позиціями одним запитом (Dapper multi-mapping).</summary>
    Task<Order?> GetWithItemsAsync(long id, CancellationToken ct = default);

    Task<IReadOnlyList<Order>> GetByCustomerAsync(long customerId, string? status, int page, int pageSize, CancellationToken ct = default);

    /// <summary>Додає позицію зі ЗНІМКОМ назви та ціни товару.</summary>
    Task<long> AddItemAsync(OrderItem item, CancellationToken ct = default);

    /// <summary>Перераховує TotalAmount за позиціями.</summary>
    Task RecalculateTotalAsync(long orderId, CancellationToken ct = default);

    /// <summary>Виклик збережуваної процедури ord.usp_Order_ChangeStatus (Лаб. 01).</summary>
    Task ChangeStatusAsync(long orderId, string newStatusCode, string? reason, CancellationToken ct = default);

    Task<string?> GetStatusCodeAsync(long orderId, CancellationToken ct = default);

    Task<IReadOnlyList<OrderStatusHistoryEntry>> GetStatusHistoryAsync(long orderId, CancellationToken ct = default);
}
