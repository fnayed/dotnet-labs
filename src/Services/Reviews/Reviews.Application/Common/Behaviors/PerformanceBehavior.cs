using System.Diagnostics;
using MediatR;
using Microsoft.Extensions.Logging;

namespace Reviews.Application.Common.Behaviors;

/// <summary>
/// Вимірює час виконання обробника (разом із запитами до MongoDB) і попереджає
/// в лог, якщо операція працює аномально довго.
/// </summary>
public sealed class PerformanceBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
{
    private const int SlowRequestThresholdMs = 500;

    private readonly ILogger<PerformanceBehavior<TRequest, TResponse>> _logger;

    public PerformanceBehavior(ILogger<PerformanceBehavior<TRequest, TResponse>> logger) => _logger = logger;

    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        var response = await next();
        stopwatch.Stop();

        var elapsed = stopwatch.ElapsedMilliseconds;
        var requestName = typeof(TRequest).Name;

        if (elapsed > SlowRequestThresholdMs)
            _logger.LogWarning("Повільний запит {RequestName}: {ElapsedMs} мс (поріг {Threshold} мс)",
                requestName, elapsed, SlowRequestThresholdMs);
        else
            _logger.LogDebug("{RequestName} виконано за {ElapsedMs} мс", requestName, elapsed);

        return response;
    }
}
