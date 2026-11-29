using ElectroShop.Catalog.Bll.Abstractions;
using ElectroShop.Catalog.Bll.Dtos;
using ElectroShop.ServiceDefaults.Caching;

namespace ElectroShop.Catalog.Api.Infrastructure;

/// <summary>
/// Лаб. 06: кеш-декоратор над бізнес-сервісом каталогу (read-heavy дані, які
/// рідко змінюються). Бізнес-логіка з Лаб. 03 не змінювалася — декоратор лише
/// обгортає її cache-aside'ом:
///
///   читання:  L1 (пам'ять) → L2 (Redis) → БД, рівні заповнюються на зворотному шляху;
///   запис:    інвалідація пов'язаних ключів СИНХРОННО з операцією, інакше
///             наступний клієнт отримав би застарілі дані.
///
/// Ключі мають передбачувану схему (catalog:product:{id}, catalog:list:{hash}),
/// щоб їх можна було інвалідувати групами.
/// </summary>
public sealed class CachedProductService : IProductService
{
    private const string ProductKeyPrefix = "catalog:product:";
    private const string LowStockKey = "catalog:low-stock:";

    private static readonly TimeSpan ProductL1 = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan ProductL2 = TimeSpan.FromMinutes(10);

    private readonly IProductService _inner;
    private readonly ITwoLevelCache _cache;
    private readonly ILogger<CachedProductService> _logger;

    public CachedProductService(
        IProductService inner,
        ITwoLevelCache cache,
        ILogger<CachedProductService> logger)
    {
        _inner = inner;
        _cache = cache;
        _logger = logger;
    }

    /// <summary>Картка товару — найчастіший read-heavy запит, кешується на обох рівнях.</summary>
    public async Task<ProductDto> GetByIdAsync(long id, CancellationToken ct = default)
    {
        var cached = await _cache.GetOrCreateAsync(
            $"{ProductKeyPrefix}{id}",
            async token => await _inner.GetByIdAsync(id, token),
            ProductL1, ProductL2, ct);

        return cached!;      // NotFound всередині кидає виняток до запису в кеш
    }

    /// <summary>Списки залежать від багатьох параметрів — кешуємо коротко, лише L1+L2 за хешем запиту.</summary>
    public Task<PagedResult<ProductListItemDto>> GetListAsync(ProductQuery query, CancellationToken ct = default)
    {
        var key = $"catalog:list:{query.Page}:{query.PageSize}:{query.Search}:{query.BrandId}:" +
                  $"{query.CategoryId}:{query.MinPrice}:{query.MaxPrice}:{query.OnlyInStock}:" +
                  $"{query.SortBy}:{query.SortDir}";

        return _cache.GetOrCreateAsync(
            key,
            async token => await _inner.GetListAsync(query, token),
            TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(2), ct)!;
    }

    public async Task<IReadOnlyList<ProductListItemDto>> GetLowStockAsync(int threshold, CancellationToken ct = default)
    {
        var cached = await _cache.GetOrCreateAsync(
            $"{LowStockKey}{threshold}",
            async token =>
            {
                var items = await _inner.GetLowStockAsync(threshold, token);
                return items.ToList();
            },
            TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(2), ct);

        return cached ?? new List<ProductListItemDto>();
    }

    // --- операції запису: інвалідація одразу після зміни ---------------------

    public async Task<ProductDto> CreateAsync(CreateProductDto dto, CancellationToken ct = default)
    {
        var created = await _inner.CreateAsync(dto, ct);
        await InvalidateAsync(created.Id, "створення товару", ct);
        return created;
    }

    public async Task UpdateAsync(long id, UpdateProductDto dto, CancellationToken ct = default)
    {
        await _inner.UpdateAsync(id, dto, ct);
        await InvalidateAsync(id, "оновлення товару", ct);
    }

    public async Task<int> RemoveStockAsync(long id, int quantity, CancellationToken ct = default)
    {
        var stock = await _inner.RemoveStockAsync(id, quantity, ct);
        await InvalidateAsync(id, "списання залишку", ct);
        return stock;
    }

    public async Task<int> AddStockAsync(long id, int quantity, CancellationToken ct = default)
    {
        var stock = await _inner.AddStockAsync(id, quantity, ct);
        await InvalidateAsync(id, "поповнення залишку", ct);
        return stock;
    }

    public async Task AssignCategoryAsync(long id, int categoryId, bool isPrimary, CancellationToken ct = default)
    {
        await _inner.AssignCategoryAsync(id, categoryId, isPrimary, ct);
        await InvalidateAsync(id, "зміна категорій", ct);
    }

    public async Task DeleteAsync(long id, CancellationToken ct = default)
    {
        await _inner.DeleteAsync(id, ct);
        await InvalidateAsync(id, "видалення товару", ct);
    }

    /// <summary>
    /// Видаляє картку товару та пов'язані списки. Причина інвалідації логується —
    /// так у Dashboard видно, чому кеш очистився.
    /// </summary>
    private async Task InvalidateAsync(long productId, string reason, CancellationToken ct)
    {
        await _cache.RemoveAsync($"{ProductKeyPrefix}{productId}", ct);
        await _cache.RemoveAsync($"{LowStockKey}10", ct);

        _logger.LogInformation(
            "Інвалідація кешу товару {ProductId}: {Reason}", productId, reason);
    }
}
