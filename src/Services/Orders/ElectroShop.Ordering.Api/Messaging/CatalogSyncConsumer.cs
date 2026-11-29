using System.Text.Json;
using ElectroShop.Ordering.Dal.Abstractions;
using ElectroShop.ServiceDefaults.Messaging;
using Microsoft.Data.SqlClient;
using RabbitMQ.Client;

namespace ElectroShop.Ordering.Api.Messaging;

/// <summary>
/// Лаб. 08: оновлює локальну копію довідника Каталогу
/// (ord.CatalogProductsReplica) за подіями від сервісу-власника — саме та
/// «копія для читання, що оновлюється подіями» з політики дублювання Лаб. 01.
///
/// Ціни в уже оформлених замовленнях (OrderItems.UnitPrice) при цьому
/// НЕ змінюються: там знімок на момент покупки.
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

    protected override string QueueName => MessagingTopology.OrdersCatalogSyncQueue;
    protected override string ExchangeName => MessagingTopology.CatalogExchange;
    protected override string[] RoutingKeys => ["product.*"];

    protected override async Task HandleAsync(
        string eventType, string payload, IServiceProvider scopedServices, CancellationToken ct)
    {
        var uow = scopedServices.GetRequiredService<IUnitOfWork>();
        var processed = scopedServices.GetRequiredService<IProcessedEventStore>();

        switch (eventType)
        {
            case nameof(ProductPriceChangedIntegrationEvent):
            {
                var e = Deserialize<ProductPriceChangedIntegrationEvent>(payload);

                // Ідемпотентність: та сама подія може прийти повторно
                // (RabbitMQ гарантує at-least-once).
                if (!await processed.TryAddAsync(e.EventId, eventType, ct))
                {
                    Logger.LogInformation("Подію {EventId} вже оброблено — пропускаємо", e.EventId);
                    return;
                }

                await UpdateReplicaPriceAsync(uow, e, ct);

                Logger.LogInformation(
                    "Ціну товару {ProductId} у локальній копії оновлено: {OldPrice} → {NewPrice}",
                    e.ProductId, e.OldPrice, e.NewPrice);
                break;
            }

            case nameof(ProductRenamedIntegrationEvent):
            {
                var e = Deserialize<ProductRenamedIntegrationEvent>(payload);
                if (!await processed.TryAddAsync(e.EventId, eventType, ct)) return;

                await UpdateReplicaNameAsync(uow, e.ProductId, e.NewName, e.OccurredAt, ct);
                break;
            }

            case nameof(ProductChangedIntegrationEvent):
            {
                var e = Deserialize<ProductChangedIntegrationEvent>(payload);
                if (!await processed.TryAddAsync(e.EventId, eventType, ct)) return;

                await UpsertReplicaAsync(uow, e, ct);
                break;
            }

            default:
                Logger.LogDebug("Подія {EventType} цим сервісом не обробляється", eventType);
                break;
        }
    }

    private static TEvent Deserialize<TEvent>(string payload)
        => JsonSerializer.Deserialize<TEvent>(payload, JsonOptions)
           ?? throw new JsonException($"Не вдалося десеріалізувати {typeof(TEvent).Name}");

    /// <summary>
    /// SourceVersion зберігає час останньої застосованої зміни: подія, що
    /// прийшла пізніше, але зі старішим OccurredAt, не перезапише новіші дані
    /// (out-of-order delivery).
    /// </summary>
    private static async Task UpdateReplicaPriceAsync(
        IUnitOfWork uow, ProductPriceChangedIntegrationEvent e, CancellationToken ct)
    {
        var replica = await uow.CatalogProducts.GetByIdAsync(e.ProductId, ct);
        if (replica is null) return;

        var version = e.OccurredAt.Ticks;
        if (replica.SourceVersion > version) return;        // прийшла застаріла подія

        replica.Price = e.NewPrice;
        replica.SourceVersion = version;

        await uow.CatalogProducts.UpdateAsync(replica, ct);
    }

    private static async Task UpdateReplicaNameAsync(
        IUnitOfWork uow, long productId, string newName, DateTime occurredAt, CancellationToken ct)
    {
        var replica = await uow.CatalogProducts.GetByIdAsync(productId, ct);
        if (replica is null) return;

        var version = occurredAt.Ticks;
        if (replica.SourceVersion > version) return;

        replica.Name = newName;
        replica.SourceVersion = version;

        await uow.CatalogProducts.UpdateAsync(replica, ct);
    }

    private static async Task UpsertReplicaAsync(
        IUnitOfWork uow, ProductChangedIntegrationEvent e, CancellationToken ct)
    {
        var replica = await uow.CatalogProducts.GetByIdAsync(e.ProductId, ct);
        var version = e.OccurredAt.Ticks;

        if (replica is null)
        {
            await uow.CatalogProducts.InsertAsync(new Domain.Models.CatalogProduct
            {
                Id = e.ProductId,
                Sku = e.Sku,
                Name = e.Name,
                BrandName = e.BrandName,
                Price = e.Price,
                IsActive = e.IsActive,
                SourceVersion = version
            }, ct);
            return;
        }

        if (replica.SourceVersion > version) return;

        replica.Sku = e.Sku;
        replica.Name = e.Name;
        replica.BrandName = e.BrandName;
        replica.Price = e.Price;
        replica.IsActive = e.IsActive;
        replica.SourceVersion = version;

        await uow.CatalogProducts.UpdateAsync(replica, ct);
    }
}
