using FluentValidation;

namespace Reviews.Application.Reviews.Queries.GetReviewsList;

public sealed class GetReviewsListQueryValidator : AbstractValidator<GetReviewsListQuery>
{
    private static readonly string[] AllowedStatuses = { "Pending", "Published", "Rejected" };

    public GetReviewsListQueryValidator()
    {
        RuleFor(q => q.Page).GreaterThan(0).WithMessage("page починається з 1.");

        RuleFor(q => q.PageSize)
            .InclusiveBetween(1, 100).WithMessage("pageSize має бути в діапазоні 1..100.");

        RuleFor(q => q.MinRating)
            .InclusiveBetween(1, 5).When(q => q.MinRating.HasValue)
            .WithMessage("minRating має бути в діапазоні 1..5.");

        RuleFor(q => q.Status)
            .Must(s => s is null || AllowedStatuses.Contains(s))
            .WithMessage($"status має бути одним із: {string.Join(", ", AllowedStatuses)}.");

        RuleFor(q => q.ProductId)
            .GreaterThan(0).When(q => q.ProductId.HasValue)
            .WithMessage("productId має бути додатним.");
    }
}
