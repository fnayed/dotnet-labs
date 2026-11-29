using ElectroShop.Ordering.Domain.Models;

namespace ElectroShop.Ordering.Dal.Abstractions;

/// <summary>
/// Репозиторій покупців. Реалізований на ЧИСТОМУ ADO.NET і свідомо НЕ успадковує
/// IGenericRepository&lt;T&gt;: він демонструє ручну роботу з SqlConnection/SqlCommand,
/// параметризацією та читанням через SqlDataReader, тож універсальний CRUD тут зайвий.
/// </summary>
public interface ICustomerRepository
{
    Task<Customer?> GetByIdAsync(long id, CancellationToken ct = default);

    Task<Customer?> GetByEmailAsync(string email, CancellationToken ct = default);

    /// <summary>Покупець разом із профілем (1:1) — два набори з одного запиту.</summary>
    Task<Customer?> GetWithProfileAsync(long id, CancellationToken ct = default);

    Task<IReadOnlyList<Customer>> SearchAsync(string? namePart, int page, int pageSize, CancellationToken ct = default);

    /// <summary>Створює покупця разом із профілем; повертає Id.</summary>
    Task<long> CreateAsync(Customer customer, CancellationToken ct = default);

    Task<bool> UpdateAsync(Customer customer, CancellationToken ct = default);

    /// <summary>М'яке видалення (IsDeleted = 1).</summary>
    Task<bool> SoftDeleteAsync(long id, CancellationToken ct = default);
}
