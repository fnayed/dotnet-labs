using ElectroShop.Catalog.Bll.Dtos;

namespace ElectroShop.Catalog.Bll.Abstractions;

public interface IProductService
{
    Task<PagedResult<ProductListItemDto>> GetListAsync(ProductQuery query, CancellationToken ct = default);

    Task<ProductDto> GetByIdAsync(long id, CancellationToken ct = default);

    Task<ProductDto> CreateAsync(CreateProductDto dto, CancellationToken ct = default);

    Task UpdateAsync(long id, UpdateProductDto dto, CancellationToken ct = default);

    Task<int> RemoveStockAsync(long id, int quantity, CancellationToken ct = default);

    Task<int> AddStockAsync(long id, int quantity, CancellationToken ct = default);

    Task AssignCategoryAsync(long id, int categoryId, bool isPrimary, CancellationToken ct = default);

    Task DeleteAsync(long id, CancellationToken ct = default);

    Task<IReadOnlyList<ProductListItemDto>> GetLowStockAsync(int threshold, CancellationToken ct = default);
}
