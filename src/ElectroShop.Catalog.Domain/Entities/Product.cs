using ElectroShop.Catalog.Domain.Exceptions;

namespace ElectroShop.Catalog.Domain.Entities;

/// <summary>
/// Корінь агрегату «Товар» (аналог CatalogItem з eShop).
/// Бізнес-правила живуть у самій сутності: setter-и закриті, ціна перевіряється
/// в конструкторі, залишок змінюється лише методами RemoveStock / AddStock.
/// </summary>
public class Product
{
    private readonly List<ProductImage> _images = new();
    private readonly List<ProductCategory> _productCategories = new();

    // Конструктор для EF Core (матеріалізація з БД).
    private Product() { }

    public Product(string sku, string name, decimal price, int brandId, int stockQuantity = 0)
    {
        if (string.IsNullOrWhiteSpace(sku))
            throw new DomainException("SKU товару не може бути порожнім.");
        if (string.IsNullOrWhiteSpace(name))
            throw new DomainException("Назва товару не може бути порожньою.");
        if (price <= 0)
            throw new DomainException("Ціна товару має бути більшою за нуль.");
        if (stockQuantity < 0)
            throw new DomainException("Залишок не може бути від'ємним.");
        if (brandId <= 0)
            throw new DomainException("Товар має належати бренду.");

        Sku = sku.Trim();
        Name = name.Trim();
        Price = price;
        BrandId = brandId;
        StockQuantity = stockQuantity;
        IsActive = true;
        CreatedAt = DateTime.UtcNow;
    }

    public long Id { get; private set; }
    public string Sku { get; private set; } = "";
    public string Name { get; private set; } = "";
    public decimal Price { get; private set; }
    public int StockQuantity { get; private set; }
    public int BrandId { get; private set; }
    public bool IsActive { get; private set; }

    /// <summary>Копія для читання з сервісу Відгуків (політика дублювання з Лаб. 01).</summary>
    public decimal? AverageRating { get; private set; }
    public int ReviewsCount { get; private set; }

    public bool IsDeleted { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime? UpdatedAt { get; private set; }

    /// <summary>Оптимістична конкурентність (rowversion з Лаб. 01).</summary>
    public byte[]? RowVer { get; private set; }

    // --- навігаційні властивості ---
    public Brand? Brand { get; private set; }
    public ProductDetail? Detail { get; private set; }                       // 1:1
    public IReadOnlyCollection<ProductImage> Images => _images;              // 1:N
    public IReadOnlyCollection<ProductCategory> ProductCategories => _productCategories;  // M:N

    // --- бізнес-правила ---

    /// <summary>Списує залишок. Нестача товару — доменна помилка, а не мовчазний мінус.</summary>
    public void RemoveStock(int quantity)
    {
        if (quantity <= 0)
            throw new DomainException("Кількість для списання має бути додатною.");
        if (quantity > StockQuantity)
            throw new DomainException($"Недостатньо товару '{Name}': на складі {StockQuantity}, потрібно {quantity}.");

        StockQuantity -= quantity;
        Touch();
    }

    public void AddStock(int quantity)
    {
        if (quantity <= 0)
            throw new DomainException("Кількість для поповнення має бути додатною.");

        StockQuantity += quantity;
        Touch();
    }

    public void ChangePrice(decimal newPrice)
    {
        if (newPrice <= 0)
            throw new DomainException("Ціна товару має бути більшою за нуль.");

        Price = newPrice;
        Touch();
    }

    public void Rename(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new DomainException("Назва товару не може бути порожньою.");

        Name = name.Trim();
        Touch();
    }

    public void Deactivate()
    {
        IsActive = false;
        Touch();
    }

    public void Activate()
    {
        IsActive = true;
        Touch();
    }

    /// <summary>М'яке видалення.</summary>
    public void MarkDeleted()
    {
        IsDeleted = true;
        IsActive = false;
        Touch();
    }

    /// <summary>Оновлення рейтингу подією від сервісу Відгуків (цей сервіс його не обчислює).</summary>
    public void ApplyRating(decimal? averageRating, int reviewsCount)
    {
        if (averageRating is < 1 or > 5)
            throw new DomainException("Середній рейтинг має бути в діапазоні 1..5.");

        AverageRating = averageRating;
        ReviewsCount = reviewsCount < 0 ? 0 : reviewsCount;
        Touch();
    }

    public void SetDetail(ProductDetail detail)
    {
        Detail = detail ?? throw new DomainException("Характеристики товару не задано.");
        Touch();
    }

    public void AddImage(string url, string? alt = null, bool isPrimary = false)
    {
        if (string.IsNullOrWhiteSpace(url))
            throw new DomainException("Посилання на зображення не може бути порожнім.");
        if (_images.Any(i => i.Url == url))
            throw new DomainException("Таке зображення вже додано до товару.");

        if (isPrimary)
            foreach (var image in _images) image.ResetPrimary();

        _images.Add(new ProductImage(url, alt, _images.Count, isPrimary || _images.Count == 0));
        Touch();
    }

    /// <summary>Додає товар у категорію — M:N із власним полем AddedAt.</summary>
    public void AssignCategory(int categoryId, bool isPrimary = false, string addedBy = "system")
    {
        if (_productCategories.Any(pc => pc.CategoryId == categoryId))
            throw new DomainException("Товар уже належить цій категорії.");

        if (isPrimary)
            foreach (var link in _productCategories) link.ResetPrimary();

        _productCategories.Add(new ProductCategory(categoryId, isPrimary || _productCategories.Count == 0, addedBy));
        Touch();
    }

    public void RemoveCategory(int categoryId)
    {
        var link = _productCategories.FirstOrDefault(pc => pc.CategoryId == categoryId)
                   ?? throw new DomainException("Товар не належить цій категорії.");

        _productCategories.Remove(link);
        Touch();
    }

    private void Touch() => UpdatedAt = DateTime.UtcNow;
}
