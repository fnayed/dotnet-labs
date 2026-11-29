using ElectroShop.ServiceDefaults.Authorization;
using Microsoft.AspNetCore.Authorization;
using ElectroShop.Ordering.Bll.Abstractions;
using ElectroShop.Ordering.Bll.Dtos;
using Microsoft.AspNetCore.Mvc;

namespace ElectroShop.Ordering.Api.Controllers;

/// <summary>
/// Замовлення. Контролер — тонкий адаптер: жодного SQL і жодного бізнес-правила,
/// лише виклик сервісу та перетворення результату на HTTP-відповідь.
/// Помилки на статуси перетворює глобальний обробник (ProblemDetails).
/// </summary>
[ApiController]
[Route("api/orders")]
[Authorize]   // Лаб. 09: анонімний доступ заборонено
[Produces("application/json")]
public class OrdersController : ControllerBase
{
    private readonly IOrderService _orders;

    public OrdersController(IOrderService orders) => _orders = orders;

    /// <summary>Повертає замовлення разом із позиціями.</summary>
    [HttpGet("{id:long}", Name = nameof(GetOrderById))]
    [RequirePermission("orders:read")]
    [ProducesResponseType(typeof(OrderDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<OrderDto>> GetOrderById(long id, CancellationToken ct)
        => Ok(await _orders.GetByIdAsync(id, ct));

    /// <summary>Замовлення покупця з фільтром за статусом і пагінацією.</summary>
    [HttpGet]
    [RequirePermission("orders:read")]
    [ProducesResponseType(typeof(IReadOnlyList<OrderDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<OrderDto>>> GetOrders(
        [FromQuery] long customerId,
        [FromQuery] string? status,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
        => Ok(await _orders.GetByCustomerAsync(customerId, status, page, pageSize, ct));

    /// <summary>Створює замовлення; ціна й назва товару фіксуються знімком.</summary>
    [HttpPost]
    [RequirePermission("orders:create")]
    [ProducesResponseType(typeof(OrderDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<OrderDto>> CreateOrder([FromBody] CreateOrderDto dto, CancellationToken ct)
    {
        var created = await _orders.CreateAsync(dto, ct);

        // 201 + заголовок Location
        return CreatedAtAction(nameof(GetOrderById), new { id = created.Id }, created);
    }

    /// <summary>
    /// Підтверджує замовлення: резервує залишки і переводить його в StockConfirmed.
    /// Обидві зміни — в одній транзакції; брак товару повертає 409 і відкочує все.
    /// </summary>
    [HttpPost("{id:long}/confirm")]
    [RequirePermission("orders:approve")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ConfirmOrder(long id, CancellationToken ct)
    {
        await _orders.ConfirmAsync(id, ct);
        return NoContent();
    }

    /// <summary>Змінює статус замовлення (перевірку переходу робить процедура з Лаб. 01).</summary>
    [HttpPut("{id:long}/status")]
    [RequirePermission("orders:update")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ChangeStatus(long id, [FromBody] ChangeOrderStatusDto dto, CancellationToken ct)
    {
        await _orders.ChangeStatusAsync(id, dto, ct);
        return NoContent();
    }

    /// <summary>Історія змін статусу замовлення.</summary>
    [HttpGet("{id:long}/history")]
    [RequirePermission("orders:read")]
    [ProducesResponseType(typeof(IReadOnlyList<OrderStatusHistoryDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<OrderStatusHistoryDto>>> GetHistory(long id, CancellationToken ct)
        => Ok(await _orders.GetHistoryAsync(id, ct));
}
