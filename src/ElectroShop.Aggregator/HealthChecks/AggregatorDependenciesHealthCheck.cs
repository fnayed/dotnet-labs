using Grpc.Core;
using Grpc.Health.V1;
using Grpc.Net.ClientFactory;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace ElectroShop.Aggregator.HealthChecks;

/// <summary>
/// Readiness Aggregator'а: опитує всі три сервіси стандартним gRPC Health
/// Checking Protocol паралельно.
///
///   недоступний Orders (критичний)   → Unhealthy: картку зібрати неможливо;
///   недоступні Catalog/Reviews       → Degraded: відповідь буде частковою,
///                                      але сервіс приймає трафік далі.
/// </summary>
public sealed class AggregatorDependenciesHealthCheck : IHealthCheck
{
    private readonly GrpcClientFactory _clientFactory;
    private readonly ILogger<AggregatorDependenciesHealthCheck> _logger;

    public AggregatorDependenciesHealthCheck(
        GrpcClientFactory clientFactory,
        ILogger<AggregatorDependenciesHealthCheck> logger)
    {
        _clientFactory = clientFactory;
        _logger = logger;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var checks = new[]
        {
            ("orders-api", "orders-health", true),      // критичний
            ("catalog-api", "catalog-health", true),    // критичний
            ("reviews-api", "reviews-health", false)    // некритичний
        };

        var results = await Task.WhenAll(checks.Select(c => ProbeAsync(c.Item1, c.Item2, cancellationToken)));

        var data = results.ToDictionary(r => r.Service, object (r) => r.Status);

        var criticalDown = results
            .Where(r => checks.First(c => c.Item1 == r.Service).Item3)
            .Where(r => !r.IsServing)
            .Select(r => r.Service)
            .ToArray();

        if (criticalDown.Length > 0)
            return HealthCheckResult.Unhealthy(
                $"Критичні сервіси недоступні: {string.Join(", ", criticalDown)}", data: data);

        var anyDown = results.Where(r => !r.IsServing).Select(r => r.Service).ToArray();

        return anyDown.Length > 0
            ? HealthCheckResult.Degraded(
                $"Недоступні некритичні сервіси: {string.Join(", ", anyDown)} — відповіді будуть частковими", data: data)
            : HealthCheckResult.Healthy("Усі залежні сервіси відповідають", data);
    }

    private async Task<(string Service, string Status, bool IsServing)> ProbeAsync(
        string serviceName, string clientName, CancellationToken ct)
    {
        try
        {
            var client = _clientFactory.CreateClient<Health.HealthClient>(clientName);

            var response = await client.CheckAsync(
                new HealthCheckRequest(),
                deadline: DateTime.UtcNow.AddSeconds(2),   // швидке виявлення недоступності
                cancellationToken: ct);

            return (serviceName, response.Status.ToString(),
                    response.Status == HealthCheckResponse.Types.ServingStatus.Serving);
        }
        catch (RpcException ex)
        {
            _logger.LogWarning("Health check {Service}: gRPC {StatusCode}", serviceName, ex.StatusCode);
            return (serviceName, $"Unavailable ({ex.StatusCode})", false);
        }
    }
}
