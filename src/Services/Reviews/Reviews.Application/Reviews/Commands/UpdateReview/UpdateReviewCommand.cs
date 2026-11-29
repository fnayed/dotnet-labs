using MongoDB.Bson;
using Reviews.Application.Common;
using Reviews.Domain.Exceptions;
using Reviews.Domain.Interfaces;
using Reviews.Domain.ValueObjects;

namespace Reviews.Application.Reviews.Commands.UpdateReview;

/// <summary>
/// Оновлення відгуку з ОПТИМІСТИЧНОЮ КОНКУРЕНТНІСТЮ:
/// ExpectedVersion приходить із заголовка If-Match (ETag).
/// </summary>
public record UpdateReviewCommand(string Id, int Rating, string? Text, long ExpectedVersion) : ICommand;

public sealed class UpdateReviewCommandHandler : ICommandHandler<UpdateReviewCommand>
{
    private readonly IReviewRepository _repository;

    public UpdateReviewCommandHandler(IReviewRepository repository) => _repository = repository;

    public async Task Handle(UpdateReviewCommand request, CancellationToken cancellationToken)
    {
        var id = ObjectId.Parse(request.Id);                 // формат перевірив валідатор

        var review = await _repository.GetByIdAsync(id, cancellationToken)
                     ?? throw new NotFoundException("Відгук", request.Id);

        review.UpdateContent(new Rating(request.Rating), request.Text);

        var updated = await _repository.UpdateAsync(review, request.ExpectedVersion, cancellationToken);

        if (!updated)
            throw new ConflictException(
                $"Відгук змінено іншим користувачем: очікувана версія {request.ExpectedVersion} не збігається з поточною.");
    }
}
