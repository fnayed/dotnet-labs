using FluentValidation;
using MediatR;

namespace Reviews.Application.Common.Behaviors;

/// <summary>
/// Валідація як «обгортка» навколо обробника: кожна команда й кожен запит
/// проходять через усі свої валідатори FluentValidation ДО виклику обробника.
/// Усі помилки збираються разом; за наявності помилок кидається
/// ValidationException — обробник при цьому НЕ викликається.
/// </summary>
public sealed class ValidationBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
{
    private readonly IEnumerable<IValidator<TRequest>> _validators;

    public ValidationBehavior(IEnumerable<IValidator<TRequest>> validators) => _validators = validators;

    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken)
    {
        if (!_validators.Any())
            return await next();

        var context = new ValidationContext<TRequest>(request);

        // Валідатори можуть бути асинхронними (наприклад, із запитом до MongoDB).
        var results = await Task.WhenAll(
            _validators.Select(v => v.ValidateAsync(context, cancellationToken)));

        var failures = results.SelectMany(r => r.Errors).Where(f => f is not null).ToList();

        if (failures.Count > 0)
            throw new ValidationException(failures);     // обробник не викличеться

        return await next();
    }
}
