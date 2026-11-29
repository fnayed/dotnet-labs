namespace ElectroShop.Ordering.Domain.Models;

/// <summary>Акція — таблиця ord.Promotions (зв'язок M:N із замовленнями).</summary>
public class Promotion
{
    public int Id { get; set; }
    public string Code { get; set; } = "";
    public string? Description { get; set; }
    public decimal DiscountPct { get; set; }
    public DateTime ValidFrom { get; set; }
    public DateTime ValidTo { get; set; }
    public bool IsDeleted { get; set; }
}
