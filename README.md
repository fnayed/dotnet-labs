# ЛР №08 — Асинхронна подієва архітектура з RabbitMQ

Платформа з [Лаб. 05](../../tree/lab-05)–[07](../../tree/lab-07) доповнена
асинхронною комунікацією: Каталог публікує події про зміни товару, а
Замовлення і Відгуки оновлюють свої копії даних. Це реалізація політики
дублювання з [Лаб. 01](../../tree/lab-01) — рядки «копія для читання,
оновлюється подіями».

## Що додано

| Елемент | Файл |
|---|---|
| RabbitMQ в оркестрації | `src/ElectroShop.AppHost/Program.cs` — `AddRabbitMQ` + `WithManagementPlugin` |
| Domain events | `src/ElectroShop.ServiceDefaults/Messaging/IntegrationEvents.cs` |
| Топологія (exchanges, queues, DLX) | `.../Messaging/MessagingTopology.cs` |
| Publisher | `.../Messaging/EventPublisher.cs` |
| Базовий consumer | `.../Messaging/EventConsumerBase.cs` |
| Публікація з Каталогу | `src/Services/Catalog/.../Infrastructure/PublishingProductService.cs` |
| Споживач у Замовленнях | `src/Services/Orders/.../Messaging/CatalogSyncConsumer.cs` |
| Споживач у Відгуках | `src/Services/Reviews/.../Messaging/CatalogSyncConsumer.cs` |
| Ідемпотентність | `ProcessedEventStore.cs` (SQL) і `MongoProcessedEventStore.cs` |
| Таблиця журналу подій | `db/02-processed-events.sql` |

## Топологія

```
catalog.events (topic) ──┬── orders.catalog-sync    (product.*)
                         └── reviews.catalog-sync   (product.renamed, product.changed)

platform.dlx (direct) ──── orders.catalog-sync.dlq
                      └─── reviews.catalog-sync.dlq
```

* Черги **durable**, повідомлення **persistent** — переживають перезапуск брокера.
* Кожна черга має `x-dead-letter-exchange`: відхилені повідомлення
  (`BasicNack(requeue: false)`) RabbitMQ сам переносить у DLQ.
* Топологія оголошується в коді під час старту; повторне оголошення тієї самої
  черги безпечне. Міняти параметри створеної черги через Management UI не можна —
  наступний старт впаде на конфлікті.

Клієнт — **RabbitMQ.Client 7.x** (повністю асинхронний: `IChannel`,
`BasicPublishAsync`, `BasicConsumeAsync`, `BasicAckAsync`). `IConnection` —
один на застосунок (singleton, реєструє `builder.AddRabbitMQClient("messaging")`),
канали створюються на операцію.

## Події

Усі події — незмінні `record`-и з `EventId`, `CorrelationId`, `OccurredAt`
і `SchemaVersion`:

| Подія | Routing key | Хто споживає | Що робить |
|---|---|---|---|
| `ProductPriceChangedIntegrationEvent` | `product.price_changed` | Замовлення | оновлює `Price` у `ord.CatalogProductsReplica` |
| `ProductRenamedIntegrationEvent` | `product.renamed` | Замовлення, Відгуки | оновлює назву в репліці та `productName` в усіх відгуках |
| `ProductChangedIntegrationEvent` | `product.changed` | Замовлення, Відгуки | повний знімок товару (створення/видалення) |
| `OrderStatusChangedIntegrationEvent` | `order.status_changed` | — | приклад події іншого контексту |

**Ціни в уже оформлених замовленнях (`OrderItems.UnitPrice`) не змінюються** —
за політикою з Лаб. 01 це знімок на момент покупки.

## Публікація

```csharp
await _inner.UpdateAsync(id, dto, ct);        // 1) зміни збережено в БД
await _publisher.PublishAsync(new ProductPriceChangedIntegrationEvent { … });  // 2) лише тоді — подія
```

Якщо процес упаде між кроками, зміна збережеться, а подія загубиться. Повну
гарантію дає **Transactional Outbox** (подія пишеться в ту саму БД в одній
транзакції, окремий процес її публікує) — у цій роботі не реалізовано,
обмеження задокументовано свідомо.

Формат — JSON (System.Text.Json, camelCase), метадані в заголовках:
`MessageId = EventId`, `x-event-type`, `x-schema-version`, `x-correlation-id`,
`traceparent`.

## Споживання

`EventConsumerBase` — `BackgroundService` із `prefetchCount: 10`,
`AsyncEventingBasicConsumer` і `autoAck: false`:

| Результат | Дія |
|---|---|
| успіх | `BasicAckAsync` |
| `JsonException` (пошкоджені дані) | `BasicNackAsync(requeue: false)` → DLQ одразу |
| тимчасовий збій (БД недоступна) | повторна публікація зі збільшеним `x-retry-count`, оригінал — ack |
| вичерпано 3 спроби | `BasicNackAsync(requeue: false)` → DLQ |

Лічильник спроб не можна змінити в уже надісланому повідомленні, тому
`requeue: true` не підходить — повідомлення повернулося б без змін і крутилося
нескінченно.

### Ідемпотентність

`EventId` записується в журнал оброблених подій:
`ord.ProcessedEvents` (PRIMARY KEY → помилка 2627 = «вже оброблено») і
колекція `processedEvents` у MongoDB (duplicate key 11000, TTL 30 днів).
Порядок out-of-order враховує `SourceVersion = OccurredAt.Ticks`: подія,
що прийшла пізніше, але зі старішою позначкою часу, не перезаписує новіші дані.

## Трасування через брокер

Publisher кладе `traceparent` (W3C) у заголовки через
`Propagators.DefaultTextMapPropagator`, consumer витягує контекст і створює
`Activity` типу `Consumer` як нащадка. `ActivitySource "Platform.Messaging"`
додано в `AddSource` ServiceDefaults. Без цього асинхронна обробка виглядала б
у Dashboard окремим, ні з чим не пов'язаним trace.

У вкладці Traces один trace містить:
`HTTP PUT /api/products/1` → `publish product.price_changed` →
`consume product.price_changed` (orders-api, reviews-api) → SQL / MongoDB.

## Запуск

```bash
dotnet user-secrets --project src/ElectroShop.AppHost set "Parameters:sql-password" "Str0ng!Passw0rd"
dotnet run --project src/ElectroShop.AppHost

# таблиця журналу подій у базі Замовлень
sqlcmd -S localhost,11433 -U sa -P 'Str0ng!Passw0rd' -C -i db/02-processed-events.sql
```

Management UI RabbitMQ — посилання на ресурс `messaging` у Dashboard (порт 15672).

## Перевірка

```bash
# змінити ціну й назву товару через Gateway
curl -i -X PUT http://localhost:5000/api/products/1 \
  -H "Content-Type: application/json" \
  -d '{"name":"Ноутбук X15 Pro","price":45999}'

# за кілька секунд
sqlcmd -S localhost,11433 -U sa -P 'Str0ng!Passw0rd' -C -d ElectroShop_Ordering \
  -Q "SELECT Id, Name, Price FROM ord.CatalogProductsReplica WHERE Id = 1;
      SELECT ProductId, ProductName, UnitPrice FROM ord.OrderItems WHERE ProductId = 1;"
```

| Перевірка | Очікувано |
|---|---|
| зміна ціни | нова ціна в `ord.CatalogProductsReplica`; `OrderItems.UnitPrice` **не змінився** |
| перейменування | новий `productName` в усіх відгуках про товар |
| дублікат події (той самий `EventId`) | друга обробка пропускається, у логах «Дублікат події» |
| зупинити `orders-api`, змінити кілька цін, запустити знову | усі події обробляються з черги |
| некоректний JSON через Management UI | повідомлення в `orders.catalog-sync.dlq` |
| Traces | один trace: HTTP → publish → consume → БД |

## Контрольні питання

**1. Синхронний gRPC проти асинхронних подій — коли що?**
gRPC доречний, коли відповідь потрібна тут і зараз і викликач не може
продовжити без неї (картка замовлення). Події — коли факт уже стався і
споживачів може бути багато або вони можуть бути тимчасово недоступні
(оновлення копій, нотифікації). Перше створює зв'язність у часі, друге її
розриває ціною відкладеної узгодженості.

**2. Що таке eventual consistency і як події узгоджують копії з Лаб. 01?**
Копії даних розходяться на короткий час і сходяться після обробки події.
Каталог — власник товару; змінивши ціну, він публікує подію, а Замовлення й
Відгуки оновлюють свої read-копії. Протягом секунд репліка «відстає», і це
прийнятно за політикою дублювання.

**3. Чому domain events незмінні й самодостатні?**
Подія описує факт, що вже стався, — змінювати її безглуздо, та й кілька
споживачів читають той самий екземпляр. Самодостатність означає, що в події є
все потрібне для обробки: інакше споживач мусив би синхронно питати видавця,
і асинхронність зникла б.

**4. Як працює publish-subscribe у RabbitMQ?**
Publisher надсилає повідомлення в **exchange** із routing key і нічого не знає
про споживачів. Exchange за **binding**-правилами розкладає копії по **queue**.
Кілька екземплярів одного сервісу читають одну чергу (competing consumers —
повідомлення розподіляються), а різні сервіси мають власні черги й
обробляють подію незалежно.

**5. Що таке ідемпотентність і чому вона обов'язкова?**
Обробник має давати той самий результат при повторній доставці. RabbitMQ
гарантує at-least-once: якщо з'єднання обірвалося після обробки, але до `ack`,
повідомлення прийде знову. Без перевірки `EventId` лічильники подвоїлися б,
а листи надіслалися б двічі.

**6. Як гарантувати, що подія опублікується після збереження й не загубиться?**
Публікувати після `SaveChanges` — необхідно, але недостатньо: процес може
впасти між збереженням і публікацією. Patterns **Transactional Outbox**:
подія пишеться в таблицю тієї самої БД в одній транзакції зі змінами, а
окремий фоновий процес читає таблицю й публікує (так працює `IntegrationEventLogEF`
в eShop).

**7. Що таке Dead Letter Exchange і коли туди потрапляє повідомлення?**
Це exchange, куди RabbitMQ автоматично переносить відхилені повідомлення
(`BasicNack(requeue: false)`, прострочений TTL, перевищена довжина черги).
У нас туди йдуть пошкоджений JSON і повідомлення, що вичерпали 3 спроби.
RabbitMQ додає заголовок `x-death` з історією; DLQ потребує ручного розбору.

**8. Чому для підрахунку повторів повідомлення публікується заново?**
Заголовки вже надісланого повідомлення незмінні: `requeue: true` поверне його
в чергу в тому самому вигляді, і лічильник спроб ніколи не зросте — вийде
нескінченний цикл. Тому ми публікуємо копію зі збільшеним `x-retry-count`,
а оригінал підтверджуємо.

**9. Як контекст трасування передається через брокер?**
Publisher серіалізує `Activity.Context` у заголовок `traceparent` (формат W3C)
пропагатором OpenTelemetry; consumer витягує його з заголовків і створює
`Activity` типу `Consumer` із цим батьківським контекстом. Так spans HTTP-запиту
й асинхронної обробки опиняються в одному trace.

**10. Чим тимчасовий збій відрізняється від постійного?**
Тимчасовий (недоступна БД, таймаут, мережа) зникне сам — має сенс повторити.
Постійний (пошкоджений JSON, несумісна схема, порушення бізнес-правила) від
повтору не зміниться, тому повідомлення одразу йде в DLQ: повтори лише
витрачали б ресурси й затримували решту черги.
