using Reviews.Application.Common;
using Reviews.Application.Common.Interfaces;
using Reviews.Application.Common.Models;

namespace Reviews.Application.Reviews.Queries.GetReviewsList;

/// <summary>
/// Запит списку відгуків: фільтри й пагінація виконуються засобами MongoDB.
/// Властивості з init-акцесорами (а не позиційний record), щоб тип прив'язувався
/// з query string стандартним model binding'ом ASP.NET Core.
/// </summary>
public record GetReviewsListQuery : IQuery<PagedList<ReviewListItemDto>>
{
    public long? ProductId { get; init; }
    public string? Status { get; init; }
    public int? MinRating { get; init; }
    public string? Search { get; init; }
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 20;
}

public sealed class GetReviewsListQueryHandler
    : IQueryHandler<GetReviewsListQuery, PagedList<ReviewListItemDto>>
{
    private readonly IReviewQueries _queries;

    public GetReviewsListQueryHandler(IReviewQueries queries) => _queries = queries;

    public Task<PagedList<ReviewListItemDto>> Handle(
        GetReviewsListQuery request, CancellationToken cancellationToken)
        => _queries.GetListAsync(request, cancellationToken);
}
