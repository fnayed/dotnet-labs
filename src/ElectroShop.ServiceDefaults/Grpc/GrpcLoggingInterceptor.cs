using System.Diagnostics;
using Grpc.Core;
using Grpc.Core.Interceptors;
using Microsoft.Extensions.Logging;
using Serilog.Context;

namespace ElectroShop.ServiceDefaults.Grpc;

/// <summary>
/// Серверний interceptor: логує кожен вхідний gRPC-виклик структуровано —
/// метод, адресу клієнта (peer), статус і тривалість. Помилки логуються зі
/// статусом gRPC, а не як загальний Internal.
///
/// CorrelationId із метаданих виклику піднімається в LogContext, тому логи
/// сервера потрапляють у той самий ланцюжок, що й логи викликача.
/// </summary>
public sealed class GrpcLoggingInterceptor : Interceptor
{
    private readonly ILogger<GrpcLoggingInterceptor> _logger;

    public GrpcLoggingInterceptor(ILogger<GrpcLoggingInterceptor> logger) => _logger = logger;

    public override async Task<TResponse> UnaryServerHandler<TRequest, TResponse>(
        TRequest request,
        ServerCallContext context,
        UnaryServerMethod<TRequest, TResponse> continuation)
    {
        var correlationId = context.RequestHeaders
            .GetValue(CorrelationIdMiddleware.HeaderName.ToLowerInvariant());

        using var _ = LogContext.PushProperty("CorrelationId", correlationId ?? "(немає)");

        var stopwatch = Stopwatch.StartNew();

        _logger.LogInformation("gRPC → {GrpcMethod} від {Peer}", context.Method, context.Peer);

        try
        {
            var response = await continuation(request, context);

            stopwatch.Stop();
            _logger.LogInformation("gRPC ← {GrpcMethod} статус {GrpcStatus} за {ElapsedMs} мс",
                context.Method, StatusCode.OK, stopwatch.ElapsedMilliseconds);

            return response;
        }
        catch (RpcException ex)
        {
            stopwatch.Stop();
            _logger.LogWarning(ex, "gRPC ← {GrpcMethod} статус {GrpcStatus} за {ElapsedMs} мс: {Detail}",
                context.Method, ex.StatusCode, stopwatch.ElapsedMilliseconds, ex.Status.Detail);
            throw;
        }
        catch (Exception ex)
        {
            stopwatch.Stop();
            _logger.LogError(ex, "gRPC ← {GrpcMethod} необроблена помилка за {ElapsedMs} мс",
                context.Method, stopwatch.ElapsedMilliseconds);
            throw new RpcException(new Status(StatusCode.Internal, "Внутрішня помилка сервісу."));
        }
    }
}
