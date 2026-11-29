using Reviews.Domain.Common;
using Reviews.Domain.Exceptions;

namespace Reviews.Domain.ValueObjects;

/// <summary>
/// Value Object «посилання на товар»: productId із БД Каталогу (БЕЗ FK) разом із
/// денормалізованою назвою — щоб читати стрічку відгуків без виклику Каталогу.
/// </summary>
public sealed class ProductRef : ValueObject
{
    public ProductRef(long productId, string productName)
    {
        if (productId <= 0)
            throw new DomainException("Ідентифікатор товару має бути додатним.");
        if (string.IsNullOrWhiteSpace(productName))
            throw new DomainException("Назва товару не може бути порожньою.");

        ProductId = productId;
        ProductName = productName.Trim();
    }

    public long ProductId { get; }

    /// <summary>Денормалізовано; оновлюється подією ProductChanged від Каталогу.</summary>
    public string ProductName { get; }

    public ProductRef WithName(string productName) => new(ProductId, productName);

    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return ProductId;
        yield return ProductName;
    }
}
