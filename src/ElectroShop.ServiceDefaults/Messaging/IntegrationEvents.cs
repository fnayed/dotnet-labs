namespace ElectroShop.ServiceDefaults.Messaging;

/// <summary>
/// Базова інтеграційна подія — НЕЗМІННИЙ самодостатній запис про бізнес-факт,
/// що вже стався. Містить усе потрібне споживачам, щоб не звертатися назад до
/// сервісу-видавця.
///
///   EventId       — ключ ідемпотентності (та сама подія може прийти двічі);
///   CorrelationId — наскрізний ідентифікатор звернення (Лаб. 05);
///   OccurredAt    — час факту, за ним споживач відкидає застарілі події;
///   SchemaVersion — версія схеми: нові поля додаються, наявні не
///                   перейменовуються й не видаляються.
/// </summary>
public abstract record IntegrationEvent
{
    public Guid EventId { get; init; } = Guid.NewGuid();
    public DateTime OccurredAt { get; init; } = DateTime.UtcNow;
    public string CorrelationId { get; init; } = "";
    public int SchemaVersion { get; init; } = 1;

    /// <summary>Routing key, за яким exchange розподіляє подію по чергах.</summary>
    public abstract string RoutingKey { get; }
}

/// <summary>Ціну товару змінено — Замовлення оновлюють локальну копію довідника.</summary>
public sealed record ProductPriceChangedIntegrationEvent : IntegrationEvent
{
    public long ProductId { get; init; }
    public string Sku { get; init; } = "";
    public decimal OldPrice { get; init; }
    public decimal NewPrice { get; init; }

    public override string RoutingKey => "product.price_changed";
}

/// <summary>Товар перейменовано — Відгуки оновлюють денормалізований productName.</summary>
public sealed record ProductRenamedIntegrationEvent : IntegrationEvent
{
    public long ProductId { get; init; }
    public string OldName { get; init; } = "";
    public string NewName { get; init; } = "";

    public override string RoutingKey => "product.renamed";
}

/// <summary>Товар створено або оновлено цілком — повний знімок для реплік.</summary>
public sealed record ProductChangedIntegrationEvent : IntegrationEvent
{
    public long ProductId { get; init; }
    public string Sku { get; init; } = "";
    public string Name { get; init; } = "";
    public string? BrandName { get; init; }
    public decimal Price { get; init; }
    public bool IsActive { get; init; }

    public override string RoutingKey => "product.changed";
}

/// <summary>Статус замовлення змінено — приклад події з іншого контексту.</summary>
public sealed record OrderStatusChangedIntegrationEvent : IntegrationEvent
{
    public long OrderId { get; init; }
    public string FromStatus { get; init; } = "";
    public string ToStatus { get; init; } = "";

    public override string RoutingKey => "order.status_changed";
}
