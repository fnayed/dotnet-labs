using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Serilog.Context;

namespace ElectroShop.ServiceDefaults;

/// <summary>
/// Наскрізний ідентифікатор звернення. Створюється ОДИН раз на вході в систему
/// (зазвичай у Gateway) і передається далі заголовком X-Correlation-Id.
///
/// Відрізняється від TraceId: CorrelationId створює й передає сам застосунок
/// (бізнес-ідентифікатор звернення), а TraceId генерує OpenTelemetry для
/// технічного трасування.
/// </summary>
public sealed class CorrelationIdMiddleware
{
    public const string HeaderName = "X-Correlation-Id";

    private readonly RequestDelegate _next;
    private readonly ILogger<CorrelationIdMiddleware> _logger;

    public CorrelationIdMiddleware(RequestDelegate next, ILogger<CorrelationIdMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var generated = false;

        if (!context.Request.Headers.TryGetValue(HeaderName, out var values)
            || string.IsNullOrWhiteSpace(values.FirstOrDefault()))
        {
            values = Guid.NewGuid().ToString("N");
            context.Request.Headers[HeaderName] = values;   // далі його побачать YARP і сервіси
            generated = true;
        }

        var correlationId = values.First()!;
        context.Items[HeaderName] = correlationId;

        // Повертаємо клієнту — його можна вказати у зверненні до підтримки.
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[HeaderName] = correlationId;
            return Task.CompletedTask;
        });

        // Потрапляє в УСІ логи цього запиту.
        using (LogContext.PushProperty("CorrelationId", correlationId))
        {
            if (generated)
                _logger.LogDebug("Згенеровано новий CorrelationId {CorrelationId}", correlationId);

            // Межа запиту (boundary logging).
            _logger.LogInformation("→ {Method} {Path} розпочато", context.Request.Method, context.Request.Path);

            await _next(context);

            _logger.LogInformation("← {Method} {Path} завершено зі статусом {StatusCode}",
                context.Request.Method, context.Request.Path, context.Response.StatusCode);
        }
    }
}
