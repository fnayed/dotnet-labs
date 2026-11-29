using ElectroShop.Catalog.Dal.Abstractions;
using ElectroShop.Catalog.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace ElectroShop.Catalog.Dal.Repositories;

/// <summary>
/// РЕПОЗИТОРІЙ №2 — EXPLICIT LOADING.
/// Основна сутність завантажується окремо, а пов'язані дані — ОКРЕМИМ запитом
/// і лише тоді, коли вони справді потрібні (Entry(...).Collection(...).LoadAsync()).
/// У лозі SQL видно два запити замість одного.
/// </summary>
public sealed class CategoryRepository : GenericRepository<Category>, ICategoryRepository
{
    public CategoryRepository(CatalogDbContext context) : base(context) { }

    public Task<Category?> GetBySlugAsync(string slug, CancellationToken ct = default)
        => Set.FirstOrDefaultAsync(c => c.Slug == slug, ct);

    /// <summary>
    /// Категорія + її товари, довантажені ОКРЕМИМ запитом.
    /// <paramref name="loadProducts"/> = false — другий запит узагалі не виконується.
    /// </summary>
    public async Task<Category?> GetWithProductsExplicitAsync(
        int id, bool loadProducts = true, CancellationToken ct = default)
    {
        // 1-й запит: сама категорія
        var category = await Set.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (category is null) return null;

        if (loadProducts)
        {
            // 2-й запит: пов'язані дані — лише коли потрібні
            await Context.Entry(category)
                         .Collection(c => c.ProductCategories!)
                         .Query()
                         .Include(pc => pc.Product)
                         .LoadAsync(ct);
        }

        return category;
    }

    /// <summary>Підкатегорії — теж окремим запитом (explicit loading).</summary>
    public async Task<IReadOnlyList<Category>> LoadChildrenAsync(Category category, CancellationToken ct = default)
    {
        await Context.Entry(category)
                     .Collection(c => c.Children!)
                     .LoadAsync(ct);

        return category.Children.ToList();
    }
}
