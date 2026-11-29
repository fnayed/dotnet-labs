using FluentValidation;
using MongoDB.Bson;
using Reviews.Application.Common;
using Reviews.Domain.Exceptions;
using Reviews.Domain.Interfaces;

namespace Reviews.Application.Reviews.Commands.PublishReview;

/// <summary>Модерація: публікація відгуку (повторна публікація → DomainException → 409).</summary>
public record PublishReviewCommand(string Id) : ICommand;

public sealed class PublishReviewCommandHandler : ICommandHandler<PublishReviewCommand>
{
    private readonly IReviewRepository _repository;

    public PublishReviewCommandHandler(IReviewRepository repository) => _repository = repository;

    public async Task Handle(PublishReviewCommand request, CancellationToken cancellationToken)
    {
        var id = ObjectId.Parse(request.Id);

        var review = await _repository.GetByIdAsync(id, cancellationToken)
                     ?? throw new NotFoundException("Відгук", request.Id);

        var expectedVersion = review.Version;
        review.Publish();

        if (!await _repository.UpdateAsync(review, expectedVersion, cancellationToken))
            throw new ConflictException("Відгук змінено іншим користувачем — повторіть спробу.");
    }
}

public sealed class PublishReviewCommandValidator : AbstractValidator<PublishReviewCommand>
{
    public PublishReviewCommandValidator()
        => RuleFor(c => c.Id)
            .Must(id => ObjectId.TryParse(id, out _))
            .WithMessage("Ідентифікатор має бути коректним ObjectId.");
}
