using Reviews.Domain.Common;
using Reviews.Domain.Exceptions;
using Reviews.Domain.ValueObjects;

namespace Reviews.Domain.Entities;

/// <summary>Статус модерації відгуку.</summary>
public enum ReviewStatus
{
    Pending = 0,
    Published = 1,
    Rejected = 2
}

/// <summary>
/// Корінь агрегату «Відгук» (документ колекції reviews з Лаб. 01).
/// Інкапсуляція: приватні setter-и, зміна стану лише методами, валідація в
/// конструкторі та методах, порушення правил — доменні винятки.
/// Особливості MongoDB: вбудований Value Object author, вбудований масив
/// коментарів, масив фото, посилання на обговорення (reference), гнучка схема.
/// </summary>
public class Review : BaseEntity
{
    private readonly List<Comment> _comments = new();       // вбудований масив
    private readonly List<string> _photos = new();

    // Конструктор для десеріалізації BSON.
    private Review() { }

    public Review(ProductRef product, Author author, Rating rating, string? text = null)
    {
        Product = product ?? throw new DomainException("Посилання на товар обов'язкове.");
        Author = author ?? throw new DomainException("Автор відгуку обов'язковий.");
        Rating = rating ?? throw new DomainException("Оцінка обов'язкова.");

        if (text is { Length: > 2000 })
            throw new DomainException("Текст відгуку не може бути довшим за 2000 символів.");

        Text = text?.Trim();
        Status = ReviewStatus.Pending;
        CreatedAt = DateTime.UtcNow;
        Version = 1;
    }

    public ProductRef Product { get; private set; } = null!;     // вбудований VO
    public Author Author { get; private set; } = null!;          // вбудований VO
    public Rating Rating { get; private set; } = null!;          // вбудований VO
    public string? Text { get; private set; }
    public ReviewStatus Status { get; private set; }
    public bool IsDeleted { get; private set; }

    /// <summary>Reference на документ колекції discussions (гібридний підхід).</summary>
    public string? DiscussionId { get; private set; }

    public IReadOnlyCollection<Comment> Comments => _comments.AsReadOnly();
    public IReadOnlyCollection<string> Photos => _photos.AsReadOnly();

    // --- бізнес-правила ---

    public void UpdateContent(Rating rating, string? text)
    {
        if (Status == ReviewStatus.Rejected)
            throw new DomainException("Відхилений відгук редагувати не можна.");
        if (text is { Length: > 2000 })
            throw new DomainException("Текст відгуку не може бути довшим за 2000 символів.");

        Rating = rating ?? throw new DomainException("Оцінка обов'язкова.");
        Text = text?.Trim();
        Touch();
    }

    /// <summary>Додає коментар у вбудований масив.</summary>
    public void AddComment(string author, string text)
    {
        if (Status != ReviewStatus.Published)
            throw new DomainException("Коментувати можна лише опублікований відгук.");
        if (_comments.Count >= 100)
            throw new DomainException("Досягнуто межу в 100 коментарів — продовжуйте в обговоренні.");

        _comments.Add(new Comment(author, text, DateTime.UtcNow));
        Touch();
    }

    public void AddPhoto(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
            throw new DomainException("Посилання на фото не може бути порожнім.");
        if (_photos.Contains(url))
            throw new DomainException("Це фото вже додано до відгуку.");
        if (_photos.Count >= 10)
            throw new DomainException("До відгуку можна додати не більше 10 фото.");

        _photos.Add(url);
        Touch();
    }

    public void Publish()
    {
        if (Status == ReviewStatus.Published)
            throw new DomainException("Відгук уже опубліковано.");

        Status = ReviewStatus.Published;
        Touch();
    }

    public void Reject(string reason)
    {
        if (string.IsNullOrWhiteSpace(reason))
            throw new DomainException("Причина відхилення обов'язкова.");
        if (Status == ReviewStatus.Published)
            throw new DomainException("Опублікований відгук спершу треба зняти з публікації.");

        Status = ReviewStatus.Rejected;
        Touch();
    }

    /// <summary>Прив'язує обговорення (referencing на окрему колекцію).</summary>
    public void LinkDiscussion(string discussionId)
    {
        if (string.IsNullOrWhiteSpace(discussionId))
            throw new DomainException("Ідентифікатор обговорення не може бути порожнім.");

        DiscussionId = discussionId;
        Touch();
    }

    /// <summary>Оновлення денормалізованої назви товару подією від Каталогу.</summary>
    public void RenameProduct(string productName)
    {
        Product = Product.WithName(productName);
        Touch();
    }

    public void MarkDeleted()
    {
        IsDeleted = true;
        Touch();
    }
}
