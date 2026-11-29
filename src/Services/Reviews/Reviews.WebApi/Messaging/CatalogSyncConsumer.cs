using System.Text.Json;
using ElectroShop.ServiceDefaults.Messaging;
using MongoDB.Driver;
using RabbitMQ.Client;
using Reviews.Domain.Entities;
using Reviews.Infrastructure.Persistence;

namespace Reviews.WebApi.Messaging;

/// <summary>
/// Лаб. 08: оновлює денормалізоване поле productName в УСІХ відгуках про товар
/// за подією від Каталогу (політика дублювання з Лаб. 01, рядок 9).
///
/// Це не синхронізація баз, а оновлення копії для читання: джерелом істини
/// лишається сервіс-власник — Каталог.
/// </summary>
public sealed class CatalogSyncConsumer : EventConsumerBase
{
    public CatalogSyncConsumer(
        IConnection connection,
        IServiceScopeFactory scopeFactory,
        ILogger<CatalogSyncConsumer> logger)
        : base(connection, scopeFactory, logger)
    {
        Logger = logger;
    }

    private ILogger<CatalogSyncConsumer> Logger { get; }

    protected override string QueueName => MessagingTopology.ReviewsCatalogSyncQueue;
    protected override string ExchangeName => MessagingTopology.CatalogExchange;
    protected override string[] RoutingKeys => ["product.renamed", "product.changed"];

    protected override async Task HandleAsync(
        string eventType, string payload, IServiceProvider scopedServices, CancellationToken ct)
    {
        var context = scopedServices.GetRequiredService<MongoDbContext>();
        var processed = scopedServices.GetRequiredService<IProcessedEventStore>();

        (long ProductId, string NewName, Guid EventId)? change = eventType switch
        {
            nameof(ProductRenamedIntegrationEvent) =>
                Map(JsonSerializer.Deserialize<ProductRenamedIntegrationEvent>(payload, JsonOptions)),

            nameof(ProductChangedIntegrationEvent) =>
                Map(JsonSerializer.Deserialize<ProductChangedIntegrationEvent>(payload, JsonOptions)),

            _ => null
        };

        if (change is null)
        {
            Logger.LogDebug("Подія {EventType} цим сервісом не обробляється", eventType);
            return;
        }

        var (productId, newName, eventId) = change.Value;

        // Ідемпотентність за EventId.
        if (!await processed.TryAddAsync(eventId, eventType, ct))
        {
            Logger.LogInformation("Подію {EventId} вже оброблено — пропускаємо", eventId);
            return;
        }

        var filter = Builders<Review>.Filter.Eq(r => r.Product.ProductId, productId);
        var update = Builders<Review>.Update.Set("product.productName", newName);

        var result = await context.Reviews.UpdateManyAsync(filter, update, cancellationToken: ct);

        Logger.LogInformation(
            "Назву товару {ProductId} оновлено у {Count} відгуках: «{NewName}»",
            productId, result.ModifiedCount, newName);
    }

    private static (long, string, Guid)? Map(ProductRenamedIntegrationEvent? e)
        => e is null ? null : (e.ProductId, e.NewName, e.EventId);

    private static (long, string, Guid)? Map(ProductChangedIntegrationEvent? e)
        => e is null ? null : (e.ProductId, e.Name, e.EventId);
}
