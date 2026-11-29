namespace ElectroShop.Ordering.Domain.Exceptions;

/// <summary>
/// Бізнес-валідація в BLL (правила, для яких потрібен стан БД) → HTTP 400.
/// Модельна валідація DTO виконується раніше, атрибутами DataAnnotations.
/// </summary>
public sealed class DomainValidationException : DomainException
{
    public IReadOnlyDictionary<string, string[]> Errors { get; }

    public DomainValidationException(string message)
        : this(new Dictionary<string, string[]> { [""] = new[] { message } }, message) { }

    public DomainValidationException(IReadOnlyDictionary<string, string[]> errors, string? message = null)
        : base(message ?? "Запит не пройшов бізнес-валідацію.")
    {
        Errors = errors;
    }
}
