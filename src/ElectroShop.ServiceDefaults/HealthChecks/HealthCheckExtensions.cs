using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace ElectroShop.ServiceDefaults.HealthChecks;

/// <summary>
/// Розділення перевірок на liveness і readiness.
///
///   /health/live  — чи живий процес (теги "live"): БЕЗ перевірки зовнішніх
///                   залежностей, має відповідати за мілісекунди. Збій →
///                   оркестратор перезапускає контейнер.
///   /health/ready — чи готовий сервіс приймати трафік (теги "ready"):
///                   база, кеш, залежні сервіси. Збій → тимчасове виключення
///                   з балансування, без перезапуску.
///   /health       — повна картина з деталями кожної перевірки.
/// </summary>
public static class HealthCheckExtensions
{
    public const string ReadyTag = "ready";
    public const string LiveTag = "live";

    public static WebApplication MapHealthEndpoints(this WebApplication app)
    {
        // Liveness: лише перевірки з тегом "live" (у ServiceDefaults це "self").
        app.MapHealthChecks("/health/live", new HealthCheckOptions
        {
            Predicate = registration => registration.Tags.Contains(LiveTag),
            ResponseWriter = WriteJsonResponse
        });

        // Readiness: реальні залежності.
        app.MapHealthChecks("/health/ready", new HealthCheckOptions
        {
            Predicate = registration => registration.Tags.Contains(ReadyTag),
            ResponseWriter = WriteJsonResponse,
            ResultStatusCodes =
            {
                // Degraded (наприклад, недоступний Redis) ≠ непридатний сервіс:
                // трафік приймаємо далі, але стан видно в Dashboard.
                [HealthStatus.Healthy] = StatusCodes.Status200OK,
                [HealthStatus.Degraded] = StatusCodes.Status200OK,
                [HealthStatus.Unhealthy] = StatusCodes.Status503ServiceUnavailable
            }
        });

        // Повний звіт з деталями кожної перевірки.
        app.MapHealthChecks("/health", new HealthCheckOptions
        {
            ResponseWriter = WriteJsonResponse
        });

        return app;
    }

    /// <summary>Деталі кожної перевірки у JSON — зручно читати в Dashboard і curl'ом.</summary>
    private static Task WriteJsonResponse(HttpContext context, HealthReport report)
    {
        context.Response.ContentType = "application/json; charset=utf-8";

        var payload = new
        {
            status = report.Status.ToString(),
            totalDurationMs = report.TotalDuration.TotalMilliseconds,
            checks = report.Entries.Select(entry => new
            {
                name = entry.Key,
                status = entry.Value.Status.ToString(),
                durationMs = entry.Value.Duration.TotalMilliseconds,
                description = entry.Value.Description,
                error = entry.Value.Exception?.Message,
                tags = entry.Value.Tags
            })
        };

        return context.Response.WriteAsync(
            JsonSerializer.Serialize(payload, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
    }
}
