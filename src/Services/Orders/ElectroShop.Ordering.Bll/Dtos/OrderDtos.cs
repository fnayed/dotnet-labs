using System.ComponentModel.DataAnnotations;

namespace ElectroShop.Ordering.Bll.Dtos;

public class OrderDto
{
    public long Id { get; set; }
    public string OrderNumber { get; set; } = "";
    public long CustomerId { get; set; }
    public string Status { get; set; } = "";
    public DateTime OrderDate { get; set; }
    public DateTime? PaidAt { get; set; }
    public DateTime? ShippedAt { get; set; }
    public string ShippingAddress { get; set; } = "";
    public decimal TotalAmount { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal PayableAmount { get; set; }
    public List<OrderItemDto> Items { get; set; } = new();
}

public class OrderItemDto
{
    public long Id { get; set; }
    public long ProductId { get; set; }

    /// <summary>Знімок назви на момент замовлення (політика дублювання з Лаб. 01).</summary>
    public string ProductName { get; set; } = "";

    /// <summary>Знімок ціни на момент замовлення.</summary>
    public decimal UnitPrice { get; set; }

    public int Quantity { get; set; }
    public decimal LineTotal { get; set; }
}

public class CreateOrderDto
{
    [Required, Range(1, long.MaxValue, ErrorMessage = "CustomerId має бути додатним.")]
    public long CustomerId { get; set; }

    [Required, MinLength(1, ErrorMessage = "Замовлення має містити щонайменше одну позицію.")]
    public List<CreateOrderItemDto> Items { get; set; } = new();

    [StringLength(400)]
    public string? ShippingAddress { get; set; }

    [StringLength(32)]
    public string? PromotionCode { get; set; }
}

public class CreateOrderItemDto
{
    [Range(1, long.MaxValue)]
    public long ProductId { get; set; }

    [Range(1, 1000, ErrorMessage = "Кількість має бути від 1 до 1000.")]
    public int Quantity { get; set; }
}

public class ChangeOrderStatusDto
{
    [Required, StringLength(30)]
    public string Status { get; set; } = "";

    [StringLength(400)]
    public string? Reason { get; set; }
}

public class OrderStatusHistoryDto
{
    public string? FromStatus { get; set; }
    public string ToStatus { get; set; } = "";
    public DateTime ChangedAt { get; set; }
    public string ChangedBy { get; set; } = "";
    public string? Reason { get; set; }
}

public class CatalogProductDto
{
    public long Id { get; set; }
    public string Sku { get; set; } = "";
    public string Name { get; set; } = "";
    public string? BrandName { get; set; }
    public decimal Price { get; set; }
    public int StockQuantity { get; set; }
    public bool IsActive { get; set; }
}
