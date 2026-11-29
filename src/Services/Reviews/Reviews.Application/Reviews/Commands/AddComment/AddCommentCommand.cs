using FluentValidation;
using MongoDB.Bson;
using Reviews.Application.Common;
using Reviews.Domain.Exceptions;
using Reviews.Domain.Interfaces;

namespace Reviews.Application.Reviews.Commands.AddComment;

/// <summary>Додає коментар у вбудований масив відгуку (операція запису).</summary>
public record AddCommentCommand(string ReviewId, string Author, string Text) : ICommand;

public sealed class AddCommentCommandHandler : ICommandHandler<AddCommentCommand>
{
    private readonly IReviewRepository _repository;

    public AddCommentCommandHandler(IReviewRepository repository) => _repository = repository;

    public async Task Handle(AddCommentCommand request, CancellationToken cancellationToken)
    {
        var id = ObjectId.Parse(request.ReviewId);

        var review = await _repository.GetByIdAsync(id, cancellationToken)
                     ?? throw new NotFoundException("Відгук", request.ReviewId);

        var expectedVersion = review.Version;
        review.AddComment(request.Author, request.Text);    // правило перевіряє сутність

        if (!await _repository.UpdateAsync(review, expectedVersion, cancellationToken))
            throw new ConflictException("Відгук змінено іншим користувачем — повторіть спробу.");
    }
}

public sealed class AddCommentCommandValidator : AbstractValidator<AddCommentCommand>
{
    public AddCommentCommandValidator()
    {
        RuleFor(c => c.ReviewId)
            .Must(id => ObjectId.TryParse(id, out _))
            .WithMessage("Ідентифікатор має бути коректним ObjectId.");

        RuleFor(c => c.Author).NotEmpty().MaximumLength(100);
        RuleFor(c => c.Text).NotEmpty().MaximumLength(1000);
    }
}
