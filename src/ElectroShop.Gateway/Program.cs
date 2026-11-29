using System.Diagnostics;
using ElectroShop.ServiceDefaults;
using Yarp.ReverseProxy.Model;

var builder = WebApplication.CreateBuilder(args);

// Спільні логування, трасування, health checks і service discovery.
builder.AddServiceDefaults();

// YARP + service discovery: у конфігурації вказані логічні імена сервісів
// (http://orders-api), реальні адреси підставляє Aspire.
builder.Services.AddReverseProxy()
       .LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"))
       .AddServiceDiscoveryDestinationResolver();

var app = builder.Build();

// CorrelationIdMiddleware реєструється ДО MapReverseProxy: ідентифікатор,
// записаний у Request.Headers, YARP автоматично копіює в проксований запит.
app.UseServiceDefaults();

// --- Логування рішень про маршрутизацію ------------------------------------
app.Use(async (context, next) =>
{
    var logger = context.RequestServices.GetRequiredService<ILogger<Program>>();
    var stopwatch = Stopwatch.StartNew();

    await next();

    stopwatch.Stop();

    var proxyFeature = context.Features.Get<IReverseProxyFeature>();
    var route = proxyFeature?.Route?.Config;
    var destination = proxyFeature?.ProxiedDestination?.Model?.Config?.Address;

    logger.LogInformation(
        "Gateway: {Method} {Path} → маршрут {RouteId} (кластер {ClusterId}, адреса {Destination}) " +
        "статус {StatusCode} за {ElapsedMs} мс, клієнт {ClientIp}",
        context.Request.Method,
        context.Request.Path,
        route?.RouteId ?? "(не знайдено)",
        route?.ClusterId ?? "(немає)",
        destination ?? "(немає)",
        context.Response.StatusCode,
        stopwatch.ElapsedMilliseconds,
        context.Connection.RemoteIpAddress?.ToString());

    if (context.Response.StatusCode >= 500)
        logger.LogWarning("Gateway: сервіс {ClusterId} повернув {StatusCode} — можлива недоступність",
            route?.ClusterId, context.Response.StatusCode);
});

app.MapDefaultEndpoints();
app.MapReverseProxy();

app.MapGet("/", () => Results.Ok(new
{
    service = "ElectroShop API Gateway",
    routes = new[]
    {
        "/api/orders/**", "/api/customers/**",
        "/api/products/**", "/api/categories/**",
        "/api/reviews/**",
        "/api/order-card/{orderId}  (Aggregator)"
    }
}));

app.Run();
