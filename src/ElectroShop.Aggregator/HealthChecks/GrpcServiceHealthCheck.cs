using Grpc.Core;
using Grpc.Health.V1;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace ElectroShop.Aggregator.HealthChecks;

/// <summary>
/// Перевірка доступності залежного мікросервісу стандартним gRPC Health
/// Checking Protocol. Health check ідемпотентний і без побічних ефектів:
/// він лише питає сервіс про його стан.
///
/// Короткий таймаут (2 с) — недоступність треба виявляти швидко, інакше
/// readiness-перевірка Aggregator сама стане повільною.
/// </summary>
public sealed class GrpcServiceHealthCheck : IHealthCheck
{
    private readonly Health.HealthClient _client;
    private readonly string _serviceName;
    private readonly ILogger<GrpcServiceHealthCheck> _logger;

    public GrpcServiceHealthCheck(
        Health.HealthClient client,
        string serviceName,
        ILogger<GrpcServiceHealthCheck> logger)
    {
        _client = client;
        _serviceName = serviceName;
        _logger = logger;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await _client.CheckAsync(
                new HealthCheckRequest(),
                deadline: DateTime.UtcNow.AddSeconds(2),
                cancellationToken: cancellationToken);

            return response.Status switch
            {
                HealthCheckResponse.Types.ServingStatus.Serving =>
                    HealthCheckResult.Healthy($"{_serviceName} відповідає"),

                HealthCheckResponse.Types.ServingStatus.NotServing =>
                    HealthCheckResult.Unhealthy($"{_serviceName} повідомив NotServing"),

                _ => HealthCheckResult.Degraded($"{_serviceName} повернув статус {response.Status}")
            };
        }
        catch (RpcException ex)
        {
            _logger.LogWarning(ex, "Health check {ServiceName}: gRPC {StatusCode}",
                _serviceName, ex.StatusCode);

            return HealthCheckResult.Unhealthy(
                $"{_serviceName} недоступний (gRPC {ex.StatusCode})", ex);
        }
    }
}
