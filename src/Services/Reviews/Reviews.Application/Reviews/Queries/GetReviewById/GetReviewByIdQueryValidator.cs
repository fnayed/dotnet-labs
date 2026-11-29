using FluentValidation;
using MongoDB.Bson;

namespace Reviews.Application.Reviews.Queries.GetReviewById;

/// <summary>Перевірка MongoDB-специфічного поля: коректність рядка ObjectId.</summary>
public sealed class GetReviewByIdQueryValidator : AbstractValidator<GetReviewByIdQuery>
{
    public GetReviewByIdQueryValidator()
    {
        RuleFor(q => q.Id)
            .NotEmpty().WithMessage("Ідентифікатор обов'язковий.")
            .Must(id => ObjectId.TryParse(id, out _))
            .WithMessage("Ідентифікатор має бути коректним ObjectId (24 шістнадцяткові символи).");
    }
}
