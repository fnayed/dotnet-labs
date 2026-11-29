using ElectroShop.Catalog.Bll.Abstractions;
using ElectroShop.Catalog.Domain.Exceptions;
using ElectroShop.Catalog.Grpc;
using Grpc.Core;

namespace ElectroShop.Catalog.Api.Grpc;

/// <summary>
/// gRPC-адаптер над бізнес-логікою каталогу — така сама «тонка» роль, як у
/// REST-контролера. Оскільки викликається той самий IProductService (загорнутий
/// у кеш-декоратор), кешування працює для обох протоколів без дублювання коду.
///
/// Доменні винятки перетворюються на RpcException з КОРЕКТНИМ статусом
/// (NotFound, InvalidArgument), а не на загальний Internal.
/// </summary>
public sealed class CatalogGrpcService : CatalogService.CatalogServiceBase
{
    private readonly IProductService _products;
    private readonly ICategoryService _categories;
    private readonly ILogger<CatalogGrpcService> _logger;

    public CatalogGrpcService(
        IProductService products,
        ICategoryService categories,
        ILogger<CatalogGrpcService> logger)
    {
        _products = products;
        _categories = categories;
        _logger = logger;
    }

    public override async Task<ProductReply> GetProduct(GetProductRequest request, ServerCallContext context)
    {
        if (request.Id <= 0)
            throw new RpcException(new Status(StatusCode.InvalidArgument, "Id товару має бути додатним."));

        try
        {
            // ServerCallContext.CancellationToken передається наскрізно в BLL і DAL.
            var dto = await _products.GetByIdAsync(request.Id, context.CancellationToken);
            return Map(dto);
        }
        catch (EntityNotFoundException ex)
        {
            throw new RpcException(new Status(StatusCode.NotFound, ex.Message));
        }
        catch (DomainException ex)
        {
            throw new RpcException(new Status(StatusCode.FailedPrecondition, ex.Message));
        }
    }

    public override async Task<ProductsReply> GetProducts(GetProductsRequest request, ServerCallContext context)
    {
        var reply = new ProductsReply();

        foreach (var id in request.Ids.Distinct())
        {
            try
            {
                reply.Products.Add(Map(await _products.GetByIdAsync(id, context.CancellationToken)));
            }
            catch (EntityNotFoundException)
            {
                // Пакетний запит не падає через один відсутній товар.
                _logger.LogWarning("gRPC GetProducts: товар {ProductId} не знайдено — пропущено", id);
            }
        }

        return reply;
    }

    public override async Task<CategoriesReply> GetCategories(GetCategoriesRequest request, ServerCallContext context)
    {
        var categories = await _categories.GetAllAsync(context.CancellationToken);

        var reply = new CategoriesReply();
        reply.Categories.AddRange(categories
            .Where(c => !request.OnlyRoot || c.ParentCategoryId is null)
            .Select(c => new CategoryReply
            {
                Id = c.Id,
                Name = c.Name,
                Slug = c.Slug,
                ParentCategoryId = c.ParentCategoryId ?? 0
            }));

        return reply;
    }

    private static ProductReply Map(Bll.Dtos.ProductDto dto) => new()
    {
        Id = dto.Id,
        Sku = dto.Sku,
        Name = dto.Name,
        Price = (double)dto.Price,
        StockQuantity = dto.StockQuantity,
        BrandName = dto.BrandName ?? string.Empty,
        IsActive = dto.IsActive,
        AverageRating = (double)(dto.AverageRating ?? 0m),
        ReviewsCount = dto.ReviewsCount
    };
}
