using System.Linq.Expressions;
using Ardalis.Specification;

namespace ElectroShop.Catalog.Dal.Abstractions;

/// <summary>
/// Async Generic Repository — той самий контракт, що в Лаб. 02, але тепер його
/// реалізує EF Core через DbSet&lt;T&gt;.
///
/// Усі методи, що звертаються до БД, асинхронні. Update і Delete лише змінюють
/// СТАН сутності в контексті, тому синхронні: запис у базу відбувається один
/// раз — у IUnitOfWork.SaveChangesAsync().
/// </summary>
public interface IGenericRepository<T> where T : class
{
    Task<T?> GetByIdAsync(object id, CancellationToken ct = default);

    Task<IReadOnlyList<T>> GetAllAsync(CancellationToken ct = default);

    Task<IReadOnlyList<T>> FindAsync(Expression<Func<T, bool>> predicate, CancellationToken ct = default);

    Task<bool> AnyAsync(Expression<Func<T, bool>> predicate, CancellationToken ct = default);

    Task<int> CountAsync(Expression<Func<T, bool>>? predicate = null, CancellationToken ct = default);

    Task AddAsync(T entity, CancellationToken ct = default);

    Task AddRangeAsync(IEnumerable<T> entities, CancellationToken ct = default);

    /// <summary>Лише позначає сутність зміненою — SQL виконає SaveChangesAsync.</summary>
    void Update(T entity);

    /// <summary>Лише позначає сутність видаленою — SQL виконає SaveChangesAsync.</summary>
    void Delete(T entity);

    // --- Specification pattern ---

    /// <summary>Вибірка за специфікацією: репозиторій лише застосовує критерії.</summary>
    Task<IReadOnlyList<T>> ListAsync(ISpecification<T> specification, CancellationToken ct = default);

    Task<T?> FirstOrDefaultAsync(ISpecification<T> specification, CancellationToken ct = default);

    /// <summary>Кількість записів за критеріями специфікації (без Skip/Take).</summary>
    Task<int> CountAsync(ISpecification<T> specification, CancellationToken ct = default);
}
