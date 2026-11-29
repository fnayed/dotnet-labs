using ElectroShop.Catalog.Domain.Exceptions;

namespace ElectroShop.Catalog.Domain.Entities;

/// <summary>Бренд — довідник. Зв'язок 1:N із товарами.</summary>
public class Brand
{
    private readonly List<Product> _products = new();

    private Brand() { }

    public Brand(string name, string? country = null)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new DomainException("Назва бренду не може бути порожньою.");

        Name = name.Trim();
        Country = country;
        CreatedAt = DateTime.UtcNow;
    }

    public int Id { get; private set; }
    public string Name { get; private set; } = "";
    public string? Country { get; private set; }
    public bool IsDeleted { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime? UpdatedAt { get; private set; }

    public IReadOnlyCollection<Product> Products => _products;

    public void Rename(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new DomainException("Назва бренду не може бути порожньою.");

        Name = name.Trim();
        UpdatedAt = DateTime.UtcNow;
    }

    public void MarkDeleted()
    {
        IsDeleted = true;
        UpdatedAt = DateTime.UtcNow;
    }
}
