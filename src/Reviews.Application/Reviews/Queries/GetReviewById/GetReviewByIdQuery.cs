using Reviews.Application.Common;
using Reviews.Application.Common.Interfaces;
using Reviews.Domain.Exceptions;

namespace Reviews.Application.Reviews.Queries.GetReviewById;

public record GetReviewByIdQuery(string Id) : IQuery<ReviewDto>;

/// <summary>Обробник читання: працює через IReviewQueries, а не через драйвер MongoDB.</summary>
public sealed class GetReviewByIdQueryHandler : IQueryHandler<GetReviewByIdQuery, ReviewDto>
{
    private readonly IReviewQueries _queries;

    public GetReviewByIdQueryHandler(IReviewQueries queries) => _queries = queries;

    public async Task<ReviewDto> Handle(GetReviewByIdQuery request, CancellationToken cancellationToken)
        => await _queries.GetByIdAsync(request.Id, cancellationToken)
           ?? throw new NotFoundException("Відгук", request.Id);
}
