# ЛР №06 — gRPC та кешування в мікросервісній платформі

Платформа з [Лаб. 05](../../tree/lab-05) розширена двома можливостями:
**кешуванням** (L1 у пам'яті + L2 у Redis) і **gRPC** — мікросервіси отримали
`.proto`-контракти, а Aggregator перейшов з HTTP на gRPC.

## Що додано поверх Лаб. 05

| Елемент | Де |
|---|---|
| Redis у оркестрації | `src/ElectroShop.AppHost/Program.cs` — `AddRedis` + `WithDataVolume` |
| L1 + L2 кеш і метрики | `src/ElectroShop.ServiceDefaults/Caching/` |
| Серверний gRPC-interceptor | `src/ElectroShop.ServiceDefaults/Grpc/GrpcLoggingInterceptor.cs` |
| `.proto`-контракти | `Protos/catalog.proto`, `orders.proto`, `reviews.proto` у кожному сервісі |
| gRPC-сервіси | `Grpc/CatalogGrpcService.cs`, `OrdersGrpcService.cs`, `ReviewsGrpcService.cs` |
| Кеш-декоратор каталогу | `Services/Catalog/.../Infrastructure/CachedProductService.cs` |
| Aggregator на gRPC | `src/ElectroShop.Aggregator/Program.cs` + `Protos/` з `GrpcServices="Client"` |

## Інфраструктура

```csharp
// AppHost
var redis = builder.AddRedis("redis", port: 6379)
                   .WithDataVolume("electroshop-redis-data")
                   .WithLifetime(ContainerLifetime.Persistent);
// кожен сервіс і Aggregator: .WithReference(redis).WaitFor(redis)
```

Aspire передає рядок підключення як `ConnectionStrings:redis` — прописувати
адресу в `appsettings` не потрібно; ім'я ресурсу збігається з іменем у
`builder.AddRedisDistributedCache("redis")`.

`.proto`-файли підключені елементом `Protobuf`: у сервісах —
`GrpcServices="Server"`, в Aggregator — той самий файл із `GrpcServices="Client"`.
Endpoint Kestrel працює в режимі `Http1AndHttp2`, тож сервіс одночасно віддає
REST (через Gateway) і gRPC.

## Кешування

### L1 — IMemoryCache

```csharp
builder.Services.AddMemoryCache(options =>
{
    options.SizeLimit = 10_000;              // обмеження розміру
    options.CompactionPercentage = 0.25;     // скільки витісняти при переповненні
    options.ExpirationScanFrequency = TimeSpan.FromSeconds(30);
});
```

Кожен запис має `Size = 1`, `AbsoluteExpirationRelativeToNow` і
`SlidingExpiration` — політики витіснення задані явно.

### L2 — Redis через Aspire-інтеграцію

`builder.AddRedisDistributedCache("redis")` реєструє `IDistributedCache`;
інтеграція сама додає повторні спроби, health check і трасування Redis.
DTO серіалізуються через `System.Text.Json`, ключі мають префікси
(`catalog:`, `aggregator:`) для ізоляції сервісів.

### Дворівневий кеш (`ITwoLevelCache`)

```
GET → L1 (пам'ять) → L2 (Redis) → БД
                   ↖ заповнення на зворотному шляху ↙
```

* TTL рівня **L1 коротший** за TTL рівня L2 (60 с проти 10 хв) — інакше
  застарілі дані в пам'яті пережили б оновлення в Redis.
* Недоступність Redis **не валить сервіс**: помилка логується, запит іде в базу.
* Альтернатива — готовий `HybridCache`
  (`Microsoft.Extensions.Caching.Hybrid`); тут схема реалізована вручну, щоб
  був видний механізм.

### Cache-aside та інвалідація

`CachedProductService` — декоратор над `IProductService` з Лаб. 03
(бізнес-логіка не змінювалася):

| Операція | Поведінка |
|---|---|
| `GetByIdAsync` | ключ `catalog:product:{id}`, L1 60 с / L2 10 хв |
| `GetListAsync` | ключ із усіх параметрів запиту, L1 30 с / L2 2 хв |
| `Create/Update/RemoveStock/AddStock/AssignCategory/Delete` | **синхронна** інвалідація картки й пов'язаних списків із логуванням причини |

## gRPC

Кожен gRPC-сервіс — тонкий адаптер над тією самою бізнес-логікою, що й
REST-контролер, тому кешування працює для обох протоколів без дублювання коду.
Доменні винятки перетворюються на `RpcException` з коректним статусом:

| Виняток | gRPC-статус |
|---|---|
| `EntityNotFoundException` / `NotFoundException` | `NotFound` |
| `DomainValidationException`, некоректний `Id` | `InvalidArgument` |
| `DomainException` / `BusinessConflictException` | `FailedPrecondition` |
| решта | `Internal` (через interceptor) |

`ServerCallContext.CancellationToken` передається наскрізь у BLL і DAL.

## Aggregator на gRPC

```csharp
builder.Services.AddGrpcClient<CatalogService.CatalogServiceClient>(o =>
    o.Address = new Uri("http://catalog-api"));     // service discovery
```

* Клієнти створюються тією самою фабрикою, що й `HttpClient`, тому налаштування
  зі ServiceDefaults діють і для них: service discovery, resilience, а
  `CorrelationIdHandler` додає `X-Correlation-Id` у метадані gRPC-викликів.
* Канал HTTP/2 перевикористовується: кілька паралельних викликів
  мультиплексуються одним з'єднанням.
* `Task.WhenAll` для незалежних викликів; `CancellationToken` — у кожному.
* Часткові відмови: `SafeAsync` ловить `RpcException` і повертає `null`,
  відповідь містить доступні дані й `warnings` замість 500.
* Повна відповідь кешується в Redis (`aggregator:order:{id}:full`, TTL 30 с);
  **часткові відповіді не кешуються** — інакше тимчасова відмова «застигла» б у кеші.

## Обсервабіліті

* **Трасування**: клієнтські gRPC-виклики фіксує `AddHttpClientInstrumentation`,
  серверні — `AddAspNetCoreInstrumentation` (атрибути `rpc.service`,
  `rpc.method`); spans клієнта й сервера утворюють пару батько–нащадок у межах
  одного trace.
* **Логування**: `GrpcLoggingInterceptor` пише метод, peer, статус і тривалість;
  операції кешу логуються як `Cache HIT L1/L2`, `Cache MISS`, `Cache INVALIDATE`.
* **Метрики** (`Meter` `ElectroShop.Caching`, додано в `AddMeter` ServiceDefaults):
  `cache.hits` з тегом `level` (L1/L2), `cache.misses`, `cache.invalidations`,
  гістограма `cache.duration`.

## Запуск

```bash
dotnet user-secrets --project src/ElectroShop.AppHost set "Parameters:sql-password" "Str0ng!Passw0rd"
dotnet run --project src/ElectroShop.AppHost
```

У Dashboard має з'явитися ресурс **redis** у статусі Running поряд із `sql`,
`mongo`, трьома сервісами, `aggregator` і `gateway`.

## Перевірка

```bash
# двічі поспіль той самий товар: у trace другого запиту немає SQL-span
curl -s http://localhost:5000/api/products/1 > /dev/null
curl -s http://localhost:5000/api/products/1 > /dev/null

# зміна інвалідує кеш — наступний GET повертає оновлені дані
curl -i -X PUT http://localhost:5000/api/products/1 \
  -H "Content-Type: application/json" -d '{"name":"Ноутбук X15 (оновлено)","price":41999}'
curl -s http://localhost:5000/api/products/1

# агрегувальний запит тепер іде по gRPC
curl -i http://localhost:5000/api/order-card/1
```

| Перевірка | Де дивитися | Очікувано |
|---|---|---|
| повторне читання не йде в БД | Traces, другий запит | немає SQL-span, у логах `Cache HIT` |
| інвалідація | лог після PUT | `Cache INVALIDATE: catalog:product:1`, наступний GET свіжий |
| Redis зупинено | Dashboard → зупинити `redis` | сервіс відповідає повільніше, але не падає |
| gRPC-spans | Traces агрегувального запиту | client/server spans із `rpc.method`, паралельні `catalog-api` і `reviews-api` |
| NotFound | `grpcurl`/клієнт для неіснуючого Id | статус `NotFound`, не `Unknown/Internal` |
| метрики | Metrics | `cache.hits` (теги L1/L2), `cache.misses` |
| CorrelationId | Structured logs | один `CorrelationId` у Gateway, Aggregator і сервісах |
| HTTP проти gRPC | тривалість `/api/order-card/1` у Лаб. 05 і тут | gRPC-варіант швидший (один канал HTTP/2, бінарний формат) |

## Контрольні питання

**1. Переваги gRPC над REST і навіщо HTTP/2?**
Бінарний Protobuf компактніший і швидший за JSON, контракт типобезпечний і
генерується з `.proto`. HTTP/2 дає мультиплексування: кілька паралельних
викликів ідуть одним постійним з'єднанням без черги, плюс стиснення заголовків
і двонаправлений streaming.

**2. Коли локальний кеш, а коли розподілений?**
Локальний (L1) — найшвидший, без мережі, але живе в одному процесі й у кожної
репліки свій. Розподілений (L2) — спільний для всіх реплік і переживає
перезапуск, але коштує мережевого виклику та серіалізації. Локальний — для
«гарячих» даних з коротким TTL, розподілений — для справді спільних.

**3. Як працює дворівневий кеш і чому L1 коротший за L2?**
Читання йде L1 → L2 → БД, а рівні заповнюються на зворотному шляху. Якщо TTL
L1 був би довшим, оновлення в Redis (зроблене іншою реплікою) не було б видно
цьому екземпляру до кінця життя запису в пам'яті — користувач бачив би
застарілі дані.

**4. Що таке cache-aside і як інвалідувати при записі?**
Застосунок сам керує кешем: читає з кешу, при промаху йде в БД і кладе
значення назад. При записі зіпсовані ключі видаляються **синхронно** з
операцією (а не фоном), інакше наступний клієнт прочитає старе значення.
Ключі мають передбачувану схему, щоб їх можна було видаляти групами.

**5. Як Protobuf забезпечує сумісність і чому не можна міняти номери полів?**
У бінарному форматі передаються номери полів, а не імена. Старий клієнт просто
пропускає невідомі номери, тому додавання нових полів безпечне. Якщо номер
перепризначити, старий клієнт прочитає чуже значення як своє поле — дані
«попливуть» без жодної помилки.

**6. Як Task.WhenAll пришвидшує виклики?**
Запити до каталогу й відгуків не залежать один від одного, тому запускаються
одночасно й чекають разом: загальний час ≈ час найповільнішого, а не сума.
`Task.WaitAll` і `.Result` блокують потік пулу й погіршують масштабованість.

**7. Як CorrelationId потрапляє в метадані gRPC без окремого коду?**
gRPC-клієнти створюються тією самою фабрикою `HttpClient`, тому на них діє
`CorrelationIdHandler` зі ServiceDefaults: він додає заголовок у вихідний
HTTP/2-запит, а для gRPC заголовки HTTP і є метаданими виклику.

**8. Як OpenTelemetry зв'язує spans клієнта й сервера?**
Клієнтська інструментація створює span і кладе `traceparent` у заголовки
виклику; серверна читає його й робить свій span нащадком. Так в одному trace
видно весь ланцюжок Gateway → Aggregator → сервіс → база.

**9. Як обрати TTL?**
Від швидкості зміни даних і припустимого відставання: довідники (категорії,
бренди) — десятки хвилин; картки товарів — хвилини; агреговані відповіді —
десятки секунд; персональні дані — короткий TTL або взагалі без кешу.

**10. Чому не кешувати часткову агреговану відповідь?**
Вона відображає тимчасову відмову сервісу. Поклавши її в кеш, ми роздавали б
«обрізані» дані всім клієнтам ще й після відновлення сервісу — відмова
пережила б саму себе.

## Примітки

* Агрегований кеш має **коротший** TTL, ніж кеші окремих сервісів, — інакше
  агрегована відповідь виглядала б «свіжішою», ніж дані, з яких її зібрано.
* `MediatR` 12.x і `AutoMapper` 14.x узяті свідомо: версії 13+/15+ потребують
  безкоштовного Community-ключа.
