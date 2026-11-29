namespace ElectroShop.Catalog.Domain.Exceptions;

/// <summary>Конфлікт стану (наприклад, SKU вже зайнято) → HTTP 409.</summary>
public sealed class ConflictException : Exception
{
    public ConflictException(string message, Exception? inner = null) : base(message, inner) { }
}
