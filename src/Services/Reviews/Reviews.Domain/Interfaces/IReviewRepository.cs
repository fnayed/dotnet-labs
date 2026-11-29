using MongoDB.Bson;
using Reviews.Domain.Entities;

namespace Reviews.Domain.Interfaces;

/// <summary>
/// Контракт доступу до даних оголошено у ВНУТРІШНЬОМУ шарі (Domain);
/// реалізація — в Infrastructure. Жодних типів драйвера MongoDB тут немає.
/// </summary>
public interface IReviewRepository
{
    Task<Review?> GetByIdAsync(ObjectId id, CancellationToken ct = default);

    Task<bool> ExistsForProductAsync(long productId, string customerId, CancellationToken ct = default);

    Task AddAsync(Review review, CancellationToken ct = default);

    /// <summary>
    /// Оптимістична конкурентність: оновлення застосовується лише до документа
    /// з очікуваною версією. Повертає false, якщо документ уже змінили (конфлікт).
    /// </summary>
    Task<bool> UpdateAsync(Review review, long expectedVersion, CancellationToken ct = default);

    Task<bool> DeleteAsync(ObjectId id, CancellationToken ct = default);
}
