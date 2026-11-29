using ElectroShop.Catalog.Domain.Entities;

namespace ElectroShop.Catalog.Dal.Abstractions;

/// <summary>Специфічні запити категорій (Explicit Loading).</summary>
public interface ICategoryRepository : IGenericRepository<Category>
{
    Task<Category?> GetBySlugAsync(string slug, CancellationToken ct = default);

    Task<Category?> GetWithProductsExplicitAsync(int id, bool loadProducts = true, CancellationToken ct = default);

    Task<IReadOnlyList<Category>> LoadChildrenAsync(Category category, CancellationToken ct = default);
}
