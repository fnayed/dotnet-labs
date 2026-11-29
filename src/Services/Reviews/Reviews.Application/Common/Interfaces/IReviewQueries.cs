using Reviews.Application.Common.Models;
using Reviews.Application.Reviews.Queries.GetReviewById;
using Reviews.Application.Reviews.Queries.GetReviewsList;

namespace Reviews.Application.Common.Interfaces;

/// <summary>
/// Контракт ЧИТАННЯ, оголошений в Application. Обробник запиту не звертається
/// до IMongoCollection напряму — реалізація в Infrastructure використовує
/// проєкції та aggregation pipeline (так само, як IOrderQueries в eShop).
/// </summary>
public interface IReviewQueries
{
    Task<ReviewDto?> GetByIdAsync(string id, CancellationToken ct = default);

    /// <summary>Пагінація й фільтрація виконуються засобами MongoDB ($match, skip/limit).</summary>
    Task<PagedList<ReviewListItemDto>> GetListAsync(GetReviewsListQuery query, CancellationToken ct = default);

    /// <summary>Курсорна пагінація: наступна сторінка — після останнього Id.</summary>
    Task<CursorPage<ReviewListItemDto>> GetPageAfterAsync(
        long? productId, string? lastId, int pageSize, CancellationToken ct = default);

    /// <summary>Агрегація: середній рейтинг і кількість відгуків по товару.</summary>
    Task<ProductRatingDto?> GetProductRatingAsync(long productId, CancellationToken ct = default);
}

/// <summary>Результат aggregation pipeline — джерело події ProductRatingRecalculated.</summary>
public record ProductRatingDto(long ProductId, string ProductName, double AverageRating, long ReviewsCount);
