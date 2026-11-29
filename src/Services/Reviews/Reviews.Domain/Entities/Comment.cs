using Reviews.Domain.Exceptions;

namespace Reviews.Domain.Entities;

/// <summary>
/// Вбудований піддокумент коментаря. Живе лише всередині агрегату Review,
/// тому власного Id-документа не має.
/// </summary>
public class Comment
{
    private Comment() { }        // для десеріалізації BSON

    public Comment(string author, string text, DateTime createdAt)
    {
        if (string.IsNullOrWhiteSpace(author))
            throw new DomainException("Автор коментаря обов'язковий.");
        if (string.IsNullOrWhiteSpace(text))
            throw new DomainException("Текст коментаря не може бути порожнім.");
        if (text.Length > 1000)
            throw new DomainException("Коментар не може бути довшим за 1000 символів.");

        Author = author.Trim();
        Text = text.Trim();
        CreatedAt = createdAt;
        Likes = 0;
    }

    public string Author { get; private set; } = "";
    public string Text { get; private set; } = "";
    public DateTime CreatedAt { get; private set; }
    public int Likes { get; private set; }

    public void Like() => Likes++;
}
