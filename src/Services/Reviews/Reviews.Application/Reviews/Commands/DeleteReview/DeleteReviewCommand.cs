using FluentValidation;
using MongoDB.Bson;
using Reviews.Application.Common;
using Reviews.Domain.Exceptions;
using Reviews.Domain.Interfaces;

namespace Reviews.Application.Reviews.Commands.DeleteReview;

public record DeleteReviewCommand(string Id) : ICommand;

public sealed class DeleteReviewCommandHandler : ICommandHandler<DeleteReviewCommand>
{
    private readonly IReviewRepository _repository;

    public DeleteReviewCommandHandler(IReviewRepository repository) => _repository = repository;

    public async Task Handle(DeleteReviewCommand request, CancellationToken cancellationToken)
    {
        var id = ObjectId.Parse(request.Id);                 // формат перевірив валідатор

        if (!await _repository.DeleteAsync(id, cancellationToken))
            throw new NotFoundException("Відгук", request.Id);
    }
}

public sealed class DeleteReviewCommandValidator : AbstractValidator<DeleteReviewCommand>
{
    public DeleteReviewCommandValidator()
        => RuleFor(c => c.Id)
            .Must(id => ObjectId.TryParse(id, out _))
            .WithMessage("Ідентифікатор має бути коректним ObjectId.");
}
