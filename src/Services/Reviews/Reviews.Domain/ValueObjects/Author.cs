using Reviews.Domain.Common;
using Reviews.Domain.Exceptions;

namespace Reviews.Domain.ValueObjects;

/// <summary>
/// Value Object «автор відгуку» — незмінний, порівнюється за значенням.
/// customerId — посилання на БД Замовлень (без FK), displayName — денормалізована
/// копія для читання (політика дублювання з Лаб. 01).
/// </summary>
public sealed class Author : ValueObject
{
    public Author(string customerId, string displayName, bool isVerifiedBuyer = false)
    {
        if (string.IsNullOrWhiteSpace(customerId))
            throw new DomainException("Ідентифікатор автора не може бути порожнім.");
        if (string.IsNullOrWhiteSpace(displayName))
            throw new DomainException("Ім'я автора не може бути порожнім.");
        if (displayName.Length > 100)
            throw new DomainException("Ім'я автора не може бути довшим за 100 символів.");

        CustomerId = customerId.Trim();
        DisplayName = displayName.Trim();
        IsVerifiedBuyer = isVerifiedBuyer;
    }

    public string CustomerId { get; }
    public string DisplayName { get; }
    public bool IsVerifiedBuyer { get; }

    /// <summary>Незмінність: «зміна» повертає новий екземпляр.</summary>
    public Author WithDisplayName(string displayName) => new(CustomerId, displayName, IsVerifiedBuyer);

    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return CustomerId;
        yield return DisplayName;
        yield return IsVerifiedBuyer;
    }
}
