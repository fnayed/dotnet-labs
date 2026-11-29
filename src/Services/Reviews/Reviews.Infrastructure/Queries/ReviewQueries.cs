using MongoDB.Bson;
using MongoDB.Driver;
using Reviews.Application.Common.Interfaces;
using Reviews.Application.Common.Models;
using Reviews.Application.Reviews.Queries.GetReviewById;
using Reviews.Application.Reviews.Queries.GetReviewsList;
using Reviews.Domain.Entities;
using Reviews.Infrastructure.Persistence;

namespace Reviews.Infrastructure.Queries;

/// <summary>
/// Реалізація читання: проєкція одразу в DTO — з бази вибираються лише
/// потрібні поля. Фільтрація та пагінація виконуються засобами MongoDB
/// ($match, skip/limit), а не в пам'яті.
/// </summary>
public sealed class ReviewQueries : IReviewQueries
{
    private readonly IMongoCollection<Review> _collection;

    public ReviewQueries(MongoDbContext context) => _collection = context.Reviews;

    public async Task<ReviewDto?> GetByIdAsync(string id, CancellationToken ct = default)
    {
        if (!ObjectId.TryParse(id, out var objectId)) return null;

        var filter = Builders<Review>.Filter.And(
            Builders<Review>.Filter.Eq(r => r.Id, objectId),
            Builders<Review>.Filter.Ne(r => r.IsDeleted, true));

        return await _collection.Find(filter)
            .Project(r => new ReviewDto
            {
                Id = r.Id.ToString(),
                ProductId = r.Product.ProductId,
                ProductName = r.Product.ProductName,
                AuthorId = r.Author.CustomerId,
                AuthorName = r.Author.DisplayName,
                IsVerifiedBuyer = r.Author.IsVerifiedBuyer,
                Rating = r.Rating.Value,
                Text = r.Text,
                Status = r.Status.ToString(),
                DiscussionId = r.DiscussionId,
                Version = r.Version,
                CreatedAt = r.CreatedAt,
                UpdatedAt = r.UpdatedAt,
                Photos = r.Photos.ToList(),
                Comments = r.Comments.Select(c => new CommentDto
                {
                    Author = c.Author,
                    Text = c.Text,
                    CreatedAt = c.CreatedAt,
                    Likes = c.Likes
                }).ToList()
            })
            .FirstOrDefaultAsync(ct);
    }

    public async Task<PagedList<ReviewListItemDto>> GetListAsync(
        GetReviewsListQuery query, CancellationToken ct = default)
    {
        var builder = Builders<Review>.Filter;
        var filter = builder.Ne(r => r.IsDeleted, true);

        if (query.ProductId is { } productId)
            filter &= builder.Eq(r => r.Product.ProductId, productId);

        if (query.Status is { Length: > 0 } status && Enum.TryParse<ReviewStatus>(status, out var parsed))
            filter &= builder.Eq(r => r.Status, parsed);

        if (query.MinRating is { } minRating)
            filter &= builder.Gte(r => r.Rating.Value, minRating);

        if (!string.IsNullOrWhiteSpace(query.Search))
            filter &= builder.Text(query.Search);          // text-індекс

        // Загальна кількість і сторінка — два запити до MongoDB, обидва на сервері.
        var totalCount = await _collection.CountDocumentsAsync(filter, cancellationToken: ct);

        var items = await _collection.Find(filter)
            .SortByDescending(r => r.CreatedAt)
            .Skip((query.Page - 1) * query.PageSize)
            .Limit(query.PageSize)
            .Project(r => new ReviewListItemDto
            {
                Id = r.Id.ToString(),
                ProductId = r.Product.ProductId,
                ProductName = r.Product.ProductName,
                AuthorName = r.Author.DisplayName,
                Rating = r.Rating.Value,
                Text = r.Text,
                Status = r.Status.ToString(),
                CommentsCount = r.Comments.Count,
                HasPhotos = r.Photos.Count > 0,
                CreatedAt = r.CreatedAt
            })
            .ToListAsync(ct);

        return new PagedList<ReviewListItemDto>(items, totalCount, query.Page, query.PageSize);
    }

    /// <summary>
    /// КУРСОРНА пагінація: наступна сторінка починається після останнього
    /// отриманого документа. ObjectId зростає разом із часом створення, тому
    /// сортування за ним еквівалентне сортуванню за датою, але не сповільнюється
    /// зі зростанням номера сторінки (на відміну від skip).
    /// </summary>
    public async Task<CursorPage<ReviewListItemDto>> GetPageAfterAsync(
        long? productId, string? lastId, int pageSize, CancellationToken ct = default)
    {
        var builder = Builders<Review>.Filter;
        var filter = builder.Ne(r => r.IsDeleted, true);

        if (productId is { } id)
            filter &= builder.Eq(r => r.Product.ProductId, id);

        if (ObjectId.TryParse(lastId, out var cursor))
            filter &= builder.Lt(r => r.Id, cursor);       // наступні після курсора

        var items = await _collection.Find(filter)
            .SortByDescending(r => r.Id)
            .Limit(pageSize)
            .Project(r => new ReviewListItemDto
            {
                Id = r.Id.ToString(),
                ProductId = r.Product.ProductId,
                ProductName = r.Product.ProductName,
                AuthorName = r.Author.DisplayName,
                Rating = r.Rating.Value,
                Text = r.Text,
                Status = r.Status.ToString(),
                CommentsCount = r.Comments.Count,
                HasPhotos = r.Photos.Count > 0,
                CreatedAt = r.CreatedAt
            })
            .ToListAsync(ct);

        var nextCursor = items.Count == pageSize ? items[^1].Id : null;

        return new CursorPage<ReviewListItemDto>(items, nextCursor);
    }

    /// <summary>Aggregation pipeline: середній рейтинг товару.</summary>
    public async Task<ProductRatingDto?> GetProductRatingAsync(long productId, CancellationToken ct = default)
    {
        var result = await _collection.Aggregate()
            .Match(r => r.Product.ProductId == productId
                        && r.Status == ReviewStatus.Published
                        && r.IsDeleted != true)
            .Group(r => new { r.Product.ProductId, r.Product.ProductName },
                   g => new
                   {
                       g.Key,
                       AverageRating = g.Average(x => x.Rating.Value),
                       ReviewsCount = g.LongCount()
                   })
            .FirstOrDefaultAsync(ct);

        return result is null
            ? null
            : new ProductRatingDto(
                result.Key.ProductId,
                result.Key.ProductName,
                Math.Round(result.AverageRating, 2),
                result.ReviewsCount);
    }
}
