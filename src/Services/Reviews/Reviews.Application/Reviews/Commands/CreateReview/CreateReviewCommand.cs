using Reviews.Application.Common;
using Reviews.Domain.Entities;
using Reviews.Domain.Interfaces;
using Reviews.Domain.ValueObjects;

namespace Reviews.Application.Reviews.Commands.CreateReview;

/// <summary>Команда створення відгуку; повертає рядковий ObjectId документа.</summary>
public record CreateReviewCommand(
    long ProductId,
    string ProductName,
    string CustomerId,
    string DisplayName,
    bool IsVerifiedBuyer,
    int Rating,
    string? Text,
    IReadOnlyList<string>? Photos = null) : ICommand<string>;

public sealed class CreateReviewCommandHandler : ICommandHandler<CreateReviewCommand, string>
{
    private readonly IReviewRepository _repository;

    public CreateReviewCommandHandler(IReviewRepository repository) => _repository = repository;

    public async Task<string> Handle(CreateReviewCommand request, CancellationToken cancellationToken)
    {
        // Інваріанти перевіряють самі VO та сутність (Rating 1..5, непорожні поля).
        var review = new Review(
            new ProductRef(request.ProductId, request.ProductName),
            new Author(request.CustomerId, request.DisplayName, request.IsVerifiedBuyer),
            new Rating(request.Rating),
            request.Text);

        foreach (var photo in request.Photos ?? Array.Empty<string>())
            review.AddPhoto(photo);

        await _repository.AddAsync(review, cancellationToken);

        return review.Id.ToString();
    }
}
