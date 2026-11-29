using MongoDB.Bson;
using MongoDB.Driver;
using Reviews.Domain.Entities;
using Reviews.Domain.Interfaces;
using Reviews.Infrastructure.Persistence;

namespace Reviews.Infrastructure.Repositories;

/// <summary>
/// Реалізація доменного інтерфейсу на MongoDB.Driver.
/// Усі операції асинхронні; оновлення застосовується лише до документа з
/// очікуваною версією (optimistic concurrency).
/// </summary>
public sealed class ReviewRepository : IReviewRepository
{
    private readonly IMongoCollection<Review> _collection;

    public ReviewRepository(MongoDbContext context) => _collection = context.Reviews;

    public async Task<Review?> GetByIdAsync(ObjectId id, CancellationToken ct = default)
    {
        var filter = Builders<Review>.Filter.And(
            Builders<Review>.Filter.Eq(r => r.Id, id),
            Builders<Review>.Filter.Ne(r => r.IsDeleted, true));

        return await _collection.Find(filter).FirstOrDefaultAsync(ct);
    }

    /// <summary>Один автор — один відгук на товар (підкріплено унікальним індексом).</summary>
    public Task<bool> ExistsForProductAsync(long productId, string customerId, CancellationToken ct = default)
    {
        var filter = Builders<Review>.Filter.And(
            Builders<Review>.Filter.Eq(r => r.Product.ProductId, productId),
            Builders<Review>.Filter.Eq(r => r.Author.CustomerId, customerId),
            Builders<Review>.Filter.Ne(r => r.IsDeleted, true));

        return _collection.Find(filter).AnyAsync(ct);
    }

    public Task AddAsync(Review review, CancellationToken ct = default)
        => _collection.InsertOneAsync(review, cancellationToken: ct);

    /// <summary>
    /// ОПТИМІСТИЧНА КОНКУРЕНТНІСТЬ: у фільтр входить очікувана версія.
    /// Якщо документ уже змінили, MatchedCount == 0 → повертаємо false,
    /// а обробник перетворює це на ConflictException (409).
    /// </summary>
    public async Task<bool> UpdateAsync(Review review, long expectedVersion, CancellationToken ct = default)
    {
        var filter = Builders<Review>.Filter.And(
            Builders<Review>.Filter.Eq(r => r.Id, review.Id),
            Builders<Review>.Filter.Eq(r => r.Version, expectedVersion));

        var result = await _collection.ReplaceOneAsync(filter, review, new ReplaceOptions(), ct);

        return result.MatchedCount > 0;          // 0 → хтось змінив документ раніше
    }

    /// <summary>М'яке видалення: документ лишається, але зникає з вибірок.</summary>
    public async Task<bool> DeleteAsync(ObjectId id, CancellationToken ct = default)
    {
        var filter = Builders<Review>.Filter.And(
            Builders<Review>.Filter.Eq(r => r.Id, id),
            Builders<Review>.Filter.Ne(r => r.IsDeleted, true));

        var update = Builders<Review>.Update
            .Set(r => r.IsDeleted, true)
            .Set(r => r.UpdatedAt, DateTime.UtcNow)
            .Inc(r => r.Version, 1);

        var result = await _collection.UpdateOneAsync(filter, update, cancellationToken: ct);

        return result.ModifiedCount > 0;
    }
}
