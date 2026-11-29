namespace Reviews.Domain.Common;

/// <summary>
/// Базовий Value Object: об'єкти порівнюються ЗА ЗНАЧЕННЯМ своїх компонентів,
/// а не за посиланням (той самий підхід, що у ValueObject в eShop,
/// Ordering.Domain/SeedWork).
/// </summary>
public abstract class ValueObject
{
    /// <summary>Компоненти, за якими визначається рівність.</summary>
    protected abstract IEnumerable<object?> GetEqualityComponents();

    public override bool Equals(object? obj)
    {
        if (obj is null || obj.GetType() != GetType())
            return false;

        var other = (ValueObject)obj;
        return GetEqualityComponents().SequenceEqual(other.GetEqualityComponents());
    }

    public override int GetHashCode()
    {
        var hash = new HashCode();
        foreach (var component in GetEqualityComponents())
            hash.Add(component);

        return hash.ToHashCode();
    }

    public static bool operator ==(ValueObject? left, ValueObject? right)
        => Equals(left, right);

    public static bool operator !=(ValueObject? left, ValueObject? right)
        => !Equals(left, right);
}
