namespace ElectroShop.Ordering.Domain.Exceptions;

/// <summary>
/// Порушення бізнес-правила: недопустимий перехід статусу, нестача товару,
/// повторне застосування акції → HTTP 409.
/// </summary>
public sealed class BusinessConflictException : DomainException
{
    /// <summary>Номер помилки збережуваної процедури, якщо конфлікт прийшов з БД.</summary>
    public int? SqlErrorNumber { get; }

    public BusinessConflictException(string message, int? sqlErrorNumber = null, Exception? inner = null)
        : base(message, inner)
    {
        SqlErrorNumber = sqlErrorNumber;
    }
}
