using ElectroShop.Aggregator.HealthChecks;
using ElectroShop.ServiceDefaults.HealthChecks;
using ElectroShop.ServiceDefaults.Resilience;
using Grpc.Health.V1;
using Grpc.Net.Client.Configuration;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using ElectroShop.Aggregator.Models;
using ElectroShop.Catalog.Grpc;
using ElectroShop.Ordering.Grpc;
using ElectroShop.Reviews.Grpc;
using ElectroShop.ServiceDefaults;
using ElectroShop.ServiceDefaults.Caching;
using ElectroShop.ServiceDefaults.Resilience;
using ElectroShop.Aggregator.HealthChecks;
using ElectroShop.ServiceDefaults.HealthChecks;
using Grpc.Health.V1;
using Grpc.Net.Client.Configuration;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Grpc.Core;
using Microsoft.Extensions.Caching.Distributed;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

// Лаб. 06: кеш агрегованих відповідей у Redis (L2) + метрики.
builder.AddPlatformCaching();
builder.AddRedisDistributedCache("redis");

builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
});

// --- gRPC-клієнти замість HttpClient з Лаб. 05 -----------------------------
// Адреса — логічне ім'я сервісу; service discovery працює так само, як для
// HttpClient, бо gRPC-клієнти створюються через ту саму фабрику. Тому
// CorrelationIdHandler зі ServiceDefaults додає X-Correlation-Id і в метадані
// gRPC-викликів, а канал HTTP/2 перевикористовується між викликами.
// Лаб. 07: retry за gRPC-СТАТУСАМИ (HTTP-обробник їх не бачить — gRPC
// повертає помилку в трейлерах відповіді з HTTP 200).
var grpcServiceConfig = new ServiceConfig
{
    MethodConfigs = { ResilienceExtensions.CreateGrpcRetryPolicy(maxAttempts: 3) }
};

// Замовлення — критичний сервіс: без нього картки немає взагалі.
builder.Services.AddGrpcClient<OrdersService.OrdersServiceClient>(o =>
{
    o.Address = new Uri(builder.Configuration["Services:OrdersApi"] ?? "http://orders-api");
    o.ChannelOptionsActions.Add(channel => channel.ServiceConfig = grpcServiceConfig);
}).AddCriticalResilience();

// Каталог — критичний: без товарів картку замовлення не зібрати.
builder.Services.AddGrpcClient<CatalogService.CatalogServiceClient>(o =>
{
    o.Address = new Uri(builder.Configuration["Services:CatalogApi"] ?? "http://catalog-api");
    o.ChannelOptionsActions.Add(channel => channel.ServiceConfig = grpcServiceConfig);
}).AddCriticalResilience();

// Відгуки — некритичний: краще швидко здатися й повернути часткову відповідь.
builder.Services.AddGrpcClient<ReviewsService.ReviewsServiceClient>(o =>
{
    o.Address = new Uri(builder.Configuration["Services:ReviewsApi"] ?? "http://reviews-api");
    o.ChannelOptionsActions.Add(channel => channel.ServiceConfig =
        new ServiceConfig { MethodConfigs = { ResilienceExtensions.CreateGrpcRetryPolicy(maxAttempts: 2) } });
}).AddNonCriticalResilience();

// --- Лаб. 07: health checks залежних сервісів через gRPC Health Protocol ---
builder.Services.AddGrpcClient<Health.HealthClient>("orders-health", o =>
    o.Address = new Uri(builder.Configuration["Services:OrdersApi"] ?? "http://orders-api"));
builder.Services.AddGrpcClient<Health.HealthClient>("catalog-health", o =>
    o.Address = new Uri(builder.Configuration["Services:CatalogApi"] ?? "http://catalog-api"));
builder.Services.AddGrpcClient<Health.HealthClient>("reviews-health", o =>
    o.Address = new Uri(builder.Configuration["Services:ReviewsApi"] ?? "http://reviews-api"));

builder.Services.AddSingleton<AggregatorDependenciesHealthCheck>();
builder.Services.AddHealthChecks()
    .AddCheck<AggregatorDependenciesHealthCheck>(
        "aggregator-dependencies",
        failureStatus: HealthStatus.Degraded,     // часткова відмова ≠ сервіс непридатний
        tags: ["grpc", "ready"])
    .AddRedis(
        redisConnectionString: builder.Configuration.GetConnectionString("redis") ?? "localhost:6379",
        name: "aggregator-cache",
        failureStatus: HealthStatus.Degraded,
        tags: ["cache", "ready"],
        timeout: TimeSpan.FromSeconds(3));
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var app = builder.Build();

app.UseServiceDefaults();
app.MapDefaultEndpoints();
app.MapHealthEndpoints();   // Лаб. 07: /health/live і /health/ready

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

var activitySource = new ActivitySource("ElectroShop.Aggregator");
var jsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web);

/// <summary>
/// Картка замовлення: Orders (gRPC) → паралельно Catalog і Reviews (gRPC).
/// Повна відповідь кешується в Redis на 30 с; часткові відповіді (з
/// попередженнями) НЕ кешуються, щоб тимчасова відмова не «застигла» в кеші.
/// </summary>
app.MapGet("/api/order-card/{orderId:long}", async (
    long orderId,
    OrdersService.OrdersServiceClient ordersClient,
    CatalogService.CatalogServiceClient catalogClient,
    ReviewsService.ReviewsServiceClient reviewsClient,
    IDistributedCache cache,
    CacheMetrics metrics,
    ILogger<Program> logger,
    CancellationToken ct) =>
{
    using var activity = activitySource.StartActivity("AggregateOrderCard");
    activity?.SetTag("order.id", orderId);

    var cacheKey = $"aggregator:order:{orderId}:full";

    // Кеш перевіряється ДО паралельних gRPC-викликів.
    try
    {
        var cached = await cache.GetStringAsync(cacheKey, ct);
        if (cached is not null)
        {
            metrics.RecordHit("L2", "aggregator");
            logger.LogInformation("Агреговану картку {OrderId} віддано з Redis", orderId);
            return Results.Content(cached, "application/json");
        }
    }
    catch (Exception ex)
    {
        logger.LogWarning(ex, "Redis недоступний — агрегуємо без кешу");
    }

    metrics.RecordMiss("aggregator");

    var total = Stopwatch.StartNew();
    var card = new OrderCardDto();
    var diagnostics = new AggregationDiagnostics();

    // 1) Без замовлення агрегувати нічого.
    var ordersWatch = Stopwatch.StartNew();
    OrderReply order;
    try
    {
        order = await ordersClient.GetOrderAsync(
            new GetOrderRequest { Id = orderId }, cancellationToken: ct);
    }
    catch (RpcException ex) when (ex.StatusCode == StatusCode.NotFound)
    {
        return Results.NotFound(new { message = $"Замовлення {orderId} не знайдено." });
    }
    catch (RpcException ex)
    {
        logger.LogError(ex, "orders-api недоступний (gRPC {StatusCode})", ex.StatusCode);
        return Results.Problem(
            title: "Сервіс замовлень недоступний",
            detail: "Без даних замовлення сформувати картку неможливо.",
            statusCode: StatusCodes.Status503ServiceUnavailable);
    }
    finally
    {
        ordersWatch.Stop();
        diagnostics.OrdersMs = ordersWatch.ElapsedMilliseconds;
    }

    card.Order = new OrderSummaryDto
    {
        Id = order.Id,
        OrderNumber = order.OrderNumber,
        CustomerId = order.CustomerId,
        Status = order.Status,
        OrderDate = DateTime.TryParse(order.OrderDate, out var date) ? date : default,
        TotalAmount = (decimal)order.TotalAmount,
        PayableAmount = (decimal)order.PayableAmount,
        Items = order.Items.Select(i => new OrderItemSummaryDto
        {
            ProductId = i.ProductId,
            ProductName = i.ProductName,
            UnitPrice = (decimal)i.UnitPrice,
            Quantity = i.Quantity
        }).ToList()
    };

    var productIds = card.Order.Items.Select(i => i.ProductId).Distinct().ToArray();
    activity?.SetTag("order.items", productIds.Length);

    if (productIds.Length == 0)
    {
        total.Stop();
        diagnostics.TotalMs = total.ElapsedMilliseconds;
        card.Diagnostics = diagnostics;
        return Results.Ok(card);
    }

    // 2) Каталог і Відгуки — ПАРАЛЕЛЬНО, обидва по gRPC.
    var catalogWatch = Stopwatch.StartNew();
    var reviewsWatch = Stopwatch.StartNew();

    var productsRequest = new GetProductsRequest();
    productsRequest.Ids.AddRange(productIds);

    var productsTask = SafeAsync(
        () => catalogClient.GetProductsAsync(productsRequest, cancellationToken: ct).ResponseAsync,
        "catalog-api", logger);

    var reviewsTask = Task.WhenAll(productIds.Select(id => SafeAsync(
        () => reviewsClient.GetProductReviewsAsync(
            new GetProductReviewsRequest { ProductId = id, PageSize = 5, Status = "Published" },
            cancellationToken: ct).ResponseAsync,
        "reviews-api", logger)));

    await Task.WhenAll(productsTask, reviewsTask);

    catalogWatch.Stop();
    reviewsWatch.Stop();
    diagnostics.CatalogMs = catalogWatch.ElapsedMilliseconds;
    diagnostics.ReviewsMs = reviewsWatch.ElapsedMilliseconds;

    var products = productsTask.Result;
    if (products is not null)
    {
        card.Products = products.Products.Select(p => new OrderCardProductDto
        {
            Id = p.Id,
            Name = p.Name,
            CurrentPrice = (decimal)p.Price,
            StockQuantity = p.StockQuantity,
            IsActive = p.IsActive,
            AverageRating = p.AverageRating > 0 ? (decimal)p.AverageRating : null
        }).ToList();
    }
    else
    {
        card.Warnings.Add("Дані каталогу тимчасово недоступні: показано знімок цін на момент замовлення.");
    }

    var reviewBatches = reviewsTask.Result;
    if (reviewBatches.Any(b => b is null))
        card.Warnings.Add("Сервіс відгуків тимчасово недоступний: відгуки показано частково або не показано.");

    card.Reviews = reviewBatches
        .Where(b => b is not null)
        .SelectMany(b => b!.Reviews)
        .Select(r => new OrderCardReviewDto
        {
            Id = r.Id,
            ProductId = r.ProductId,
            AuthorName = r.AuthorName,
            Rating = r.Rating,
            Text = string.IsNullOrEmpty(r.Text) ? null : r.Text,
            CreatedAt = DateTime.TryParse(r.CreatedAt, out var created) ? created : default
        })
        .Where(r => productIds.Contains(r.ProductId))
        .ToList();

    total.Stop();
    diagnostics.TotalMs = total.ElapsedMilliseconds;
    card.Diagnostics = diagnostics;

    logger.LogInformation(
        "Картку {OrderId} зібрано по gRPC за {TotalMs} мс (orders {OrdersMs}, catalog {CatalogMs}, reviews {ReviewsMs}); попереджень: {Warnings}",
        orderId, diagnostics.TotalMs, diagnostics.OrdersMs, diagnostics.CatalogMs, diagnostics.ReviewsMs,
        card.Warnings.Count);

    // Часткові відповіді не кешуємо.
    if (card.Warnings.Count == 0)
    {
        try
        {
            await cache.SetStringAsync(
                cacheKey,
                JsonSerializer.Serialize(card, jsonOptions),
                new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(30) },
                ct);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Не вдалося записати агреговану картку в Redis");
        }
    }

    return Results.Ok(card);
})
.WithName("GetOrderCard")
.WithOpenApi();

app.MapGet("/", () => Results.Ok(new
{
    service = "ElectroShop Aggregator (gRPC)",
    endpoints = new[] { "/api/order-card/{orderId}" }
}));

app.Run();

/// <summary>
/// Обгортка для часткових відмов: RpcException (Unavailable, DeadlineExceeded
/// тощо) не «валить» весь запит — повертається null, а викликач додає
/// попередження у відповідь.
/// </summary>
static async Task<T?> SafeAsync<T>(Func<Task<T>> call, string serviceName, ILogger logger) where T : class
{
    try
    {
        return await call();
    }
    catch (RpcException ex)
    {
        logger.LogWarning(ex, "{Service} недоступний (gRPC {StatusCode}) — відповідь буде частковою",
            serviceName, ex.StatusCode);
        return null;
    }
}
