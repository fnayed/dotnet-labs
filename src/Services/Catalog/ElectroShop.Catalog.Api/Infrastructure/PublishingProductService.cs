using ElectroShop.Catalog.Bll.Abstractions;
using ElectroShop.Catalog.Bll.Dtos;
using ElectroShop.ServiceDefaults.Messaging;
using ElectroShop.ServiceDefaults.Metrics;

namespace ElectroShop.Catalog.Api.Infrastructure;

/// <summary>
/// Лаб. 08: Каталог — ВЛАСНИК даних товару (політика дублювання з Лаб. 01),
/// тому саме він публікує події про зміни. Споживачі оновлюють свої копії:
/// Замовлення — рядок локального довідника Products, Відгуки — денормалізований
/// productName.
///
/// Порядок важливий: спершу зміни зберігаються в БД, і ЛИШЕ ТОДІ публікується
/// подія. Якщо процес упаде між цими кроками, зміна збережеться, а подія
/// загубиться — повну гарантію дає Transactional Outbox (за бажанням).
/// </summary>
public sealed class PublishingProductService : IProductService
{
    private readonly IProductService _inner;
    private readonly IEventPublisher _publisher;
    private readonly BusinessMetrics _metrics;
    private readonly ILogger<PublishingProductService> _logger;

    public PublishingProductService(
        IProductService inner,
        IEventPublisher publisher,
        BusinessMetrics metrics,
        ILogger<PublishingProductService> logger)
    {
        _inner = inner;
        _publisher = publisher;
        _metrics = metrics;
        _logger = logger;
    }

    public Task<PagedResult<ProductListItemDto>> GetListAsync(ProductQuery query, CancellationToken ct = default)
        => _inner.GetListAsync(query, ct);

    public Task<ProductDto> GetByIdAsync(long id, CancellationToken ct = default)
        => _inner.GetByIdAsync(id, ct);

    public Task<IReadOnlyList<ProductListItemDto>> GetLowStockAsync(int threshold, CancellationToken ct = default)
        => _inner.GetLowStockAsync(threshold, ct);

    public async Task<ProductDto> CreateAsync(CreateProductDto dto, CancellationToken ct = default)
    {
        var created = await _inner.CreateAsync(dto, ct);      // 1) зміни збережено

        await _publisher.PublishAsync(new ProductChangedIntegrationEvent   // 2) лише тоді — подія
        {
            ProductId = created.Id,
            Sku = created.Sku,
            Name = created.Name,
            BrandName = created.BrandName,
            Price = created.Price,
            IsActive = created.IsActive
        }, MessagingTopology.CatalogExchange, ct);

        _metrics.ProductUpdated("create");
        return created;
    }

    public async Task UpdateAsync(long id, UpdateProductDto dto, CancellationToken ct = default)
    {
        var before = await _inner.GetByIdAsync(id, ct);       // стан до зміни — для події

        await _inner.UpdateAsync(id, dto, ct);                // 1) збережено

        if (before.Price != dto.Price)
        {
            await _publisher.PublishAsync(new ProductPriceChangedIntegrationEvent
            {
                ProductId = id,
                Sku = before.Sku,
                OldPrice = before.Price,
                NewPrice = dto.Price
            }, MessagingTopology.CatalogExchange, ct);
        }

        if (!string.Equals(before.Name, dto.Name, StringComparison.Ordinal))
        {
            await _publisher.PublishAsync(new ProductRenamedIntegrationEvent
            {
                ProductId = id,
                OldName = before.Name,
                NewName = dto.Name
            }, MessagingTopology.CatalogExchange, ct);
        }

        _metrics.ProductUpdated("update");
        _logger.LogInformation("Зміни товару {ProductId} опубліковано подіями", id);
    }

    public Task<int> RemoveStockAsync(long id, int quantity, CancellationToken ct = default)
        => _inner.RemoveStockAsync(id, quantity, ct);

    public Task<int> AddStockAsync(long id, int quantity, CancellationToken ct = default)
        => _inner.AddStockAsync(id, quantity, ct);

    public Task AssignCategoryAsync(long id, int categoryId, bool isPrimary, CancellationToken ct = default)
        => _inner.AssignCategoryAsync(id, categoryId, isPrimary, ct);

    public async Task DeleteAsync(long id, CancellationToken ct = default)
    {
        var before = await _inner.GetByIdAsync(id, ct);

        await _inner.DeleteAsync(id, ct);

        await _publisher.PublishAsync(new ProductChangedIntegrationEvent
        {
            ProductId = id,
            Sku = before.Sku,
            Name = before.Name,
            BrandName = before.BrandName,
            Price = before.Price,
            IsActive = false                                   // споживачі деактивують копію
        }, MessagingTopology.CatalogExchange, ct);

        _metrics.ProductUpdated("delete");
    }
}
