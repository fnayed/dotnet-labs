using ElectroShop.Ordering.Bll.Abstractions;
using ElectroShop.Ordering.Bll.Dtos;
using Microsoft.AspNetCore.Mvc;

namespace ElectroShop.Ordering.Api.Controllers;

/// <summary>Покупці. CRUD через сервіс BLL; доступ до БД — лише в DAL.</summary>
[ApiController]
[Route("api/customers")]
[Produces("application/json")]
public class CustomersController : ControllerBase
{
    private readonly ICustomerService _customers;

    public CustomersController(ICustomerService customers) => _customers = customers;

    /// <summary>Покупець разом із профілем доставки.</summary>
    [HttpGet("{id:long}", Name = nameof(GetCustomerById))]
    [ProducesResponseType(typeof(CustomerDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<CustomerDto>> GetCustomerById(long id, CancellationToken ct)
        => Ok(await _customers.GetByIdAsync(id, ct));

    /// <summary>Пошук покупців за початком імені (значення з апострофом безпечне — параметризація).</summary>
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<CustomerDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<CustomerDto>>> SearchCustomers(
        [FromQuery] string? name,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
        => Ok(await _customers.SearchAsync(name, page, pageSize, ct));

    /// <summary>Створює покупця разом із профілем.</summary>
    [HttpPost]
    [ProducesResponseType(typeof(CustomerDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<CustomerDto>> CreateCustomer([FromBody] CreateCustomerDto dto, CancellationToken ct)
    {
        var created = await _customers.CreateAsync(dto, ct);
        return CreatedAtAction(nameof(GetCustomerById), new { id = created.Id }, created);
    }

    /// <summary>Оновлює ім'я покупця.</summary>
    [HttpPut("{id:long}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateCustomer(long id, [FromBody] UpdateCustomerDto dto, CancellationToken ct)
    {
        await _customers.UpdateAsync(id, dto, ct);
        return NoContent();
    }

    /// <summary>М'яко видаляє покупця; 409, якщо в нього є незавершені замовлення.</summary>
    [HttpDelete("{id:long}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> DeleteCustomer(long id, CancellationToken ct)
    {
        await _customers.DeleteAsync(id, ct);
        return NoContent();
    }
}
