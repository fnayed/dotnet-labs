namespace ElectroShop.Catalog.Domain.Entities;

/// <summary>
/// ЯВНА проміжна сутність M:N із ВЛАСНИМИ полями (AddedAt, AddedBy, IsPrimary,
/// SortOrder). Автоматичний M:N в EF Core таких полів зберегти не дозволив би.
/// Ключ — складений: (ProductId, CategoryId).
/// </summary>
public class ProductCategory
{
    private ProductCategory() { }

    internal ProductCategory(int categoryId, bool isPrimary, string addedBy)
    {
        CategoryId = categoryId;
        IsPrimary = isPrimary;
        AddedBy = addedBy;
        AddedAt = DateTime.UtcNow;
    }

    public long ProductId { get; private set; }
    public int CategoryId { get; private set; }

    /// <summary>Власне поле проміжної сутності — коли товар додали в категорію.</summary>
    public DateTime AddedAt { get; private set; }
    public string AddedBy { get; private set; } = "system";
    public bool IsPrimary { get; private set; }
    public int SortOrder { get; private set; }

    public Product? Product { get; private set; }
    public Category? Category { get; private set; }

    internal void ResetPrimary() => IsPrimary = false;

    public void SetSortOrder(int sortOrder) => SortOrder = sortOrder;
}
