using Microsoft.Extensions.Logging;
using MongoDB.Driver;
using Reviews.Domain.Entities;
using Reviews.Infrastructure.Persistence;

namespace Reviews.Infrastructure.Seeding;

public interface IIndexCreationService
{
    Task CreateIndexesAsync(CancellationToken ct = default);
}

/// <summary>
/// Створює індекси під час старту застосунку. Повторне створення наявного
/// індексу безпечне — MongoDB його не дублює.
/// </summary>
public sealed class MongoIndexCreationService : IIndexCreationService
{
    private readonly MongoDbContext _context;
    private readonly ILogger<MongoIndexCreationService> _logger;

    public MongoIndexCreationService(MongoDbContext context, ILogger<MongoIndexCreationService> logger)
    {
        _context = context;
        _logger = logger;
    }

    public async Task CreateIndexesAsync(CancellationToken ct = default)
    {
        var reviews = _context.Reviews;

        var reviewIndexes = new[]
        {
            // складений індекс під «останні відгуки про товар із певним статусом»
            new CreateIndexModel<Review>(
                Builders<Review>.IndexKeys
                    .Ascending(r => r.Product.ProductId)
                    .Ascending(r => r.Status)
                    .Descending(r => r.CreatedAt),
                new CreateIndexOptions { Name = "ix_product_status_created" }),

            // усі відгуки конкретного автора
            new CreateIndexModel<Review>(
                Builders<Review>.IndexKeys
                    .Ascending(r => r.Author.CustomerId)
                    .Descending(r => r.CreatedAt),
                new CreateIndexOptions { Name = "ix_author_created" }),

            // UNIQUE: один відгук від автора на товар
            new CreateIndexModel<Review>(
                Builders<Review>.IndexKeys
                    .Ascending(r => r.Product.ProductId)
                    .Ascending(r => r.Author.CustomerId),
                new CreateIndexOptions { Name = "ux_one_review_per_customer", Unique = true }),

            // TEXT: повнотекстовий пошук по тексту відгуку й назві товару
            new CreateIndexModel<Review>(
                Builders<Review>.IndexKeys
                    .Text(r => r.Text!)
                    .Text(r => r.Product.ProductName),
                new CreateIndexOptions { Name = "tx_review_text" })
        };

        await reviews.Indexes.CreateManyAsync(reviewIndexes, ct);

        var discussionIndexes = new[]
        {
            new CreateIndexModel<Discussion>(
                Builders<Discussion>.IndexKeys
                    .Ascending(d => d.Product.ProductId)
                    .Descending(d => d.LastMessageAt),
                new CreateIndexOptions { Name = "ix_product_lastmessage" })
        };

        await _context.Discussions.Indexes.CreateManyAsync(discussionIndexes, ct);

        _logger.LogInformation("Індекси MongoDB створено або вже існували");
    }
}
