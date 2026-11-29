using Microsoft.AspNetCore.Http;

namespace ElectroShop.ServiceDefaults;

/// <summary>
/// DelegatingHandler: додає поточний CorrelationId у ВИХІДНІ HTTP-запити,
/// тому ланцюжок Gateway → Aggregator → сервіс зберігає той самий ідентифікатор.
/// Підключається до всіх HttpClient у ServiceDefaults.
/// </summary>
public sealed class CorrelationIdHandler : DelegatingHandler
{
    private readonly IHttpContextAccessor _accessor;

    public CorrelationIdHandler(IHttpContextAccessor accessor) => _accessor = accessor;

    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var correlationId = _accessor.HttpContext?.Items[CorrelationIdMiddleware.HeaderName] as string
                            ?? _accessor.HttpContext?.Request.Headers[CorrelationIdMiddleware.HeaderName].FirstOrDefault();

        if (!string.IsNullOrWhiteSpace(correlationId)
            && !request.Headers.Contains(CorrelationIdMiddleware.HeaderName))
        {
            request.Headers.TryAddWithoutValidation(CorrelationIdMiddleware.HeaderName, correlationId);
        }

        return base.SendAsync(request, cancellationToken);
    }
}
