namespace ElectroShop.Catalog.Domain.Exceptions;

/// <summary>Сутність не знайдено → HTTP 404.</summary>
public sealed class EntityNotFoundException : Exception
{
    public string EntityName { get; }
    public object? Key { get; }

    public EntityNotFoundException(string entityName, object? key = null)
        : base(key is null ? $"{entityName} не знайдено." : $"{entityName} з ідентифікатором '{key}' не знайдено.")
    {
        EntityName = entityName;
        Key = key;
    }
}
