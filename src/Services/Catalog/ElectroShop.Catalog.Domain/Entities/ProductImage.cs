namespace ElectroShop.Catalog.Domain.Entities;

/// <summary>Зображення товару — зв'язок 1:N.</summary>
public class ProductImage
{
    private ProductImage() { }

    internal ProductImage(string url, string? alt, int sortOrder, bool isPrimary)
    {
        Url = url;
        Alt = alt;
        SortOrder = sortOrder;
        IsPrimary = isPrimary;
        CreatedAt = DateTime.UtcNow;
    }

    public long Id { get; private set; }
    public long ProductId { get; private set; }
    public string Url { get; private set; } = "";
    public string? Alt { get; private set; }
    public int SortOrder { get; private set; }
    public bool IsPrimary { get; private set; }
    public DateTime CreatedAt { get; private set; }

    public Product? Product { get; private set; }

    internal void ResetPrimary() => IsPrimary = false;
}
