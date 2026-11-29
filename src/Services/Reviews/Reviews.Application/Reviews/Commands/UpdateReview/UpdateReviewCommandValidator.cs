using FluentValidation;
using MongoDB.Bson;

namespace Reviews.Application.Reviews.Commands.UpdateReview;

public sealed class UpdateReviewCommandValidator : AbstractValidator<UpdateReviewCommand>
{
    public UpdateReviewCommandValidator()
    {
        RuleFor(c => c.Id)
            .Must(id => ObjectId.TryParse(id, out _))
            .WithMessage("Ідентифікатор має бути коректним ObjectId.");

        RuleFor(c => c.Rating).InclusiveBetween(1, 5).WithMessage("Оцінка має бути в діапазоні 1..5.");
        RuleFor(c => c.Text).MaximumLength(2000);
        RuleFor(c => c.ExpectedVersion).GreaterThan(0).WithMessage("Очікувана версія має бути додатною.");
    }
}
