using MongoDB.Bson;
using MongoDB.Driver;
using Reviews.Domain.Entities;
using Reviews.Domain.Interfaces;
using Reviews.Infrastructure.Persistence;

namespace Reviews.Infrastructure.Repositories;

public sealed class DiscussionRepository : IDiscussionRepository
{
    private readonly IMongoCollection<Discussion> _collection;

    public DiscussionRepository(MongoDbContext context) => _collection = context.Discussions;

    public Task<Discussion?> GetByIdAsync(ObjectId id, CancellationToken ct = default)
        => _collection.Find(d => d.Id == id).FirstOrDefaultAsync(ct)!;

    public async Task<IReadOnlyList<Discussion>> GetByProductAsync(long productId, CancellationToken ct = default)
        => await _collection.Find(d => d.Product.ProductId == productId)
                            .SortByDescending(d => d.LastMessageAt)
                            .ToListAsync(ct);

    public Task AddAsync(Discussion discussion, CancellationToken ct = default)
        => _collection.InsertOneAsync(discussion, cancellationToken: ct);

    public async Task<bool> UpdateAsync(Discussion discussion, long expectedVersion, CancellationToken ct = default)
    {
        var filter = Builders<Discussion>.Filter.And(
            Builders<Discussion>.Filter.Eq(d => d.Id, discussion.Id),
            Builders<Discussion>.Filter.Eq(d => d.Version, expectedVersion));

        var result = await _collection.ReplaceOneAsync(filter, discussion, new ReplaceOptions(), ct);
        return result.MatchedCount > 0;
    }
}
