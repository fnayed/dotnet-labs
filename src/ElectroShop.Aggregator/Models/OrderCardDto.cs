using System.Text.Json.Serialization;

namespace ElectroShop.Aggregator.Models;

/// <summary>
/// Композитний DTO під бізнес-сценарій «картка замовлення»: дані трьох сервісів
/// в одній відповіді. Структура відображає сценарій, а не копіює моделі сервісів.
/// Null-значення не серіалізуються (налаштовано в Program.cs).
/// </summary>
public class OrderCardDto
{
    public OrderSummaryDto Order { get; set; } = new();

    public List<OrderCardProductDto> Products { get; set; } = new();

    public List<OrderCardReviewDto> Reviews { get; set; } = new();

    /// <summary>Перелік попереджень про часткові відмови сервісів.</summary>
    public List<string> Warnings { get; set; } = new();

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public AggregationDiagnostics? Diagnostics { get; set; }
}

public class OrderSummaryDto
{
    public long Id { get; set; }
    public string OrderNumber { get; set; } = "";
    public long CustomerId { get; set; }
    public string Status { get; set; } = "";
    public DateTime OrderDate { get; set; }
    public decimal TotalAmount { get; set; }
    public decimal PayableAmount { get; set; }
    public List<OrderItemSummaryDto> Items { get; set; } = new();
}

public class OrderItemSummaryDto
{
    public long ProductId { get; set; }

    /// <summary>Знімок назви на момент замовлення (політика дублювання з Лаб. 01).</summary>
    public string ProductName { get; set; } = "";

    public decimal UnitPrice { get; set; }
    public int Quantity { get; set; }
}

/// <summary>Актуальні дані товару з catalog-api (на відміну від знімка в замовленні).</summary>
public class OrderCardProductDto
{
    public long Id { get; set; }
    public string Name { get; set; } = "";
    public decimal CurrentPrice { get; set; }
    public int StockQuantity { get; set; }
    public bool IsActive { get; set; }
    public decimal? AverageRating { get; set; }
}

public class OrderCardReviewDto
{
    public string Id { get; set; } = "";
    public long ProductId { get; set; }
    public string AuthorName { get; set; } = "";
    public int Rating { get; set; }
    public string? Text { get; set; }
    public DateTime CreatedAt { get; set; }
}

/// <summary>Тривалість викликів кожного сервісу — видно, що вони паралельні.</summary>
public class AggregationDiagnostics
{
    public long OrdersMs { get; set; }
    public long CatalogMs { get; set; }
    public long ReviewsMs { get; set; }
    public long TotalMs { get; set; }
}
