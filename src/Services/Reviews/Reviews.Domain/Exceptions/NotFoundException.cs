namespace Reviews.Domain.Exceptions;

/// <summary>Документ не знайдено → HTTP 404.</summary>
public sealed class NotFoundException : Exception
{
    public NotFoundException(string entity, object? key = null)
        : base(key is null ? $"{entity} не знайдено." : $"{entity} з ідентифікатором '{key}' не знайдено.") { }
}
