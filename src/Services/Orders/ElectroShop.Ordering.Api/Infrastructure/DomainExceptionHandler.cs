using ElectroShop.Ordering.Domain.Exceptions;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;

namespace ElectroShop.Ordering.Api.Infrastructure;

/// <summary>
/// ОДИН глобальний обробник замість try/catch у кожній дії.
/// Завершальна ланка ланцюжка «процедура → DAL → BLL → HTTP-статус»:
///   NotFoundException        → 404
///   BusinessConflictException→ 409
///   DomainValidationException→ 400
///   решта                    → 500
/// Відповідь — завжди ProblemDetails (RFC 9457).
/// </summary>
public sealed class DomainExceptionHandler : IExceptionHandler
{
    private readonly IProblemDetailsService _problemDetailsService;
    /// <summary>499 Client Closed Request — нестандартний код для скасованого клієнтом запиту.</summary>
    private const int ClientClosedRequest = 499;

    private readonly ILogger<DomainExceptionHandler> _logger;

    public DomainExceptionHandler(
        IProblemDetailsService problemDetailsService,
        ILogger<DomainExceptionHandler> logger)
    {
        _problemDetailsService = problemDetailsService;
        _logger = logger;
    }

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        var (status, title) = exception switch
        {
            NotFoundException => (StatusCodes.Status404NotFound, "Ресурс не знайдено"),
            BusinessConflictException => (StatusCodes.Status409Conflict, "Конфлікт бізнес-правила"),
            DomainValidationException => (StatusCodes.Status400BadRequest, "Помилка валідації"),
            OperationCanceledException => (ClientClosedRequest, "Запит скасовано клієнтом"),
            _ => (StatusCodes.Status500InternalServerError, "Внутрішня помилка сервера")
        };

        // Деталі внутрішніх помилок користувачеві не показуємо — лише в лог.
        if (status == StatusCodes.Status500InternalServerError)
            _logger.LogError(exception, "Необроблена помилка під час {Method} {Path}",
                httpContext.Request.Method, httpContext.Request.Path);
        else
            _logger.LogWarning("Доменна помилка {Status}: {Message}", status, exception.Message);

        httpContext.Response.StatusCode = status;

        var problemDetails = new ProblemDetails
        {
            Status = status,
            Title = title,
            Detail = status == StatusCodes.Status500InternalServerError
                ? "Спробуйте пізніше або зверніться до адміністратора."
                : exception.Message,
            Type = $"https://httpstatuses.io/{status}",
            Instance = $"{httpContext.Request.Method} {httpContext.Request.Path}"
        };

        problemDetails.Extensions["traceId"] = httpContext.TraceIdentifier;

        if (exception is DomainValidationException validation)
            problemDetails.Extensions["errors"] = validation.Errors;

        if (exception is BusinessConflictException { SqlErrorNumber: not null } conflict)
            problemDetails.Extensions["sqlErrorNumber"] = conflict.SqlErrorNumber;

        return await _problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            Exception = exception,
            ProblemDetails = problemDetails
        });
    }
}
