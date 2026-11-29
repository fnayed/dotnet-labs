using ElectroShop.Catalog.Dal.Abstractions;
using ElectroShop.Catalog.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace ElectroShop.Catalog.Dal.Repositories;

/// <summary>
/// РЕПОЗИТОРІЙ №3 — LINQ-запит M:N ЧЕРЕЗ ПРОМІЖНУ СУТНІСТЬ.
/// Вибірка «багато до багатьох» будується по ProductCategories, що дає доступ
/// до власного поля проміжної сутності (AddedAt) — з автоматичним M:N це було б
/// неможливо.
/// </summary>
public sealed class ProductCategoryRepository : GenericRepository<ProductCategory>, IProductCategoryRepository
{
    public ProductCategoryRepository(CatalogDbContext context) : base(context) { }

    /// <summary>Товари категорії, відсортовані за датою додавання в категорію.</summary>
    public async Task<IReadOnlyList<Product>> GetProductsOfCategoryAsync(
        int categoryId, int skip = 0, int take = 20, CancellationToken ct = default)
        => await Set.AsNoTracking()
                    .Where(pc => pc.CategoryId == categoryId)
                    .OrderByDescending(pc => pc.AddedAt)       // власне поле проміжної сутності
                    .Skip(skip).Take(take)
                    .Select(pc => pc.Product!)
                    .ToListAsync(ct);

    /// <summary>Категорії товару разом із датою додавання (проєкція з проміжної сутності).</summary>
    public async Task<IReadOnlyList<(int CategoryId, string CategoryName, DateTime AddedAt, bool IsPrimary)>>
        GetCategoriesOfProductAsync(long productId, CancellationToken ct = default)
    {
        var rows = await Set.AsNoTracking()
                            .Where(pc => pc.ProductId == productId)
                            .OrderBy(pc => pc.SortOrder)
                            .Select(pc => new
                            {
                                pc.CategoryId,
                                CategoryName = pc.Category!.Name,
                                pc.AddedAt,
                                pc.IsPrimary
                            })
                            .ToListAsync(ct);

        return rows.Select(r => (r.CategoryId, r.CategoryName, r.AddedAt, r.IsPrimary)).ToList();
    }

    /// <summary>Скільки товарів у кожній категорії — агрегація по проміжній таблиці.</summary>
    public async Task<IReadOnlyDictionary<string, int>> GetProductCountByCategoryAsync(CancellationToken ct = default)
        => await Set.AsNoTracking()
                    .GroupBy(pc => pc.Category!.Name)
                    .Select(g => new { Category = g.Key, Count = g.Count() })
                    .ToDictionaryAsync(x => x.Category, x => x.Count, ct);

    public Task<ProductCategory?> GetLinkAsync(long productId, int categoryId, CancellationToken ct = default)
        => Set.FirstOrDefaultAsync(pc => pc.ProductId == productId && pc.CategoryId == categoryId, ct);
}
