using AutoMapper;
using ElectroShop.Catalog.Bll.Abstractions;
using ElectroShop.Catalog.Bll.Dtos;
using ElectroShop.Catalog.Dal.Abstractions;
using ElectroShop.Catalog.Domain.Entities;
using ElectroShop.Catalog.Domain.Exceptions;
using ElectroShop.Catalog.Domain.Specifications;
using Microsoft.Extensions.Logging;

namespace ElectroShop.Catalog.Bll.Services;

/// <summary>
/// Бізнес-логіка каталогу. Сервіс не працює з EF напряму — лише через
/// репозиторії та Unit of Work. Правила самої сутності (ціна &gt; 0, достатній
/// залишок) перевіряє сутність; сервіс перевіряє правила, для яких потрібні
/// інші дані з БД (унікальність SKU, існування бренду).
/// </summary>
public sealed class ProductService : IProductService
{
    private readonly IUnitOfWork _uow;
    private readonly IMapper _mapper;
    private readonly ILogger<ProductService> _logger;

    public ProductService(IUnitOfWork uow, IMapper mapper, ILogger<ProductService> logger)
    {
        _uow = uow;
        _mapper = mapper;
        _logger = logger;
    }

    /// <summary>
    /// Список із пагінацією, фільтрацією та сортуванням НА РІВНІ БД:
    /// критерії описані специфікацією, Skip/Take застосовуються до ToListAsync,
    /// а totalCount рахує окремий COUNT без пагінації.
    /// </summary>
    public async Task<PagedResult<ProductListItemDto>> GetListAsync(ProductQuery query, CancellationToken ct = default)
    {
        var countSpec = new ProductsByFilterSpec(
            query.Search, query.BrandId, query.CategoryId,
            query.MinPrice, query.MaxPrice, query.OnlyInStock,
            query.SortBy, query.Descending);

        var pageSpec = new ProductsByFilterSpec(
            query.Search, query.BrandId, query.CategoryId,
            query.MinPrice, query.MaxPrice, query.OnlyInStock,
            query.SortBy, query.Descending,
            skip: query.Skip, take: query.PageSize);

        var totalCount = await _uow.Products.CountAsync(countSpec, ct);      // COUNT(*) рахує БД
        var items = await _uow.Products.ListAsync(pageSpec, ct);             // SELECT … OFFSET/FETCH

        var dtos = items.Select(_mapper.Map<ProductListItemDto>).ToList();

        _logger.LogInformation(
            "Вибірка товарів: сторінка {Page}/{TotalPages}, знайдено {TotalCount}",
            query.Page, Math.Ceiling(totalCount / (double)query.PageSize), totalCount);

        return new PagedResult<ProductListItemDto>(dtos, totalCount, query.Page, query.PageSize);
    }

    /// <summary>Картка товару — EAGER LOADING, один SQL-запит.</summary>
    public async Task<ProductDto> GetByIdAsync(long id, CancellationToken ct = default)
    {
        var product = await _uow.Products.GetCardAsync(id, ct)
                      ?? throw new EntityNotFoundException("Товар", id);

        return _mapper.Map<ProductDto>(product);
    }

    public async Task<ProductDto> CreateAsync(CreateProductDto dto, CancellationToken ct = default)
    {
        // Правило, для якого потрібен стан БД: унікальність SKU.
        if (await _uow.Products.SkuExistsAsync(dto.Sku, null, ct))
            throw new ConflictException($"Товар з артикулом '{dto.Sku}' вже існує.");

        if (await _uow.Brands.GetByIdAsync(dto.BrandId, ct) is null)
            throw new EntityNotFoundException("Бренд", dto.BrandId);

        // Правила самої сутності перевіряє конструктор (ціна > 0, непорожні поля).
        var product = new Product(dto.Sku, dto.Name, dto.Price, dto.BrandId, dto.StockQuantity);

        product.SetDetail(new ProductDetail(dto.Description, dto.WeightGrams, dto.WarrantyMonths));

        if (!string.IsNullOrWhiteSpace(dto.ImageUrl))
            product.AddImage(dto.ImageUrl!, dto.Name, isPrimary: true);

        if (dto.PrimaryCategoryId is { } categoryId)
        {
            if (await _uow.Categories.GetByIdAsync(categoryId, ct) is null)
                throw new EntityNotFoundException("Категорія", categoryId);

            product.AssignCategory(categoryId, isPrimary: true, addedBy: "api");
        }

        await _uow.Products.AddAsync(product, ct);
        await _uow.SaveChangesAsync(ct);       // ОДИН запис у базу наприкінці операції

        _logger.LogInformation("Створено товар {ProductId} ({Sku})", product.Id, product.Sku);

        return await GetByIdAsync(product.Id, ct);
    }

    public async Task UpdateAsync(long id, UpdateProductDto dto, CancellationToken ct = default)
    {
        var product = await _uow.Products.GetForUpdateAsync(id, ct)
                      ?? throw new EntityNotFoundException("Товар", id);

        product.Rename(dto.Name);
        product.ChangePrice(dto.Price);        // перевірку робить сутність

        await _uow.SaveChangesAsync(ct);
    }

    /// <summary>Списання залишку — бізнес-правило живе в сутності (RemoveStock).</summary>
    public async Task<int> RemoveStockAsync(long id, int quantity, CancellationToken ct = default)
    {
        var product = await _uow.Products.GetForUpdateAsync(id, ct)
                      ?? throw new EntityNotFoundException("Товар", id);

        product.RemoveStock(quantity);         // нестача → DomainException → 409
        await _uow.SaveChangesAsync(ct);

        _logger.LogInformation("Списано {Quantity} од. товару {ProductId}, залишок {Stock}",
            quantity, id, product.StockQuantity);

        return product.StockQuantity;
    }

    public async Task<int> AddStockAsync(long id, int quantity, CancellationToken ct = default)
    {
        var product = await _uow.Products.GetForUpdateAsync(id, ct)
                      ?? throw new EntityNotFoundException("Товар", id);

        product.AddStock(quantity);
        await _uow.SaveChangesAsync(ct);

        return product.StockQuantity;
    }

    public async Task AssignCategoryAsync(long id, int categoryId, bool isPrimary, CancellationToken ct = default)
    {
        var product = await _uow.Products.GetForUpdateAsync(id, ct)
                      ?? throw new EntityNotFoundException("Товар", id);

        if (await _uow.Categories.GetByIdAsync(categoryId, ct) is null)
            throw new EntityNotFoundException("Категорія", categoryId);

        product.AssignCategory(categoryId, isPrimary, "api");   // повторне призначення → DomainException → 409
        await _uow.SaveChangesAsync(ct);
    }

    public async Task DeleteAsync(long id, CancellationToken ct = default)
    {
        var product = await _uow.Products.GetForUpdateAsync(id, ct)
                      ?? throw new EntityNotFoundException("Товар", id);

        product.MarkDeleted();                 // м'яке видалення
        await _uow.SaveChangesAsync(ct);
    }

    /// <summary>Друга специфікація через той самий репозиторій — звіт про малі залишки.</summary>
    public async Task<IReadOnlyList<ProductListItemDto>> GetLowStockAsync(int threshold, CancellationToken ct = default)
    {
        var items = await _uow.Products.ListAsync(new LowStockProductsSpec(threshold), ct);
        return items.Select(_mapper.Map<ProductListItemDto>).ToList();
    }
}
