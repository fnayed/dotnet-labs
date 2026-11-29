using Ardalis.Specification;
using ElectroShop.Catalog.Domain.Entities;

namespace ElectroShop.Catalog.Domain.Specifications;

/// <summary>
/// Specification pattern: критерії вибірки описані окремо від репозиторію.
/// Репозиторій лише застосовує специфікацію (WithSpecification) і виконує
/// ОДИН SQL-запит; самі специфікації не залежать від EF і тестуються окремо.
/// </summary>
public sealed class ProductsByFilterSpec : Specification<Product>
{
    public ProductsByFilterSpec(
        string? search = null,
        int? brandId = null,
        int? categoryId = null,
        decimal? minPrice = null,
        decimal? maxPrice = null,
        bool onlyInStock = false,
        string sortBy = "name",
        bool descending = false,
        int? skip = null,
        int? take = null)
    {
        Query.Where(p => !p.IsDeleted);

        if (!string.IsNullOrWhiteSpace(search))
            Query.Where(p => p.Name.Contains(search) || p.Sku.Contains(search));

        if (brandId is not null)
            Query.Where(p => p.BrandId == brandId);

        if (categoryId is not null)
            Query.Where(p => p.ProductCategories.Any(pc => pc.CategoryId == categoryId));

        if (minPrice is not null)
            Query.Where(p => p.Price >= minPrice);

        if (maxPrice is not null)
            Query.Where(p => p.Price <= maxPrice);

        if (onlyInStock)
            Query.Where(p => p.StockQuantity > 0 && p.IsActive);

        // Сортування лише за ДОЗВОЛЕНИМИ полями — захист від довільних виразів.
        switch (sortBy.ToLowerInvariant())
        {
            case "price":
                if (descending) Query.OrderByDescending(p => p.Price); else Query.OrderBy(p => p.Price);
                break;
            case "created":
                if (descending) Query.OrderByDescending(p => p.CreatedAt); else Query.OrderBy(p => p.CreatedAt);
                break;
            case "stock":
                if (descending) Query.OrderByDescending(p => p.StockQuantity); else Query.OrderBy(p => p.StockQuantity);
                break;
            default:
                if (descending) Query.OrderByDescending(p => p.Name); else Query.OrderBy(p => p.Name);
                break;
        }

        if (skip is not null) Query.Skip(skip.Value);
        if (take is not null) Query.Take(take.Value);
    }
}

/// <summary>
/// Друга специфікація з іншими критеріями — працює через той самий
/// WithSpecification() без жодних змін у репозиторії.
/// </summary>
public sealed class ProductWithDetailsSpec : Specification<Product>, ISingleResultSpecification<Product>
{
    public ProductWithDetailsSpec(long productId)
    {
        Query.Where(p => p.Id == productId && !p.IsDeleted)
             .Include(p => p.Brand)
             .Include(p => p.Detail)
             .Include(p => p.Images)
             .Include(p => p.ProductCategories)
                 .ThenInclude(pc => pc.Category)
             .AsNoTracking();
    }
}

/// <summary>Товари, яких лишилося мало, — для звіту закупівель.</summary>
public sealed class LowStockProductsSpec : Specification<Product>
{
    public LowStockProductsSpec(int threshold)
    {
        Query.Where(p => !p.IsDeleted && p.IsActive && p.StockQuantity <= threshold)
             .Include(p => p.Brand)
             .OrderBy(p => p.StockQuantity)
             .AsNoTracking();
    }
}
