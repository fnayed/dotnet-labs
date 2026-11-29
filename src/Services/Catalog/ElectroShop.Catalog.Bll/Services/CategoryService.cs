using AutoMapper;
using ElectroShop.Catalog.Bll.Abstractions;
using ElectroShop.Catalog.Bll.Dtos;
using ElectroShop.Catalog.Dal.Abstractions;
using ElectroShop.Catalog.Domain.Exceptions;

namespace ElectroShop.Catalog.Bll.Services;

public sealed class CategoryService : ICategoryService
{
    private readonly IUnitOfWork _uow;
    private readonly IMapper _mapper;

    public CategoryService(IUnitOfWork uow, IMapper mapper)
    {
        _uow = uow;
        _mapper = mapper;
    }

    public async Task<IReadOnlyList<CategoryDto>> GetAllAsync(CancellationToken ct = default)
    {
        var categories = await _uow.Categories.GetAllAsync(ct);
        return categories.Select(_mapper.Map<CategoryDto>).ToList();
    }

    /// <summary>EXPLICIT LOADING — у лозі видно два SQL-запити.</summary>
    public async Task<IReadOnlyList<ProductListItemDto>> GetProductsExplicitAsync(
        int categoryId, bool loadProducts = true, CancellationToken ct = default)
    {
        var category = await _uow.Categories.GetWithProductsExplicitAsync(categoryId, loadProducts, ct)
                       ?? throw new EntityNotFoundException("Категорія", categoryId);

        return category.ProductCategories
                       .Where(pc => pc.Product is not null)
                       .Select(pc => _mapper.Map<ProductListItemDto>(pc.Product!))
                       .ToList();
    }

    /// <summary>M:N через проміжну сутність — сортування за її власним полем AddedAt.</summary>
    public async Task<IReadOnlyList<ProductListItemDto>> GetProductsViaLinkAsync(
        int categoryId, int page, int pageSize, CancellationToken ct = default)
    {
        if (page < 1) page = 1;
        if (pageSize is < 1 or > 100) pageSize = 20;

        var products = await _uow.ProductCategories.GetProductsOfCategoryAsync(
            categoryId, (page - 1) * pageSize, pageSize, ct);

        return products.Select(_mapper.Map<ProductListItemDto>).ToList();
    }

    public Task<IReadOnlyDictionary<string, int>> GetProductCountByCategoryAsync(CancellationToken ct = default)
        => _uow.ProductCategories.GetProductCountByCategoryAsync(ct);

    public async Task<IReadOnlyList<ProductCategoryDto>> GetCategoriesOfProductAsync(
        long productId, CancellationToken ct = default)
    {
        if (await _uow.Products.GetByIdAsync(productId, ct) is null)
            throw new EntityNotFoundException("Товар", productId);

        var rows = await _uow.ProductCategories.GetCategoriesOfProductAsync(productId, ct);

        return rows.Select(r => new ProductCategoryDto
        {
            CategoryId = r.CategoryId,
            CategoryName = r.CategoryName,
            AddedAt = r.AddedAt,
            IsPrimary = r.IsPrimary
        }).ToList();
    }
}
