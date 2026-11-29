namespace Reviews.Domain.Exceptions;

/// <summary>Порушення бізнес-правила домену → HTTP 409.</summary>
public class DomainException : Exception
{
    public DomainException(string message, Exception? inner = null) : base(message, inner) { }
}
