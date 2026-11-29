using ElectroShop.Catalog.Bll.Dtos;
using FluentValidation;

namespace ElectroShop.Catalog.Bll.Validators;

public sealed class UpdateProductDtoValidator : AbstractValidator<UpdateProductDto>
{
    public UpdateProductDtoValidator()
    {
        RuleFor(x => x.Name)
            .Must(name => !name.Trim().All(char.IsDigit))
            .WithMessage("Назва не може складатися лише з цифр.");

        RuleFor(x => x.Price)
            .GreaterThan(0).WithMessage("Ціна має бути більшою за нуль.");
    }
}
