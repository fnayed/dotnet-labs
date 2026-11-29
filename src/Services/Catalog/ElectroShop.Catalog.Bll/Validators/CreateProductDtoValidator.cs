using ElectroShop.Catalog.Bll.Dtos;
using FluentValidation;

namespace ElectroShop.Catalog.Bll.Validators;

/// <summary>
/// FluentValidation: складні правила, яких немає в DataAnnotations
/// (формат SKU, узгодженість полів). Дублювання простих правил уникаємо —
/// обов'язковість і довжини лишаються на DTO.
/// Валідатори реєструються через AddValidatorsFromAssembly і викликаються ЯВНО
/// (застарілий AddFluentValidation не використовуємо).
/// </summary>
public sealed class CreateProductDtoValidator : AbstractValidator<CreateProductDto>
{
    public CreateProductDtoValidator()
    {
        RuleFor(x => x.Sku)
            .Matches("^[A-Z0-9-]+$")
            .WithMessage("SKU може містити лише великі латинські літери, цифри та дефіс.");

        RuleFor(x => x.Name)
            .Must(name => !name.Trim().All(char.IsDigit))
            .WithMessage("Назва не може складатися лише з цифр.");

        RuleFor(x => x.WeightGrams)
            .GreaterThan(0).When(x => x.WeightGrams.HasValue)
            .WithMessage("Вага має бути додатною.");

        RuleFor(x => x.ImageUrl)
            .Must(url => url is null || url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            .WithMessage("Зображення має віддаватися через HTTPS.");

        RuleFor(x => x.StockQuantity)
            .LessThanOrEqualTo(100_000)
            .WithMessage("Залишок понад 100000 одиниць потребує окремого погодження.");
    }
}
