namespace ElectroShop.Ordering.Domain.Models;

/// <summary>Таблиця ord.Customers (Лаб. 01). Власник даних покупця.</summary>
public class Customer
{
    public long Id { get; set; }
    public string Email { get; set; } = "";
    public string FullName { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public string CreatedBy { get; set; } = "";
    public DateTime? UpdatedAt { get; set; }
    public string? UpdatedBy { get; set; }
    public bool IsDeleted { get; set; }

    /// <summary>rowversion — оптимістична конкурентність.</summary>
    public byte[]? RowVer { get; set; }

    /// <summary>Зв'язок 1:1 — ord.CustomerProfiles.</summary>
    public CustomerProfile? Profile { get; set; }
}
