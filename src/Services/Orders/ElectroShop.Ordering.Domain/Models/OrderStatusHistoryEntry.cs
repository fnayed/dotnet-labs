namespace ElectroShop.Ordering.Domain.Models;

/// <summary>Запис журналу ord.OrderStatusHistory.</summary>
public class OrderStatusHistoryEntry
{
    public long Id { get; set; }
    public long OrderId { get; set; }
    public string? FromStatus { get; set; }
    public string ToStatus { get; set; } = "";
    public DateTime ChangedAt { get; set; }
    public string ChangedBy { get; set; } = "";
    public string? Reason { get; set; }
}
