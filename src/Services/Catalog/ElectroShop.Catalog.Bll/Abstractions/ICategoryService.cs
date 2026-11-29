using ElectroShop.Catalog.Bll.Dtos;

namespace ElectroShop.Catalog.Bll.Abstractions;

public interface ICategoryService
{
    Task<IReadOnlyList<CategoryDto>> GetAllAsync(CancellationToken ct = default);

    /// <summary>Explicit Loading: товари категорії довантажуються ОКРЕМИМ запитом.</summary>
    Task<IReadOnlyList<ProductListItemDto>> GetProductsExplicitAsync(int categoryId, bool loadProducts = true, CancellationToken ct = default);

    /// <summary>LINQ-запит M:N через проміжну сутність (із власним полем AddedAt).</summary>
    Task<IReadOnlyList<ProductListItemDto>> GetProductsViaLinkAsync(int categoryId, int page, int pageSize, CancellationToken ct = default);

    Task<IReadOnlyDictionary<string, int>> GetProductCountByCategoryAsync(CancellationToken ct = default);

    Task<IReadOnlyList<ProductCategoryDto>> GetCategoriesOfProductAsync(long productId, CancellationToken ct = default);
}
