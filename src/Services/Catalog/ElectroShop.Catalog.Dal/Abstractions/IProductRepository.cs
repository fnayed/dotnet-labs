using ElectroShop.Catalog.Domain.Entities;

namespace ElectroShop.Catalog.Dal.Abstractions;

/// <summary>Специфічні запити товарів (Eager Loading) — поверх Generic Repository.</summary>
public interface IProductRepository : IGenericRepository<Product>
{
    Task<Product?> GetCardAsync(long id, CancellationToken ct = default);

    Task<Product?> GetForUpdateAsync(long id, CancellationToken ct = default);

    Task<bool> SkuExistsAsync(string sku, long? exceptId = null, CancellationToken ct = default);
}
