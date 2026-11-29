using ElectroShop.Catalog.Domain.Exceptions;

namespace ElectroShop.Catalog.Domain.Entities;

/// <summary>Категорія. Ієрархія — зв'язок 1:N сама на себе; з товарами — M:N.</summary>
public class Category
{
    private readonly List<Category> _children = new();
    private readonly List<ProductCategory> _productCategories = new();

    private Category() { }

    public Category(string name, string slug, int? parentCategoryId = null)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new DomainException("Назва категорії не може бути порожньою.");
        if (string.IsNullOrWhiteSpace(slug))
            throw new DomainException("Slug категорії не може бути порожнім.");

        Name = name.Trim();
        Slug = slug.Trim().ToLowerInvariant();
        ParentCategoryId = parentCategoryId;
        CreatedAt = DateTime.UtcNow;
    }

    public int Id { get; private set; }
    public string Name { get; private set; } = "";
    public string Slug { get; private set; } = "";
    public int? ParentCategoryId { get; private set; }
    public bool IsDeleted { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime? UpdatedAt { get; private set; }

    public Category? Parent { get; private set; }
    public IReadOnlyCollection<Category> Children => _children;
    public IReadOnlyCollection<ProductCategory> ProductCategories => _productCategories;

    public void MoveTo(int? parentCategoryId)
    {
        if (parentCategoryId == Id)
            throw new DomainException("Категорія не може бути власним батьком.");

        ParentCategoryId = parentCategoryId;
        UpdatedAt = DateTime.UtcNow;
    }

    public void MarkDeleted()
    {
        IsDeleted = true;
        UpdatedAt = DateTime.UtcNow;
    }
}
