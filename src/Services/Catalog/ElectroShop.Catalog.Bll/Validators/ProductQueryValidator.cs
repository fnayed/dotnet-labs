using ElectroShop.Catalog.Bll.Dtos;
using FluentValidation;

namespace ElectroShop.Catalog.Bll.Validators;

public sealed class ProductQueryValidator : AbstractValidator<ProductQuery>
{
    private static readonly string[] AllowedSortFields = { "name", "price", "created", "stock" };

    public ProductQueryValidator()
    {
        RuleFor(q => q.SortBy)
            .Must(field => AllowedSortFields.Contains(field.ToLowerInvariant()))
            .WithMessage($"Сортування дозволене лише за полями: {string.Join(", ", AllowedSortFields)}.");

        RuleFor(q => q.SortDir)
            .Must(dir => dir.Equals("asc", StringComparison.OrdinalIgnoreCase)
                      || dir.Equals("desc", StringComparison.OrdinalIgnoreCase))
            .WithMessage("sortDir має бути 'asc' або 'desc'.");

        RuleFor(q => q.MaxPrice)
            .GreaterThanOrEqualTo(q => q.MinPrice!.Value)
            .When(q => q.MinPrice.HasValue && q.MaxPrice.HasValue)
            .WithMessage("maxPrice не може бути меншим за minPrice.");
    }
}
