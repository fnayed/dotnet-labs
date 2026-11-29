using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OpenTelemetry;
using OpenTelemetry.Context.Propagation;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using Serilog.Context;

namespace ElectroShop.ServiceDefaults.Messaging;

/// <summary>
/// Базовий споживач подій: довготривалий BackgroundService з РУЧНИМ
/// підтвердженням.
///
///   успіх                       → BasicAckAsync;
///   тимчасовий збій             → повторна публікація зі збільшеним
///                                 лічильником спроб (заголовок у вже
///                                 відправленому повідомленні змінити не можна,
///                                 тому requeue не підходить);
///   постійний збій / ліміт спроб→ BasicNackAsync(requeue: false) → DLX → DLQ.
/// </summary>
public abstract class EventConsumerBase : BackgroundService
{
    private static readonly TextMapPropagator Propagator = Propagators.DefaultTextMapPropagator;
    protected static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly IConnection _connection;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger _logger;

    private IChannel? _channel;

    protected EventConsumerBase(
        IConnection connection,
        IServiceScopeFactory scopeFactory,
        ILogger logger)
    {
        _connection = connection;
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected abstract string QueueName { get; }
    protected abstract string ExchangeName { get; }
    protected abstract string[] RoutingKeys { get; }

    /// <summary>Бізнес-обробка однієї події. Має бути ІДЕМПОТЕНТНОЮ.</summary>
    protected abstract Task HandleAsync(
        string eventType, string payload, IServiceProvider scopedServices, CancellationToken ct);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _channel = await _connection.CreateChannelAsync(cancellationToken: stoppingToken);

        await MessagingTopology.DeclareAsync(_channel, ExchangeName, QueueName, RoutingKeys, stoppingToken);

        // Скільки непідтверджених повідомлень споживач може взяти одночасно.
        await _channel.BasicQosAsync(prefetchSize: 0, prefetchCount: 10, global: false,
            cancellationToken: stoppingToken);

        var consumer = new AsyncEventingBasicConsumer(_channel);
        consumer.ReceivedAsync += (_, ea) => OnMessageAsync(ea, stoppingToken);

        await _channel.BasicConsumeAsync(QueueName, autoAck: false, consumer, cancellationToken: stoppingToken);

        _logger.LogInformation("Споживач черги {Queue} запущено", QueueName);

        // Коректне завершення при зупинці застосунку.
        await Task.Delay(Timeout.Infinite, stoppingToken).ContinueWith(_ => { }, TaskScheduler.Default);
    }

    private async Task OnMessageAsync(BasicDeliverEventArgs ea, CancellationToken stoppingToken)
    {
        var headers = ea.BasicProperties.Headers ?? new Dictionary<string, object?>();

        // Відновлення контексту трасування: значення приходять як byte[].
        var parentContext = Propagator.Extract(default, headers, ExtractHeader);
        Baggage.Current = parentContext.Baggage;

        var eventType = ea.BasicProperties.Type ?? "(невідомо)";
        var correlationId = ea.BasicProperties.CorrelationId ?? GetHeader(headers, MessagingTopology.CorrelationIdHeader) ?? "(немає)";

        using var activity = EventPublisher.ActivitySource.StartActivity(
            $"consume {ea.RoutingKey}", ActivityKind.Consumer, parentContext.ActivityContext);

        activity?.SetTag("messaging.system", "rabbitmq");
        activity?.SetTag("messaging.source", QueueName);
        activity?.SetTag("messaging.message_id", ea.BasicProperties.MessageId);
        activity?.SetTag("event.type", eventType);

        using var _ = LogContext.PushProperty("CorrelationId", correlationId);

        var payload = Encoding.UTF8.GetString(ea.Body.Span);

        try
        {
            using var scope = _scopeFactory.CreateScope();   // залежності в межах повідомлення
            await HandleAsync(eventType, payload, scope.ServiceProvider, stoppingToken);

            await _channel!.BasicAckAsync(ea.DeliveryTag, multiple: false, cancellationToken: stoppingToken);

            _logger.LogInformation("Подію {EventType} {MessageId} оброблено",
                eventType, ea.BasicProperties.MessageId);
        }
        catch (JsonException ex)
        {
            // ПОСТІЙНИЙ збій: пошкоджені дані повторювати немає сенсу.
            _logger.LogError(ex, "Некоректний JSON у повідомленні {MessageId} — відправляємо в DLQ",
                ea.BasicProperties.MessageId);

            await _channel!.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false,
                cancellationToken: stoppingToken);
        }
        catch (Exception ex)
        {
            // ТИМЧАСОВИЙ збій: база недоступна, таймаут тощо.
            _logger.LogWarning(ex, "Помилка обробки {EventType} {MessageId}",
                eventType, ea.BasicProperties.MessageId);

            await RetryOrDeadLetterAsync(ea, stoppingToken);
        }
    }

    /// <summary>
    /// Лічильник спроб у заголовку не можна змінити в уже надісланому
    /// повідомленні, тому повідомлення ПУБЛІКУЄТЬСЯ ЗАНОВО зі збільшеним
    /// лічильником, а оригінал підтверджується. Після ліміту — у DLQ.
    /// </summary>
    private async Task RetryOrDeadLetterAsync(BasicDeliverEventArgs ea, CancellationToken ct)
    {
        var headers = new Dictionary<string, object?>(ea.BasicProperties.Headers ?? new Dictionary<string, object?>());
        var retryCount = headers.TryGetValue(MessagingTopology.RetryCountHeader, out var raw) && raw is not null
            ? Convert.ToInt32(raw)
            : 0;

        if (retryCount >= MessagingTopology.MaxRetryAttempts)
        {
            _logger.LogError("Вичерпано {MaxAttempts} спроб для {MessageId} — повідомлення йде в DLQ",
                MessagingTopology.MaxRetryAttempts, ea.BasicProperties.MessageId);

            await _channel!.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false, cancellationToken: ct);
            return;
        }

        headers[MessagingTopology.RetryCountHeader] = retryCount + 1;

        var properties = new BasicProperties
        {
            MessageId = ea.BasicProperties.MessageId,
            CorrelationId = ea.BasicProperties.CorrelationId,
            Type = ea.BasicProperties.Type,
            ContentType = ea.BasicProperties.ContentType,
            DeliveryMode = DeliveryModes.Persistent,
            Headers = headers
        };

        await _channel!.BasicPublishAsync(
            exchange: ExchangeName,
            routingKey: ea.RoutingKey,
            mandatory: false,
            basicProperties: properties,
            body: ea.Body,
            cancellationToken: ct);

        await _channel.BasicAckAsync(ea.DeliveryTag, multiple: false, cancellationToken: ct);

        _logger.LogInformation("Спроба {Attempt}/{Max} для {MessageId}",
            retryCount + 1, MessagingTopology.MaxRetryAttempts, ea.BasicProperties.MessageId);
    }

    private static IEnumerable<string> ExtractHeader(IDictionary<string, object?> headers, string key)
        => GetHeader(headers, key) is { } value ? [value] : [];

    private static string? GetHeader(IDictionary<string, object?> headers, string key)
        => headers.TryGetValue(key, out var value) && value is byte[] bytes
            ? Encoding.UTF8.GetString(bytes)
            : value?.ToString();

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        if (_channel is not null)
            await _channel.CloseAsync(cancellationToken);

        await base.StopAsync(cancellationToken);
    }
}
