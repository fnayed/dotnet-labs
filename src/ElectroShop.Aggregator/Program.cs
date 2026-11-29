using System.Diagnostics;
using System.Text.Json.Serialization;
using ElectroShop.Aggregator.Clients;
using ElectroShop.Aggregator.Models;
using ElectroShop.ServiceDefaults;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

// camelCase і без null-значень у відповіді.
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
});

// --- Typed HttpClients: адреси — логічні імена сервісів ---------------------
// "http+https://" означає «HTTPS, якщо доступний, інакше HTTP».
// Resilience-handler і CorrelationIdHandler додаються у ServiceDefaults.
builder.Services.AddHttpClient<OrdersClient>(client =>
    client.BaseAddress = new Uri(builder.Configuration["Services:OrdersApi"] ?? "http+https://orders-api"));

builder.Services.AddHttpClient<CatalogClient>(client =>
    client.BaseAddress = new Uri(builder.Configuration["Services:CatalogApi"] ?? "http+https://catalog-api"));

builder.Services.AddHttpClient<ReviewsClient>(client =>
    client.BaseAddress = new Uri(builder.Configuration["Services:ReviewsApi"] ?? "http+https://reviews-api"));

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var app = builder.Build();

app.UseServiceDefaults();
app.MapDefaultEndpoints();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

// Власне джерело spans для бізнес-операції агрегації.
var activitySource = new ActivitySource("ElectroShop.Aggregator");

/// <summary>
/// Агрегувальний ендпоінт: повна картка замовлення з трьох сервісів.
/// Незалежні виклики виконуються ОДНОЧАСНО через Task.WhenAll;
/// недоступність одного сервісу не «валить» запит — відповідь містить
/// доступні дані й перелік попереджень.
/// </summary>
app.MapGet("/api/order-card/{orderId:long}", async (
    long orderId,
    OrdersClient orders,
    CatalogClient catalog,
    ReviewsClient reviews,
    ILogger<Program> logger,
    CancellationToken ct) =>
{
    using var activity = activitySource.StartActivity("AggregateOrderCard");
    activity?.SetTag("order.id", orderId);

    var total = Stopwatch.StartNew();
    var card = new OrderCardDto();
    var diagnostics = new AggregationDiagnostics();

    // 1) Без замовлення агрегувати нічого — цей виклик послідовний.
    var ordersWatch = Stopwatch.StartNew();
    OrderSummaryDto? order;
    try
    {
        order = await orders.GetOrderAsync(orderId, ct);
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "orders-api недоступний для замовлення {OrderId}", orderId);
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

    if (order is null)
        return Results.NotFound(new { message = $"Замовлення {orderId} не знайдено." });

    card.Order = order;
    var productIds = order.Items.Select(i => i.ProductId).Distinct().ToArray();
    activity?.SetTag("order.items", productIds.Length);

    if (productIds.Length == 0)
    {
        total.Stop();
        diagnostics.TotalMs = total.ElapsedMilliseconds;
        card.Diagnostics = diagnostics;
        return Results.Ok(card);
    }

    // 2) Каталог і Відгуки — ПАРАЛЕЛЬНО (не .Result і не Task.WaitAll).
    var catalogWatch = Stopwatch.StartNew();
    var reviewsWatch = Stopwatch.StartNew();

    var productsTask = catalog.GetProductsAsync(productIds, ct);
    var reviewsTask = reviews.GetReviewsAsync(productIds, ct);

    try
    {
        await Task.WhenAll(productsTask, reviewsTask);
    }
    catch
    {
        // Виняток одного завдання не має скасовувати друге — розбираємо нижче окремо.
    }

    catalogWatch.Stop();
    reviewsWatch.Stop();
    diagnostics.CatalogMs = catalogWatch.ElapsedMilliseconds;
    diagnostics.ReviewsMs = reviewsWatch.ElapsedMilliseconds;

    if (productsTask.IsCompletedSuccessfully)
    {
        card.Products = productsTask.Result;
    }
    else
    {
        logger.LogWarning(productsTask.Exception, "catalog-api недоступний — картка буде частковою");
        card.Warnings.Add("Дані каталогу тимчасово недоступні: показано знімок цін на момент замовлення.");
    }

    if (reviewsTask.IsCompletedSuccessfully)
    {
        card.Reviews = reviewsTask.Result;
    }
    else
    {
        logger.LogWarning(reviewsTask.Exception, "reviews-api недоступний — картка буде частковою");
        card.Warnings.Add("Сервіс відгуків тимчасово недоступний: відгуки не показано.");
    }

    // Узгодженість: у відповіді лишаються лише товари цього замовлення.
    card.Products = card.Products.Where(p => productIds.Contains(p.Id)).ToList();
    card.Reviews = card.Reviews.Where(r => productIds.Contains(r.ProductId)).ToList();

    total.Stop();
    diagnostics.TotalMs = total.ElapsedMilliseconds;
    card.Diagnostics = diagnostics;

    logger.LogInformation(
        "Картку замовлення {OrderId} зібрано за {TotalMs} мс (orders {OrdersMs}, catalog {CatalogMs}, reviews {ReviewsMs}); попереджень: {Warnings}",
        orderId, diagnostics.TotalMs, diagnostics.OrdersMs, diagnostics.CatalogMs, diagnostics.ReviewsMs,
        card.Warnings.Count);

    activity?.SetTag("aggregation.warnings", card.Warnings.Count);

    return Results.Ok(card);
})
.WithName("GetOrderCard")
.WithOpenApi();

app.MapGet("/", () => Results.Ok(new
{
    service = "ElectroShop Aggregator",
    endpoints = new[] { "/api/order-card/{orderId}" }
}));

app.Run();
