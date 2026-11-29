using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;
using Serilog;
using Serilog.Events;
using Serilog.Formatting.Compact;

namespace ElectroShop.ServiceDefaults;

/// <summary>
/// Спільні налаштування всіх сервісів платформи: структуроване логування
/// (Serilog), розподілене трасування (OpenTelemetry), health checks,
/// service discovery і стійкі HttpClient'и.
///
/// Єдина обов'язкова зміна в сервісах з Лаб. 02–04:
///   builder.AddServiceDefaults();   // на початку конфігурації
///   app.MapDefaultEndpoints();      // після побудови застосунку
/// </summary>
public static class Extensions
{
    public static TBuilder AddServiceDefaults<TBuilder>(this TBuilder builder)
        where TBuilder : IHostApplicationBuilder
    {
        builder.ConfigureSerilog();
        builder.ConfigureOpenTelemetry();
        builder.AddDefaultHealthChecks();

        builder.Services.AddSingleton<Metrics.BusinessMetrics>();
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddTransient<CorrelationIdHandler>();

        builder.Services.AddServiceDiscovery();

        builder.Services.ConfigureHttpClientDefaults(http =>
        {
            http.AddStandardResilienceHandler();               // retry / circuit breaker / timeout
            http.AddServiceDiscovery();                        // http://orders-api → реальна адреса
            http.AddHttpMessageHandler<CorrelationIdHandler>();// наскрізний CorrelationId
        });

        return builder;
    }

    /// <summary>
    /// Serilog як основний провайдер логування. writeToProviders: true —
    /// записи передаються й стандартним провайдерам, серед яких провайдер
    /// OpenTelemetry; інакше вкладка Structured logs у Aspire Dashboard
    /// лишилася б порожньою (вона отримує логи по OTLP, а не з консолі).
    /// </summary>
    public static TBuilder ConfigureSerilog<TBuilder>(this TBuilder builder)
        where TBuilder : IHostApplicationBuilder
    {
        var isDevelopment = builder.Environment.IsDevelopment();

        var logger = new LoggerConfiguration()
            .ReadFrom.Configuration(builder.Configuration)
            .MinimumLevel.Is(isDevelopment ? LogEventLevel.Debug : LogEventLevel.Information)
            // фільтрація шумних логів інфраструктури
            .MinimumLevel.Override("Microsoft.AspNetCore", LogEventLevel.Warning)
            .MinimumLevel.Override("Microsoft.EntityFrameworkCore.Infrastructure", LogEventLevel.Warning)
            .MinimumLevel.Override("System.Net.Http.HttpClient", LogEventLevel.Warning)
            .Enrich.FromLogContext()                           // звідси береться CorrelationId
            .Enrich.WithMachineName()
            .Enrich.WithThreadId()
            .Enrich.WithProperty("ServiceName", builder.Environment.ApplicationName)
            .Enrich.WithProperty("Environment", builder.Environment.EnvironmentName)
            .WriteTo.Console(new CompactJsonFormatter())       // JSON у вкладці Console logs
            .CreateLogger();

        builder.Services.AddSerilog(logger, dispose: true);
        builder.Logging.ClearProviders();
        builder.Logging.AddSerilog(logger, dispose: false);

        return builder;
    }

    public static TBuilder ConfigureOpenTelemetry<TBuilder>(this TBuilder builder)
        where TBuilder : IHostApplicationBuilder
    {
        builder.Logging.AddOpenTelemetry(logging =>
        {
            logging.IncludeFormattedMessage = true;
            logging.IncludeScopes = true;
        });

        builder.Services.AddOpenTelemetry()
            .WithMetrics(metrics => metrics
                .AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation()
                .AddRuntimeInstrumentation()
                .AddMeter(Caching.CacheMetrics.MeterName)    // cache.hits / cache.misses
                .AddMeter(Metrics.BusinessMetrics.MeterName))  // Лаб. 07: бізнес-метрики
            .WithTracing(tracing => tracing
                .AddSource(builder.Environment.ApplicationName)    // власні spans (ActivitySource)
                .AddSource("ElectroShop.*")
                .AddSource("MongoDB.Driver.Core.Extensions.DiagnosticSources")  // spans MongoDB
                .AddSource("Platform.Messaging")   // Лаб. 08: publish/consume spans
                .AddAspNetCoreInstrumentation(options =>
                    // health-перевірки не засмічують трасування
                    options.Filter = context => !context.Request.Path.StartsWithSegments("/health")
                                                && !context.Request.Path.StartsWithSegments("/alive"))
                .AddHttpClientInstrumentation()
                .AddSqlClientInstrumentation(options =>
                {
                    options.SetDbStatementForText = builder.Environment.IsDevelopment();
                    options.RecordException = true;
                }));                                               // покриває і Dapper, і EF Core

        // Адресу OTLP-колектора підставляє Aspire (OTEL_EXPORTER_OTLP_ENDPOINT).
        builder.Services.AddOpenTelemetry().UseOtlpExporter();

        return builder;
    }

    public static TBuilder AddDefaultHealthChecks<TBuilder>(this TBuilder builder)
        where TBuilder : IHostApplicationBuilder
    {
        builder.Services.AddHealthChecks()
            .AddCheck("self", () => HealthCheckResult.Healthy(), ["live"]);

        return builder;
    }

    /// <summary>Спільний конвеєр: CorrelationId + структурований лог запитів.</summary>
    public static WebApplication UseServiceDefaults(this WebApplication app)
    {
        app.UseMiddleware<CorrelationIdMiddleware>();

        app.UseSerilogRequestLogging(options =>
        {
            options.EnrichDiagnosticContext = (diagnosticContext, httpContext) =>
            {
                diagnosticContext.Set("RequestPath", httpContext.Request.Path);
                diagnosticContext.Set("ClientIp", httpContext.Connection.RemoteIpAddress?.ToString());
                if (httpContext.Items.TryGetValue(CorrelationIdMiddleware.HeaderName, out var id))
                    diagnosticContext.Set("CorrelationId", id);
            };
        });

        return app;
    }

    /// <summary>/health — повна перевірка, /alive — лише живість процесу.</summary>
    public static WebApplication MapDefaultEndpoints(this WebApplication app)
    {
        app.MapHealthChecks("/health");

        app.MapHealthChecks("/alive", new HealthCheckOptions
        {
            Predicate = registration => registration.Tags.Contains("live")
        });

        return app;
    }
}
