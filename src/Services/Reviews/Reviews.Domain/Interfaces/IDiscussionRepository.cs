using MongoDB.Bson;
using Reviews.Domain.Entities;

namespace Reviews.Domain.Interfaces;

public interface IDiscussionRepository
{
    Task<Discussion?> GetByIdAsync(ObjectId id, CancellationToken ct = default);

    Task<IReadOnlyList<Discussion>> GetByProductAsync(long productId, CancellationToken ct = default);

    Task AddAsync(Discussion discussion, CancellationToken ct = default);

    Task<bool> UpdateAsync(Discussion discussion, long expectedVersion, CancellationToken ct = default);
}
