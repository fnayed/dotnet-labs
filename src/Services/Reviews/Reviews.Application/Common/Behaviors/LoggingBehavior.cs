using MediatR;
using Microsoft.Extensions.Logging;

namespace Reviews.Application.Common.Behaviors;

/// <summary>Структуроване логування кожного запиту й відповіді на рівні MediatR.</summary>
public sealed class LoggingBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
{
    private readonly ILogger<LoggingBehavior<TRequest, TResponse>> _logger;

    public LoggingBehavior(ILogger<LoggingBehavior<TRequest, TResponse>> logger) => _logger = logger;

    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken)
    {
        var requestName = typeof(TRequest).Name;

        _logger.LogInformation("MediatR: обробка {RequestName} розпочата", requestName);

        try
        {
            var response = await next();
            _logger.LogInformation("MediatR: {RequestName} оброблено успішно", requestName);
            return response;
        }
        catch (Exception ex)
        {
            // Централізоване логування винятків на рівні MediatR;
            // перетворення на HTTP-статуси — у WebApi.
            _logger.LogWarning(ex, "MediatR: {RequestName} завершився помилкою {ExceptionType}",
                requestName, ex.GetType().Name);
            throw;
        }
    }
}
