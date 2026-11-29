using ElectroShop.Catalog.Bll.Abstractions;
using ElectroShop.Catalog.Bll.Dtos;
using Microsoft.AspNetCore.Mvc;

namespace ElectroShop.Catalog.Api.Controllers;

/// <summary>Категорії: демонструють Explicit Loading і LINQ-запит M:N.</summary>
[ApiController]
[Route("api/categories")]
[Produces("application/json")]
public class CategoriesController : ControllerBase
{
    private readonly ICategoryService _categories;

    public CategoriesController(ICategoryService categories) => _categories = categories;

    /// <summary>Усі категорії (довідник із seed-даних міграції).</summary>
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<CategoryDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<CategoryDto>>> GetCategories(CancellationToken ct)
        => Ok(await _categories.GetAllAsync(ct));

    /// <summary>
    /// Товари категорії через EXPLICIT LOADING: у лозі SQL видно ДВА запити
    /// (сама категорія + окремий запит пов'язаних даних).
    /// loadProducts=false — другий запит не виконується взагалі.
    /// </summary>
    [HttpGet("{id:int}/products/explicit")]
    [ProducesResponseType(typeof(IReadOnlyList<ProductListItemDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<ProductListItemDto>>> GetProductsExplicit(
        int id, [FromQuery] bool loadProducts = true, CancellationToken ct = default)
        => Ok(await _categories.GetProductsExplicitAsync(id, loadProducts, ct));

    /// <summary>
    /// Товари категорії через LINQ-запит по проміжній сутності M:N,
    /// відсортовані за її власним полем AddedAt.
    /// </summary>
    [HttpGet("{id:int}/products")]
    [ProducesResponseType(typeof(IReadOnlyList<ProductListItemDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<ProductListItemDto>>> GetProductsViaLink(
        int id, [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default)
        => Ok(await _categories.GetProductsViaLinkAsync(id, page, pageSize, ct));

    /// <summary>Кількість товарів у кожній категорії (агрегація по проміжній таблиці).</summary>
    [HttpGet("stats")]
    [ProducesResponseType(typeof(IReadOnlyDictionary<string, int>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyDictionary<string, int>>> GetStats(CancellationToken ct)
        => Ok(await _categories.GetProductCountByCategoryAsync(ct));
}
