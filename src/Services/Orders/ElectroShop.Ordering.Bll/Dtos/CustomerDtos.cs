using System.ComponentModel.DataAnnotations;

namespace ElectroShop.Ordering.Bll.Dtos;

/// <summary>Вихідний контракт: покупець.</summary>
public class CustomerDto
{
    public long Id { get; set; }
    public string Email { get; set; } = "";
    public string FullName { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public CustomerProfileDto? Profile { get; set; }
}

public class CustomerProfileDto
{
    public string? Phone { get; set; }
    public string ShippingAddress { get; set; } = "";
    public string City { get; set; } = "";
    public string? PostalCode { get; set; }
    public bool MarketingOptIn { get; set; }
}

/// <summary>
/// Вхідний контракт створення покупця. Модельна валідація (рівень 1) —
/// атрибути DataAnnotations: некоректний запит відхиляється ще до виклику сервісу.
/// </summary>
public class CreateCustomerDto
{
    [Required, EmailAddress, StringLength(256)]
    public string Email { get; set; } = "";

    [Required, StringLength(200, MinimumLength = 2)]
    public string FullName { get; set; } = "";

    [Phone, StringLength(32, MinimumLength = 9)]
    public string? Phone { get; set; }

    [Required, StringLength(400, MinimumLength = 5)]
    public string ShippingAddress { get; set; } = "";

    [Required, StringLength(100)]
    public string City { get; set; } = "";

    [StringLength(16)]
    public string? PostalCode { get; set; }
}

public class UpdateCustomerDto
{
    [Required, StringLength(200, MinimumLength = 2)]
    public string FullName { get; set; } = "";
}
