namespace ElectroShop.Ordering.Domain.Exceptions;

/// <summary>Базовий доменний виняток. Усі нащадки мапляться на HTTP-статуси в API.</summary>
public abstract class DomainException : Exception
{
    protected DomainException(string message, Exception? inner = null) : base(message, inner) { }
}
