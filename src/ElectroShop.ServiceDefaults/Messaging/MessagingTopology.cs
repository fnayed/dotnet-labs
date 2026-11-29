using RabbitMQ.Client;

namespace ElectroShop.ServiceDefaults.Messaging;

/// <summary>
/// Топологія обміну повідомленнями. Оголошується в коді під час старту —
/// повторне оголошення тієї самої черги безпечне (ідемпотентне). Міняти
/// параметри вже створеної черги руками через Management UI не можна:
/// наступний старт впаде на конфлікті.
///
///   catalog.events (topic)  ──┬── orders.catalog-sync   (product.*)
///                             └── reviews.catalog-sync  (product.renamed, product.changed)
///
///   platform.dlx (direct)   ───── {черга}.dlq
/// </summary>
public static class MessagingTopology
{
    public const string CatalogExchange = "catalog.events";
    public const string OrdersExchange = "orders.events";
    public const string DeadLetterExchange = "platform.dlx";

    public const string OrdersCatalogSyncQueue = "orders.catalog-sync";
    public const string ReviewsCatalogSyncQueue = "reviews.catalog-sync";

    public const string RetryCountHeader = "x-retry-count";
    public const string CorrelationIdHeader = "x-correlation-id";
    public const string TraceParentHeader = "traceparent";

    public const int MaxRetryAttempts = 3;

    /// <summary>Оголошує exchange'і, DLX і чергу з прив'язкою до dead letter exchange.</summary>
    public static async Task DeclareAsync(
        IChannel channel,
        string exchange,
        string queue,
        string[] routingKeys,
        CancellationToken ct = default)
    {
        // topic — гнучка маршрутизація за routing key (* — одне слово, # — будь-яка кількість).
        await channel.ExchangeDeclareAsync(exchange, ExchangeType.Topic, durable: true, autoDelete: false,
            cancellationToken: ct);

        await channel.ExchangeDeclareAsync(DeadLetterExchange, ExchangeType.Direct, durable: true, autoDelete: false,
            cancellationToken: ct);

        var dlq = $"{queue}.dlq";

        await channel.QueueDeclareAsync(dlq, durable: true, exclusive: false, autoDelete: false,
            cancellationToken: ct);

        await channel.QueueBindAsync(dlq, DeadLetterExchange, routingKey: dlq, cancellationToken: ct);

        // Основна черга: durable + прив'язка до DLX, куди RabbitMQ сам переносить
        // відхилені (BasicNack з requeue: false) повідомлення.
        await channel.QueueDeclareAsync(
            queue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: new Dictionary<string, object?>
            {
                ["x-dead-letter-exchange"] = DeadLetterExchange,
                ["x-dead-letter-routing-key"] = dlq
            },
            cancellationToken: ct);

        foreach (var routingKey in routingKeys)
            await channel.QueueBindAsync(queue, exchange, routingKey, cancellationToken: ct);
    }
}
