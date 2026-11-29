using Grpc.Net.Client.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Logging;
using Polly;

namespace ElectroShop.ServiceDefaults.Resilience;

/// <summary>
/// Політики resilience, підібрані за критичністю сервісу.
///
/// Standard Resilience Handler уже підключено в ServiceDefaults через
/// ConfigureHttpClientDefaults, тож ДРУГИЙ раз його додавати не можна —
/// обробники нашаровувалися б. Щоб змінити налаштування конкретного клієнта,
/// спершу прибираємо стандартний (RemoveAllResilienceHandlers), потім
/// додаємо власний.
/// </summary>
public static class ResilienceExtensions
{
    /// <summary>
    /// КРИТИЧНИЙ сервіс (Каталог): без товарів картку замовлення не зібрати.
    /// Більше повторів, чутливіший circuit breaker, довший загальний таймаут.
    /// </summary>
    public static IHttpClientBuilder AddCriticalResilience(this IHttpClientBuilder builder)
    {
        builder.RemoveAllResilienceHandlers();

        builder.AddStandardResilienceHandler(options =>
        {
            // Загальний таймаут ≥ таймаут спроби × спроби + затримки.
            options.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(30);
            options.AttemptTimeout.Timeout = TimeSpan.FromSeconds(5);

            options.Retry.MaxRetryAttempts = 4;
            options.Retry.Delay = TimeSpan.FromMilliseconds(300);
            options.Retry.BackoffType = DelayBackoffType.Exponential;
            options.Retry.UseJitter = true;            // проти thundering herd

            options.CircuitBreaker.FailureRatio = 0.3;         // чутливіший
            options.CircuitBreaker.MinimumThroughput = 10;     // навчальний стенд: мало запитів
            // SamplingDuration має бути ≥ 2 × AttemptTimeout, інакше валідація впаде.
            options.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(20);
            options.CircuitBreaker.BreakDuration = TimeSpan.FromSeconds(10);
        });

        return builder;
    }

    /// <summary>
    /// НЕКРИТИЧНИЙ сервіс (Відгуки): Aggregator і без них поверне часткову
    /// відповідь, тому швидко здаємося — менше повторів, коротші таймаути,
    /// вища толерантність до збоїв.
    /// </summary>
    public static IHttpClientBuilder AddNonCriticalResilience(this IHttpClientBuilder builder)
    {
        builder.RemoveAllResilienceHandlers();

        builder.AddStandardResilienceHandler(options =>
        {
            options.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(6);
            options.AttemptTimeout.Timeout = TimeSpan.FromSeconds(2);

            options.Retry.MaxRetryAttempts = 1;
            options.Retry.Delay = TimeSpan.FromMilliseconds(200);
            options.Retry.BackoffType = DelayBackoffType.Exponential;
            options.Retry.UseJitter = true;

            options.CircuitBreaker.FailureRatio = 0.7;         // менш чутливий
            options.CircuitBreaker.MinimumThroughput = 10;
            options.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(10);
            options.CircuitBreaker.BreakDuration = TimeSpan.FromSeconds(15);
        });

        return builder;
    }

    /// <summary>
    /// Повтори на рівні gRPC.
    ///
    /// HTTP-обробник resilience НЕ повторює gRPC-виклики зі статусом
    /// Unavailable: gRPC повертає помилку статусом у трейлерах відповіді з
    /// HTTP 200, тож для HTTP це «успіх». Тому повтори за gRPC-статусами
    /// задаються вбудованою retry-політикою gRPC-клієнта (ServiceConfig).
    /// </summary>
    public static MethodConfig CreateGrpcRetryPolicy(int maxAttempts = 3) => new()
    {
        Names = { MethodName.Default },
        RetryPolicy = new RetryPolicy
        {
            MaxAttempts = maxAttempts,
            InitialBackoff = TimeSpan.FromMilliseconds(200),
            MaxBackoff = TimeSpan.FromSeconds(3),
            BackoffMultiplier = 2,
            RetryableStatusCodes =
            {
                Grpc.Core.StatusCode.Unavailable,
                Grpc.Core.StatusCode.DeadlineExceeded,
                Grpc.Core.StatusCode.ResourceExhausted
            }
        }
    };

    /// <summary>Логування переходів circuit breaker — щоб їх було видно в Dashboard.</summary>
    public static void LogCircuitState(ILogger logger, string clientName, string state, Exception? error = null)
        => logger.LogWarning(error,
            "Circuit breaker клієнта {ClientName} перейшов у стан {CircuitState}", clientName, state);
}
