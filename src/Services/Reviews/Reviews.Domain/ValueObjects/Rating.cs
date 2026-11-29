using Reviews.Domain.Common;
using Reviews.Domain.Exceptions;

namespace Reviews.Domain.ValueObjects;

/// <summary>Value Object «оцінка»: 1..5, валідація в конструкторі.</summary>
public sealed class Rating : ValueObject
{
    public const int Min = 1;
    public const int Max = 5;

    public Rating(int value)
    {
        if (value is < Min or > Max)
            throw new DomainException($"Оцінка має бути в діапазоні {Min}..{Max}, отримано {value}.");

        Value = value;
    }

    public int Value { get; }

    public bool IsPositive => Value >= 4;

    public static implicit operator int(Rating rating) => rating.Value;

    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Value;
    }
}
