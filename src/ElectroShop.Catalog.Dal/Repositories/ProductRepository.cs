using ElectroShop.Catalog.Dal.Abstractions;
using ElectroShop.Catalog.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace ElectroShop.Catalog.Dal.Repositories;

/// <summary>
/// РЕПОЗИТОРІЙ №1 — EAGER LOADING.
/// Пов'язані дані завантажуються ОДНИМ запитом разом з основною сутністю
/// (Include / ThenInclude). У лозі SQL видно один SELECT із JOIN'ами.
/// </summary>
public sealed class ProductRepository : GenericRepository<Product>, IProductRepository
{
    public ProductRepository(CatalogDbContext context) : base(context) { }

    /// <summary>Картка товару з усім пов'язаним — ОДИН запит.</summary>
    public Task<Product?> GetCardAsync(long id, CancellationToken ct = default)
        => Set.AsNoTracking()
              .Include(p => p.Brand)
              .Include(p => p.Detail)
              .Include(p => p.Images)
              .Include(p => p.ProductCategories)
                  .ThenInclude(pc => pc.Category)
              .FirstOrDefaultAsync(p => p.Id == id, ct);

    /// <summary>Товар для зміни стану — з відстеженням (tracking) і позиціями агрегату.</summary>
    public Task<Product?> GetForUpdateAsync(long id, CancellationToken ct = default)
        => Set.Include(p => p.Detail)
              .Include(p => p.Images)
              .Include(p => p.ProductCategories)
              .FirstOrDefaultAsync(p => p.Id == id, ct);

    public Task<bool> SkuExistsAsync(string sku, long? exceptId = null, CancellationToken ct = default)
        => Set.AnyAsync(p => p.Sku == sku && (exceptId == null || p.Id != exceptId), ct);
}
