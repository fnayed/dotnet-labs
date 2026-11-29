using ElectroShop.Catalog.Domain.Exceptions;

namespace ElectroShop.Catalog.Domain.Entities;

/// <summary>Характеристики товару — зв'язок 1:1 (PK залежної сутності є водночас FK).</summary>
public class ProductDetail
{
    private ProductDetail() { }

    public ProductDetail(string? description, int? weightGrams, byte warrantyMonths, string? specsJson = null)
    {
        if (weightGrams is <= 0)
            throw new DomainException("Вага має бути додатною.");

        Description = description;
        WeightGrams = weightGrams;
        WarrantyMonths = warrantyMonths;
        SpecsJson = specsJson;
    }

    public long ProductId { get; private set; }          // PK = FK → 1:1
    public string? Description { get; private set; }
    public int? WeightGrams { get; private set; }
    public byte WarrantyMonths { get; private set; }
    public string? SpecsJson { get; private set; }

    public Product? Product { get; private set; }

    public void Update(string? description, int? weightGrams, byte warrantyMonths, string? specsJson)
    {
        if (weightGrams is <= 0)
            throw new DomainException("Вага має бути додатною.");

        Description = description;
        WeightGrams = weightGrams;
        WarrantyMonths = warrantyMonths;
        SpecsJson = specsJson;
    }
}
