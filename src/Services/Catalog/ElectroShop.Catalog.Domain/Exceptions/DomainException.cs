namespace ElectroShop.Catalog.Domain.Exceptions;

/// <summary>Порушення бізнес-правила сутності → HTTP 409.</summary>
public class DomainException : Exception
{
    public DomainException(string message, Exception? inner = null) : base(message, inner) { }
}
