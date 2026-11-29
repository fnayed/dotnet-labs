using FluentValidation;
using Reviews.Domain.Interfaces;

namespace Reviews.Application.Reviews.Commands.CreateReview;

/// <summary>
/// Валідатор команди. Містить і просту перевірку значень, і АСИНХРОННЕ
/// правило із запитом до MongoDB (через доменний інтерфейс, не через драйвер):
/// один автор — один відгук на товар.
/// </summary>
public sealed class CreateReviewCommandValidator : AbstractValidator<CreateReviewCommand>
{
    public CreateReviewCommandValidator(IReviewRepository repository)
    {
        RuleFor(c => c.ProductId).GreaterThan(0).WithMessage("productId має бути додатним.");

        RuleFor(c => c.ProductName)
            .NotEmpty().WithMessage("Назва товару обов'язкова.")
            .MaximumLength(200);

        RuleFor(c => c.CustomerId).NotEmpty().WithMessage("Ідентифікатор автора обов'язковий.");

        RuleFor(c => c.DisplayName)
            .NotEmpty().WithMessage("Ім'я автора обов'язкове.")
            .MaximumLength(100);

        RuleFor(c => c.Rating)
            .InclusiveBetween(1, 5)
            .WithMessage("Оцінка має бути в діапазоні 1..5.");

        RuleFor(c => c.Text).MaximumLength(2000);

        RuleFor(c => c.Photos)
            .Must(p => p is null || p.Count <= 10)
            .WithMessage("До відгуку можна додати не більше 10 фото.");

        // Асинхронна перевірка стану БД — виконується в pipeline до обробника.
        RuleFor(c => c)
            .MustAsync(async (command, ct) =>
                !await repository.ExistsForProductAsync(command.ProductId, command.CustomerId, ct))
            .WithName("CustomerId")
            .WithMessage("Цей користувач уже залишив відгук на цей товар.");
    }
}
