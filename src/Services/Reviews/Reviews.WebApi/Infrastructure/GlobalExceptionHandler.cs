using FluentValidation;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using MongoDB.Driver;
using Reviews.Domain.Exceptions;

namespace Reviews.WebApi.Infrastructure;

/// <summary>
/// Централізована обробка помилок, включно з MongoDB-специфічними:
///
///   NotFoundException                      → 404
///   ValidationException (FluentValidation) → 400 + помилки по полях
///   ConflictException / DomainException    → 409 (у т. ч. конфлікт версій)
///   MongoWriteException (DuplicateKey)     → 409, інші помилки запису → 400
///   MongoConnectionException               → 503
///   решта                                  → 500
///
/// Кожен виняток логується один раз; деталі — лише в Development.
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
        var (status, title) = Map(exception);

        if (status >= 500)
            _logger.LogError(exception, "Необроблена помилка {Method} {Path}",
                httpContext.Request.Method, httpContext.Request.Path);
        else
            _logger.LogWarning("Оброблена помилка {Status} ({ExceptionType}): {Message}",
                status, exception.GetType().Name, exception.Message);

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

        if (exception is ValidationException validation)
        {
            problemDetails.Extensions["errors"] = validation.Errors
                .GroupBy(e => e.PropertyName)
                .ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).ToArray());
        }

        if (exception is MongoWriteException mongoWrite)
            problemDetails.Extensions["mongoErrorCategory"] = mongoWrite.WriteError.Category.ToString();

        if (status >= 500 && _environment.IsDevelopment())
            problemDetails.Extensions["stackTrace"] = exception.StackTrace;

        return await _problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            Exception = exception,
            ProblemDetails = problemDetails
        });
    }

    private static (int Status, string Title) Map(Exception exception) => exception switch
    {
        NotFoundException => (StatusCodes.Status404NotFound, "Ресурс не знайдено"),
        ValidationException => (StatusCodes.Status400BadRequest, "Помилка валідації"),
        ConflictException => (StatusCodes.Status409Conflict, "Конфлікт стану ресурсу"),
        DomainException => (StatusCodes.Status409Conflict, "Порушення бізнес-правила"),

        // унікальний індекс (наприклад, повторний відгук того самого автора)
        MongoWriteException { WriteError.Category: ServerErrorCategory.DuplicateKey }
            => (StatusCodes.Status409Conflict, "Такий запис уже існує"),

        // інші помилки запису — це некоректні дані запиту
        MongoWriteException => (StatusCodes.Status400BadRequest, "Помилка запису в MongoDB"),

        MongoConnectionException or TimeoutException
            => (StatusCodes.Status503ServiceUnavailable, "База даних недоступна"),

        MongoException => (StatusCodes.Status500InternalServerError, "Помилка MongoDB"),

        _ => (StatusCodes.Status500InternalServerError, "Внутрішня помилка сервера")
    };
}
