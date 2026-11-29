using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ElectroShop.Aggregator.Models;

namespace ElectroShop.Aggregator.Clients;

/// <summary>
/// Строго типізований клієнт сервісу Замовлень. Адреса — логічне ім'я
/// http+https://orders-api; реальну підставляє service discovery Aspire.
/// CorrelationId додається автоматично (CorrelationIdHandler зі ServiceDefaults).
/// </summary>
public sealed class OrdersClient
{
    private readonly HttpClient _http;
    private readonly ILogger<OrdersClient> _logger;

    public OrdersClient(HttpClient http, ILogger<OrdersClient> logger)
    {
        _http = http;
        _logger = logger;
    }

    /// <summary>Повертає замовлення або null, якщо його немає (404).</summary>
    public async Task<OrderSummaryDto?> GetOrderAsync(long orderId, CancellationToken ct)
    {
        _logger.LogInformation("Calling orders-api for order {OrderId}", orderId);

        var stopwatch = Stopwatch.StartNew();
        var response = await _http.GetAsync($"/api/orders/{orderId}", ct);
        stopwatch.Stop();

        _logger.LogInformation("orders-api responded {StatusCode} in {ElapsedMs} ms",
            (int)response.StatusCode, stopwatch.ElapsedMilliseconds);

        if (response.StatusCode == HttpStatusCode.NotFound)
            return null;

        response.EnsureSuccessStatusCode();

        return await response.Content.ReadFromJsonAsync<OrderSummaryDto>(JsonOptions.Default, ct);
    }
}

/// <summary>Типізований клієнт сервісу Каталогу.</summary>
public sealed class CatalogClient
{
    private readonly HttpClient _http;
    private readonly ILogger<CatalogClient> _logger;

    public CatalogClient(HttpClient http, ILogger<CatalogClient> logger)
    {
        _http = http;
        _logger = logger;
    }

    /// <summary>Актуальні дані товарів замовлення (кожен товар — окремий запит, усі паралельно).</summary>
    public async Task<List<OrderCardProductDto>> GetProductsAsync(IEnumerable<long> productIds, CancellationToken ct)
    {
        var ids = productIds.Distinct().ToArray();
        _logger.LogInformation("Calling catalog-api for products {ProductIds}", string.Join(",", ids));

        var stopwatch = Stopwatch.StartNew();

        var tasks = ids.Select(id => GetProductAsync(id, ct)).ToArray();
        var products = await Task.WhenAll(tasks);

        stopwatch.Stop();
        _logger.LogInformation("catalog-api responded for {Count} products in {ElapsedMs} ms",
            ids.Length, stopwatch.ElapsedMilliseconds);

        return products.Where(p => p is not null).Select(p => p!).ToList();
    }

    private async Task<OrderCardProductDto?> GetProductAsync(long id, CancellationToken ct)
    {
        var response = await _http.GetAsync($"/api/products/{id}", ct);

        if (!response.IsSuccessStatusCode)
        {
            _logger.LogWarning("catalog-api: товар {ProductId} повернув {StatusCode}", id, (int)response.StatusCode);
            return null;
        }

        var payload = await response.Content.ReadFromJsonAsync<CatalogProductResponse>(JsonOptions.Default, ct);

        return payload is null ? null : new OrderCardProductDto
        {
            Id = payload.Id,
            Name = payload.Name,
            CurrentPrice = payload.Price,
            StockQuantity = payload.StockQuantity,
            IsActive = payload.IsActive,
            AverageRating = payload.AverageRating
        };
    }

    private sealed record CatalogProductResponse(
        long Id, string Name, decimal Price, int StockQuantity, bool IsActive, decimal? AverageRating);
}

/// <summary>Типізований клієнт сервісу Відгуків.</summary>
public sealed class ReviewsClient
{
    private readonly HttpClient _http;
    private readonly ILogger<ReviewsClient> _logger;

    public ReviewsClient(HttpClient http, ILogger<ReviewsClient> logger)
    {
        _http = http;
        _logger = logger;
    }

    public async Task<List<OrderCardReviewDto>> GetReviewsAsync(IEnumerable<long> productIds, CancellationToken ct)
    {
        var ids = productIds.Distinct().ToArray();
        _logger.LogInformation("Calling reviews-api for products {ProductIds}", string.Join(",", ids));

        var stopwatch = Stopwatch.StartNew();

        var tasks = ids.Select(id => GetForProductAsync(id, ct)).ToArray();
        var batches = await Task.WhenAll(tasks);

        stopwatch.Stop();
        _logger.LogInformation("reviews-api responded for {Count} products in {ElapsedMs} ms",
            ids.Length, stopwatch.ElapsedMilliseconds);

        return batches.SelectMany(b => b).ToList();
    }

    private async Task<List<OrderCardReviewDto>> GetForProductAsync(long productId, CancellationToken ct)
    {
        var response = await _http.GetAsync(
            $"/api/reviews?productId={productId}&status=Published&pageSize=5", ct);

        if (!response.IsSuccessStatusCode)
        {
            _logger.LogWarning("reviews-api: товар {ProductId} повернув {StatusCode}",
                productId, (int)response.StatusCode);
            return new List<OrderCardReviewDto>();
        }

        var payload = await response.Content.ReadFromJsonAsync<ReviewsPage>(JsonOptions.Default, ct);

        return payload?.Items.Select(i => new OrderCardReviewDto
        {
            Id = i.Id,
            ProductId = i.ProductId,
            AuthorName = i.AuthorName,
            Rating = i.Rating,
            Text = i.Text,
            CreatedAt = i.CreatedAt
        }).ToList() ?? new List<OrderCardReviewDto>();
    }

    private sealed record ReviewsPage(List<ReviewItem> Items);

    private sealed record ReviewItem(
        string Id, long ProductId, string AuthorName, int Rating, string? Text, DateTime CreatedAt);
}

internal static class JsonOptions
{
    public static readonly JsonSerializerOptions Default = new(JsonSerializerDefaults.Web);
}
