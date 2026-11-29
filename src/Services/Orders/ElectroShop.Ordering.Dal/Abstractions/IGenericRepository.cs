namespace ElectroShop.Ordering.Dal.Abstractions;

/// <summary>
/// Узагальнений набір CRUD-операцій, однаковий для всіх сутностей.
/// Конкретні інтерфейси успадковують його й додають лише вузькоспеціалізовані запити.
/// Методи повертають моделі домену — ніколи SqlDataReader чи DataTable.
/// </summary>
public interface IGenericRepository<T> where T : class
{
    Task<T?> GetByIdAsync(long id, CancellationToken ct = default);

    Task<IReadOnlyList<T>> GetPageAsync(int page, int pageSize, CancellationToken ct = default);

    Task<bool> ExistsAsync(long id, CancellationToken ct = default);

    Task<long> InsertAsync(T entity, CancellationToken ct = default);

    Task<bool> UpdateAsync(T entity, CancellationToken ct = default);

    Task<bool> DeleteAsync(long id, CancellationToken ct = default);
}
