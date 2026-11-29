using ElectroShop.Catalog.Domain.Entities;

namespace ElectroShop.Catalog.Dal.Abstractions;

/// <summary>Запити M:N через проміжну сутність із її власним полем AddedAt.</summary>
public interface IProductCategoryRepository : IGenericRepository<ProductCategory>
{
    Task<IReadOnlyList<Product>> GetProductsOfCategoryAsync(int categoryId, int skip = 0, int take = 20, CancellationToken ct = default);

    Task<IReadOnlyList<(int CategoryId, string CategoryName, DateTime AddedAt, bool IsPrimary)>>
        GetCategoriesOfProductAsync(long productId, CancellationToken ct = default);

    Task<IReadOnlyDictionary<string, int>> GetProductCountByCategoryAsync(CancellationToken ct = default);

    Task<ProductCategory?> GetLinkAsync(long productId, int categoryId, CancellationToken ct = default);
}
