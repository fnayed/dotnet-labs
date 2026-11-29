using ElectroShop.ServiceDefaults.Authorization;
using Microsoft.AspNetCore.Authorization;
using ElectroShop.Catalog.Bll.Abstractions;
using ElectroShop.Catalog.Bll.Dtos;
using FluentValidation;
using Microsoft.AspNetCore.Mvc;

namespace ElectroShop.Catalog.Api.Controllers;

/// <summary>
/// Товари каталогу. Контролер не звертається до DbContext — лише до сервісу BLL.
/// Валідатори FluentValidation викликаються ЯВНО (застарілий AddFluentValidation
/// не використовується); DataAnnotations перевіряє [ApiController] автоматично.
/// </summary>
[ApiController]
[Route("api/products")]
[Authorize]   // Лаб. 09
[Produces("application/json")]
public class ProductsController : ControllerBase
{
    private readonly IProductService _products;
    private readonly ICategoryService _categories;
    private readonly IValidator<CreateProductDto> _createValidator;
    private readonly IValidator<UpdateProductDto> _updateValidator;
    private readonly IValidator<ProductQuery> _queryValidator;

    public ProductsController(
        IProductService products,
        ICategoryService categories,
        IValidator<CreateProductDto> createValidator,
        IValidator<UpdateProductDto> updateValidator,
        IValidator<ProductQuery> queryValidator)
    {
        _products = products;
        _categories = categories;
        _createValidator = createValidator;
        _updateValidator = updateValidator;
        _queryValidator = queryValidator;
    }

    /// <summary>
    /// Список товарів із пагінацією, фільтрацією та сортуванням (виконуються в SQL).
    /// Метадані повертаються і в тілі відповіді, і заголовками X-Pagination-*.
    /// </summary>
    [HttpGet]
    [RequirePermission("products:read")]
    [ProducesResponseType(typeof(PagedResult<ProductListItemDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PagedResult<ProductListItemDto>>> GetProducts(
        [FromQuery] ProductQuery query, CancellationToken ct)
    {
        await _queryValidator.ValidateAndThrowAsync(query, ct);   // явний виклик валідатора

        var result = await _products.GetListAsync(query, ct);

        Response.Headers["X-Pagination-TotalCount"] = result.TotalCount.ToString();
        Response.Headers["X-Pagination-TotalPages"] = result.TotalPages.ToString();
        Response.Headers["X-Pagination-Page"] = result.Page.ToString();

        return Ok(result);
    }

    /// <summary>Картка товару (Eager Loading — один SQL-запит).</summary>
    [HttpGet("{id:long}", Name = nameof(GetProductById))]
    [RequirePermission("products:read")]
    [ProducesResponseType(typeof(ProductDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ProductDto>> GetProductById(long id, CancellationToken ct)
        => Ok(await _products.GetByIdAsync(id, ct));

    /// <summary>Категорії товару разом із датою додавання (M:N через проміжну сутність).</summary>
    [HttpGet("{id:long}/categories")]
    [ProducesResponseType(typeof(IReadOnlyList<ProductCategoryDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<ProductCategoryDto>>> GetProductCategories(long id, CancellationToken ct)
        => Ok(await _categories.GetCategoriesOfProductAsync(id, ct));

    /// <summary>Створює товар. Повторний SKU → 409.</summary>
    [HttpPost]
    [RequirePermission("products:create")]
    [ProducesResponseType(typeof(ProductDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ProductDto>> CreateProduct([FromBody] CreateProductDto dto, CancellationToken ct)
    {
        await _createValidator.ValidateAndThrowAsync(dto, ct);

        var created = await _products.CreateAsync(dto, ct);
        return CreatedAtAction(nameof(GetProductById), new { id = created.Id }, created);   // 201 + Location
    }

    /// <summary>Оновлює назву та ціну товару.</summary>
    [HttpPut("{id:long}")]
    [RequirePermission("products:update")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> UpdateProduct(long id, [FromBody] UpdateProductDto dto, CancellationToken ct)
    {
        await _updateValidator.ValidateAndThrowAsync(dto, ct);
        await _products.UpdateAsync(id, dto, ct);
        return NoContent();
    }

    /// <summary>Списує залишок (бізнес-правило в сутності): нестача → 409.</summary>
    [HttpPost("{id:long}/stock/remove")]
    [RequirePermission("products:update")]
    [ProducesResponseType(typeof(object), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> RemoveStock(long id, [FromBody] ChangeStockDto dto, CancellationToken ct)
        => Ok(new { productId = id, stockQuantity = await _products.RemoveStockAsync(id, dto.Quantity, ct) });

    /// <summary>Поповнює залишок.</summary>
    [HttpPost("{id:long}/stock/add")]
    [RequirePermission("products:publish")]
    [ProducesResponseType(typeof(object), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> AddStock(long id, [FromBody] ChangeStockDto dto, CancellationToken ct)
        => Ok(new { productId = id, stockQuantity = await _products.AddStockAsync(id, dto.Quantity, ct) });

    /// <summary>Додає товар у категорію (M:N із власним полем AddedAt).</summary>
    [HttpPost("{id:long}/categories/{categoryId:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> AssignCategory(
        long id, int categoryId, [FromQuery] bool isPrimary = false, CancellationToken ct = default)
    {
        await _products.AssignCategoryAsync(id, categoryId, isPrimary, ct);
        return NoContent();
    }

    /// <summary>М'яко видаляє товар.</summary>
    [HttpDelete("{id:long}")]
    [RequirePermission("products:delete")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteProduct(long id, CancellationToken ct)
    {
        await _products.DeleteAsync(id, ct);
        return NoContent();
    }

    /// <summary>Звіт про малі залишки — друга специфікація через той самий репозиторій.</summary>
    [HttpGet("low-stock")]
    [ProducesResponseType(typeof(IReadOnlyList<ProductListItemDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<ProductListItemDto>>> GetLowStock(
        [FromQuery] int threshold = 10, CancellationToken ct = default)
        => Ok(await _products.GetLowStockAsync(threshold, ct));
}
