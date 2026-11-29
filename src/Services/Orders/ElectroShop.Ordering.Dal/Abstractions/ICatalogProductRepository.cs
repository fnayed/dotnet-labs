using ElectroShop.Ordering.Domain.Models;

namespace ElectroShop.Ordering.Dal.Abstractions;

/// <summary>
/// Локальна копія довідника Каталогу (Dapper). Сервіс Замовлень не редагує
/// Name/Price — лише резервує залишок під час підтвердження замовлення.
/// </summary>
public interface ICatalogProductRepository : IGenericRepository<CatalogProduct>
{
    Task<IReadOnlyList<CatalogProduct>> GetByIdsAsync(IEnumerable<long> ids, CancellationToken ct = default);

    /// <summary>
    /// Списує залишок товару в межах поточної транзакції.
    /// Повертає false, якщо товару не вистачає (рядок не оновлено).
    /// </summary>
    Task<bool> TryRemoveStockAsync(long productId, int quantity, CancellationToken ct = default);
}
