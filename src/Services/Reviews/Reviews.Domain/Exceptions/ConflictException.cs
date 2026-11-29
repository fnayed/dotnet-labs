namespace Reviews.Domain.Exceptions;

/// <summary>Конфлікт стану, зокрема конфлікт версій документа → HTTP 409.</summary>
public sealed class ConflictException : Exception
{
    public ConflictException(string message, Exception? inner = null) : base(message, inner) { }
}
