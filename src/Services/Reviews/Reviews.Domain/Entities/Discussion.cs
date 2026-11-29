using Reviews.Domain.Common;
using Reviews.Domain.Exceptions;
using Reviews.Domain.ValueObjects;

namespace Reviews.Domain.Entities;

/// <summary>
/// Обговорення товару — окремий документ (referencing): кількість повідомлень
/// необмежена, тому вони не вбудовуються в Review.
/// </summary>
public class Discussion : BaseEntity
{
    private Discussion() { }

    public Discussion(ProductRef product, string title)
    {
        if (string.IsNullOrWhiteSpace(title))
            throw new DomainException("Тема обговорення не може бути порожньою.");

        Product = product ?? throw new DomainException("Посилання на товар обов'язкове.");
        Title = title.Trim();
        MessagesCount = 0;
        LastMessageAt = DateTime.UtcNow;
        CreatedAt = DateTime.UtcNow;
        Version = 1;
    }

    public ProductRef Product { get; private set; } = null!;
    public string Title { get; private set; } = "";

    /// <summary>Денормалізований лічильник — щоб не рахувати повідомлення щоразу.</summary>
    public int MessagesCount { get; private set; }

    public DateTime LastMessageAt { get; private set; }
    public bool IsClosed { get; private set; }

    public void RegisterMessage()
    {
        if (IsClosed)
            throw new DomainException("Обговорення закрите — нові повідомлення заборонені.");

        MessagesCount++;
        LastMessageAt = DateTime.UtcNow;
        Touch();
    }

    public void Close()
    {
        if (IsClosed)
            throw new DomainException("Обговорення вже закрите.");

        IsClosed = true;
        Touch();
    }
}
