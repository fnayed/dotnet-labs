namespace ElectroShop.Ordering.Domain.Models;

/// <summary>Таблиця ord.CustomerProfiles — зв'язок 1:1 (PK = FK).</summary>
public class CustomerProfile
{
    public long CustomerId { get; set; }
    public string? Phone { get; set; }
    public string ShippingAddress { get; set; } = "";
    public string City { get; set; } = "";
    public string? PostalCode { get; set; }
    public bool MarketingOptIn { get; set; }
}
