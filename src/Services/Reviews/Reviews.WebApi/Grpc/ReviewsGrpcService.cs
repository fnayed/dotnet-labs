using ElectroShop.Reviews.Grpc;
using Grpc.Core;
using MediatR;
using Reviews.Application.Common.Interfaces;
using Reviews.Application.Reviews.Queries.GetReviewsList;

namespace Reviews.WebApi.Grpc;

/// <summary>
/// gRPC-адаптер сервісу Відгуків. Як і контролер, він лише надсилає запит у
/// MediatR — бізнес-логіка та валідація (pipeline behaviors з Лаб. 04)
/// працюють без змін.
/// </summary>
public sealed class ReviewsGrpcService : ReviewsService.ReviewsServiceBase
{
    private readonly ISender _sender;
    private readonly IReviewQueries _queries;

    public ReviewsGrpcService(ISender sender, IReviewQueries queries)
    {
        _sender = sender;
        _queries = queries;
    }

    public override async Task<ReviewsReply> GetProductReviews(
        GetProductReviewsRequest request, ServerCallContext context)
    {
        if (request.ProductId <= 0)
            throw new RpcException(new Status(StatusCode.InvalidArgument, "productId має бути додатним."));

        var query = new GetReviewsListQuery
        {
            ProductId = request.ProductId,
            Status = string.IsNullOrWhiteSpace(request.Status) ? "Published" : request.Status,
            PageSize = request.PageSize is > 0 and <= 100 ? request.PageSize : 10
        };

        try
        {
            var page = await _sender.Send(query, context.CancellationToken);

            var reply = new ReviewsReply();
            reply.Reviews.AddRange(page.Items.Select(i => new ReviewReply
            {
                Id = i.Id,
                ProductId = i.ProductId,
                AuthorName = i.AuthorName,
                Rating = i.Rating,
                Text = i.Text ?? string.Empty,
                CreatedAt = i.CreatedAt.ToString("O")
            }));

            return reply;
        }
        catch (FluentValidation.ValidationException ex)
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, ex.Message));
        }
    }

    public override async Task<ProductRatingReply> GetProductRating(
        GetProductRatingRequest request, ServerCallContext context)
    {
        var rating = await _queries.GetProductRatingAsync(request.ProductId, context.CancellationToken);

        if (rating is null)
            throw new RpcException(new Status(StatusCode.NotFound,
                $"Відгуків на товар {request.ProductId} не знайдено."));

        return new ProductRatingReply
        {
            ProductId = rating.ProductId,
            ProductName = rating.ProductName,
            AverageRating = rating.AverageRating,
            ReviewsCount = rating.ReviewsCount
        };
    }
}
