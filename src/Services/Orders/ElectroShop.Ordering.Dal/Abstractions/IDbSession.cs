using System.Data.Common;

namespace ElectroShop.Ordering.Dal.Abstractions;

/// <summary>
/// Спільне для всіх репозиторіїв з'єднання та поточна транзакція Unit of Work.
/// Репозиторій отримує в конструкторі саме сесію, а не рядок підключення —
/// тому всі репозиторії однієї бізнес-операції працюють в одній транзакції.
/// </summary>
public interface IDbSession
{
    /// <summary>Відкрите з'єднання (одне на HTTP-запит).</summary>
    DbConnection Connection { get; }

    /// <summary>Поточна транзакція Unit of Work (або null, якщо її не розпочато).</summary>
    DbTransaction? Transaction { get; }

    /// <summary>Гарантує, що з'єднання відкрите (ліниве відкриття).</summary>
    Task EnsureOpenAsync(CancellationToken ct = default);
}
