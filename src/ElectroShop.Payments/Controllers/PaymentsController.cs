using ElectroShop.ServiceDefaults.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ElectroShop.Payments.Controllers;

/// <summary>
/// Сервіс платежів — найчутливіший ресурс системи.
///
/// payments-api СВІДОМО не видає permissions ролям manager, user і guest:
/// до платежів має доступ ЛИШЕ admin. Це архітектурне рішення, а не недогляд.
/// </summary>
[ApiController]
[Route("api/payments")]
[Authorize]
[Produces("application/json")]
public class PaymentsController : ControllerBase
{
    private static readonly List<PaymentDto> Payments =
    [
        new(1, 1, 42999.00m, "Completed", DateTime.UtcNow.AddDays(-3)),
        new(2, 2, 18499.00m, "Pending", DateTime.UtcNow.AddHours(-2))
    ];

    private readonly ILogger<PaymentsController> _logger;

    public PaymentsController(ILogger<PaymentsController> logger) => _logger = logger;

    /// <summary>GET /api/payments — лише admin (payments:read).</summary>
    [HttpGet]
    [RequirePermission("payments:read")]
    [ProducesResponseType(typeof(IEnumerable<PaymentDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public IActionResult GetAll() => Ok(Payments);

    /// <summary>GET /api/payments/{id} — лише admin (payments:read).</summary>
    [HttpGet("{id:long}")]
    [RequirePermission("payments:read")]
    [ProducesResponseType(typeof(PaymentDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IActionResult GetById(long id)
    {
        var payment = Payments.FirstOrDefault(p => p.Id == id);
        return payment is null ? NotFound() : Ok(payment);
    }

    /// <summary>POST /api/payments — лише admin (payments:create).</summary>
    [HttpPost]
    [RequirePermission("payments:create")]
    [ProducesResponseType(typeof(PaymentDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public IActionResult Create([FromBody] CreatePaymentRequest request)
    {
        var payment = new PaymentDto(
            Payments.Count + 1, request.OrderId, request.Amount, "Pending", DateTime.UtcNow);

        Payments.Add(payment);

        _logger.LogInformation("Створено платіж {PaymentId} на суму {Amount}", payment.Id, payment.Amount);

        return CreatedAtAction(nameof(GetById), new { id = payment.Id }, payment);
    }
}

public record PaymentDto(long Id, long OrderId, decimal Amount, string Status, DateTime CreatedAt);

public record CreatePaymentRequest(long OrderId, decimal Amount);
