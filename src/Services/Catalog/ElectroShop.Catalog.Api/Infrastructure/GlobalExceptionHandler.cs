using ElectroShop.Catalog.Domain.Exceptions;
using FluentValidation;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;

namespace ElectroShop.Catalog.Api.Infrastructure;

/// <summary>
/// Централізована обробка помилок. Кожен виняток логується РІВНО ОДИН раз —
/// тут, в обробнику. Деталі показуємо лише в Development.
///
/// EntityNotFoundException → 404
/// ValidationException (FluentValidation) → 400 + перелік помилок по полях
/// ConflictException / DomainException → 409
/// решта → 500
/// </summary>
public sealed class GlobalExceptionHandler : IExceptionHandler
{
    private readonly IProblemDetailsService _problemDetailsService;
    private readonly IHostEnvironment _environment;
    private readonly ILogger<GlobalExceptionHandler> _logger;

    public GlobalExceptionHandler(
        IProblemDetailsService problemDetailsService,
        IHostEnvironment environment,
        ILogger<GlobalExceptionHandler> logger)
    {
        _problemDetailsService = problemDetailsService;
        _environment = environment;
        _logger = logger;
    }

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        var (status, title) = exception switch
        {
            EntityNotFoundException => (StatusCodes.Status404NotFound, "Ресурс не знайдено"),
            ValidationException => (StatusCodes.Status400BadRequest, "Помилка валідації"),
            ConflictException => (StatusCodes.Status409Conflict, "Конфлікт стану ресурсу"),
            DomainException => (StatusCodes.Status409Conflict, "Порушення бізнес-правила"),
            _ => (StatusCodes.Status500InternalServerError, "Внутрішня помилка сервера")
        };

        // Один лог на виняток: 5xx — Error, решта — Warning.
        if (status >= 500)
            _logger.LogError(exception, "Необроблена помилка {Method} {Path}",
                httpContext.Request.Method, httpContext.Request.Path);
        else
            _logger.LogWarning("Оброблена помилка {Status} під час {Method} {Path}: {Message}",
                status, httpContext.Request.Method, httpContext.Request.Path, exception.Message);

        httpContext.Response.StatusCode = status;

        var problemDetails = new ProblemDetails
        {
            Status = status,
            Title = title,
            Type = $"https://httpstatuses.io/{status}",
            Instance = $"{httpContext.Request.Method} {httpContext.Request.Path}",
            Detail = status >= 500 && !_environment.IsDevelopment()
                ? "Спробуйте пізніше або зверніться до адміністратора."
                : exception.Message
        };

        problemDetails.Extensions["traceId"] = httpContext.TraceIdentifier;

        // Деталі стеку — лише в Development.
        if (status >= 500 && _environment.IsDevelopment())
            problemDetails.Extensions["stackTrace"] = exception.StackTrace;

        if (exception is ValidationException validation)
        {
            problemDetails.Extensions["errors"] = validation.Errors
                .GroupBy(e => e.PropertyName)
                .ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).ToArray());
        }

        return await _problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            Exception = exception,
            ProblemDetails = problemDetails
        });
    }
}
