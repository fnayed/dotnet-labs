using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using OpenTelemetry;
using OpenTelemetry.Context.Propagation;
using RabbitMQ.Client;

namespace ElectroShop.ServiceDefaults.Messaging;

public interface IEventPublisher
{
    /// <summary>
    /// Публікує подію ПІСЛЯ успішного збереження змін у базі.
    /// Гарантію «не загубиться» дає патерн Transactional Outbox (за бажанням).
    /// </summary>
    Task PublishAsync<TEvent>(TEvent @event, string exchange, CancellationToken ct = default)
        where TEvent : IntegrationEvent;
}

/// <summary>
/// Publisher поверх RabbitMQ.Client 7.x (повністю асинхронний: IChannel,
/// BasicPublishAsync). З'єднання — одне на застосунок (singleton), канал
/// створюється на операцію.
/// </summary>
public sealed class EventPublisher : IEventPublisher, IAsyncDisposable
{
    /// <summary>ActivitySource платформи — додано в AddSource ServiceDefaults.</summary>
    public static readonly ActivitySource ActivitySource = new("Platform.Messaging");

    private static readonly TextMapPropagator Propagator = Propagators.DefaultTextMapPropagator;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly IConnection _connection;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly ILogger<EventPublisher> _logger;

    public EventPublisher(
        IConnection connection,
        IHttpContextAccessor httpContextAccessor,
        ILogger<EventPublisher> logger)
    {
        _connection = connection;
        _httpContextAccessor = httpContextAccessor;
        _logger = logger;
    }

    public async Task PublishAsync<TEvent>(TEvent @event, string exchange, CancellationToken ct = default)
        where TEvent : IntegrationEvent
    {
        var correlationId = string.IsNullOrWhiteSpace(@event.CorrelationId)
            ? _httpContextAccessor.HttpContext?.Items[CorrelationIdMiddleware.HeaderName] as string ?? "(немає)"
            : @event.CorrelationId;

        using var activity = ActivitySource.StartActivity(
            $"publish {@event.RoutingKey}", ActivityKind.Producer);

        activity?.SetTag("messaging.system", "rabbitmq");
        activity?.SetTag("messaging.destination", exchange);
        activity?.SetTag("messaging.rabbitmq.routing_key", @event.RoutingKey);
        activity?.SetTag("messaging.message_id", @event.EventId);

        await using var channel = await _connection.CreateChannelAsync(cancellationToken: ct);

        var headers = new Dictionary<string, object?>
        {
            [MessagingTopology.CorrelationIdHeader] = correlationId,
            ["x-event-type"] = typeof(TEvent).Name,
            ["x-schema-version"] = @event.SchemaVersion
        };

        // Контекст трасування в стандартному форматі W3C: без нього обробка в
        // іншому сервісі виглядала б у Dashboard окремим, ні з чим не
        // пов'язаним trace.
        Propagator.Inject(
            new PropagationContext(activity?.Context ?? default, Baggage.Current),
            headers,
            (dict, key, value) => dict[key] = value);

        var properties = new BasicProperties
        {
            MessageId = @event.EventId.ToString(),
            CorrelationId = correlationId,
            Type = typeof(TEvent).Name,
            ContentType = "application/json",
            DeliveryMode = DeliveryModes.Persistent,      // повідомлення переживає перезапуск брокера
            Timestamp = new AmqpTimestamp(DateTimeOffset.UtcNow.ToUnixTimeSeconds()),
            Headers = headers
        };

        var body = JsonSerializer.SerializeToUtf8Bytes(@event, @event.GetType(), JsonOptions);

        await channel.BasicPublishAsync(
            exchange: exchange,
            routingKey: @event.RoutingKey,
            mandatory: false,
            basicProperties: properties,
            body: body,
            cancellationToken: ct);

        _logger.LogInformation(
            "Опубліковано {EventType} {EventId} у {Exchange} з ключем {RoutingKey}",
            typeof(TEvent).Name, @event.EventId, exchange, @event.RoutingKey);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;   // з'єднанням керує DI
}
