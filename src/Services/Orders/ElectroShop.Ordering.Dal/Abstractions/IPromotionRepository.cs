using ElectroShop.Ordering.Domain.Models;

namespace ElectroShop.Ordering.Dal.Abstractions;

/// <summary>Акції (Dapper) — другий репозиторій зі спільною базою BaseDapperRepository&lt;T&gt;.</summary>
public interface IPromotionRepository : IGenericRepository<Promotion>
{
    Task<Promotion?> GetActiveByCodeAsync(string code, DateTime onDate, CancellationToken ct = default);

    /// <summary>Виклик процедури ord.usp_Order_ApplyPromotion (Лаб. 01).</summary>
    Task ApplyToOrderAsync(long orderId, string promotionCode, CancellationToken ct = default);
}
