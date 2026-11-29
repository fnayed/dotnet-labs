using ElectroShop.Ordering.Domain.Enums;

namespace ElectroShop.Ordering.Domain.Models;

/// <summary>Корінь агрегату «Замовлення» — таблиця ord.Orders.</summary>
public class Order
{
    public long Id { get; set; }
    public string OrderNumber { get; set; } = "";
    public long CustomerId { get; set; }
    public OrderStatus StatusId { get; set; }
    public DateTime OrderDate { get; set; }
    public DateTime? PaidAt { get; set; }
    public DateTime? ShippedAt { get; set; }
    public string ShippingAddress { get; set; } = "";
    public decimal TotalAmount { get; set; }
    public decimal DiscountAmount { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public bool IsDeleted { get; set; }
    public byte[]? RowVer { get; set; }

    /// <summary>Позиції агрегату (ord.OrderItems) — завантажуються multi-mapping'ом.</summary>
    public List<OrderItem> Items { get; set; } = new();
}
