namespace ElectroShop.Ordering.Domain.Exceptions;

/// <summary>Ресурс не знайдено → HTTP 404.</summary>
public sealed class NotFoundException : DomainException
{
    public string Resource { get; }
    public object? Key { get; }

    public NotFoundException(string resource, object? key = null, Exception? inner = null)
        : base(key is null ? $"{resource} не знайдено." : $"{resource} з ідентифікатором '{key}' не знайдено.", inner)
    {
        Resource = resource;
        Key = key;
    }

    public NotFoundException(string message, Exception? inner) : base(message, inner)
    {
        Resource = "Resource";
    }
}
