# ЛР №05 — Мікросервісна платформа на .NET Aspire, OpenTelemetry і Serilog

Сервіси з [Лаб. 02](../../tree/lab-02), [Лаб. 03](../../tree/lab-03) і
[Лаб. 04](../../tree/lab-04) інтегровані в єдину платформу: AppHost оркеструє всі
компоненти, ServiceDefaults дає однакове логування й трасування, Gateway на YARP
— єдина точка входу, Aggregator збирає дані з трьох сервісів паралельно.

## Структура рішення

```
ElectroShop.Platform.sln
src/
  ElectroShop.AppHost/          оркестрація (контейнери БД, сервіси, порядок запуску)
  ElectroShop.ServiceDefaults/  Serilog, OpenTelemetry, CorrelationId, health checks,
                                service discovery, resilience
  ElectroShop.Gateway/          YARP — маршрутизація, CorrelationId, логування трафіку
  ElectroShop.Aggregator/       typed HttpClients, Task.WhenAll, часткові відмови
  Services/
    Orders/    ElectroShop.Ordering.{Domain,Dal,Bll,Api}   — Лаб. 02 (SQL + Dapper)
    Catalog/   ElectroShop.Catalog.{Domain,Dal,Bll,Api}    — Лаб. 03 (SQL + EF Core)
    Reviews/   Reviews.{Domain,Application,Infrastructure,WebApi} — Лаб. 04 (MongoDB)
```

| Проєкт | Посилається на |
|---|---|
| `AppHost` | **усі** сервіси, Gateway, Aggregator |
| `Gateway`, `Aggregator`, кожен сервіс | лише `ServiceDefaults` |
| будь-хто | **ніхто не посилається на AppHost** |

## AppHost — оркестрація

```csharp
var sqlPassword = builder.AddParameter("sql-password", secret: true);   // не у відкритому коді

var sql   = builder.AddSqlServer("sql", password: sqlPassword, port: 11433)
                   .WithDataVolume("electroshop-sql-data");             // постійне сховище
var mongo = builder.AddMongoDB("mongo", port: 27017)
                   .WithDataVolume("electroshop-mongo-data");

var ordersDb  = sql.AddDatabase("OrderingDb", "ElectroShop_Ordering");
var catalogDb = sql.AddDatabase("CatalogDb",  "ElectroShop_Catalog");
var reviewsDb = mongo.AddDatabase("ReviewsDb", "electroshop_reviews");
```

Імена баз **збігаються з іменами рядків підключення**, які сервіси вже читають
(`ConnectionStrings:OrderingDb`, `:CatalogDb`, `:ReviewsDb`), тому бізнес-код
змінювати не довелося.

Порядок запуску задано ланцюжками `WaitFor`:
**БД → сервіси → Aggregator → Gateway**; Gateway має фіксований порт **5000**.

Пароль SQL Server задається секретом AppHost:

```bash
dotnet user-secrets --project src/ElectroShop.AppHost set "Parameters:sql-password" "Str0ng!Passw0rd"
```

## ServiceDefaults — спільні налаштування

* **Serilog** — основний провайдер логування: `CompactJsonFormatter`, enrich
  `FromLogContext`, `MachineName`, `ThreadId`, `ServiceName`, `Environment`;
  рівень Debug у Development і Information у Production; шумні логи
  інфраструктури приглушені.
  Записи передаються **й стандартним провайдерам**, серед яких провайдер
  OpenTelemetry — інакше вкладка **Structured logs** у Dashboard була б
  порожньою (вона отримує логи по OTLP, а не з консолі).
* **CorrelationId** — `CorrelationIdMiddleware` бере `X-Correlation-Id` із
  запиту або генерує новий GUID, кладе його в `LogContext` і повертає в
  заголовку відповіді; `CorrelationIdHandler` (DelegatingHandler) додає той
  самий ідентифікатор у вихідні HTTP-виклики. Підключений до всіх `HttpClient`.
* **OpenTelemetry** — інструментація ASP.NET Core, HttpClient, **SqlClient**
  (покриває і Dapper з Лаб. 02, і EF Core з Лаб. 03) і **MongoDB**
  (`MongoDB.Driver.Core.Extensions.DiagnosticSources` + `AddSource`), власні
  `ActivitySource`, експорт через `UseOtlpExporter()` — адресу задає Aspire.
* **Health checks** (`/health`, `/alive`), **service discovery** і
  `AddStandardResilienceHandler()` для всіх HttpClient.

Інтеграція наявного сервісу — дві строки:

```csharp
builder.AddServiceDefaults();   // на початку конфігурації
...
app.UseServiceDefaults();       // CorrelationId + лог запитів
app.MapDefaultEndpoints();      // /health і /alive
```

У сервісах з Лаб. 02–04 змінено **лише `Program.cs` і `.csproj`** — бізнес-логіки
diff не торкається. Виняток: у Reviews додано читання
`ConnectionStrings:ReviewsDb` (пріоритет над `appsettings`) і підписку драйвера
MongoDB на трасування.

## Gateway (YARP)

Маршрути описано в `appsettings.json` логічними іменами сервісів, адреси
підставляє service discovery (`AddServiceDiscoveryDestinationResolver`).

| Маршрут | Кластер | Order |
|---|---|---|
| `/api/aggregate/{**catch-all}`, `/api/order-card/{**catch-all}` | `aggregator` | 1 |
| `/api/orders/**`, `/api/customers/**` | `orders-api` | 10 |
| `/api/products/**`, `/api/categories/**` | `catalog-api` | 10 |
| `/api/reviews/**` | `reviews-api` | 10 |

Специфічніші маршрути мають вищий пріоритет (менший `Order`). Кластери мають
`LoadBalancingPolicy: RoundRobin`, таймаут `ActivityTimeout` і метадані
(`Owner`, `Version`).

`CorrelationIdMiddleware` реєструється **до** `MapReverseProxy` — YARP копіює
заголовок у проксований запит. Власний middleware логує рішення про
маршрутизацію: метод, шлях, `RouteId`, `ClusterId`, адресу призначення, статус,
тривалість і IP клієнта.

## Aggregator

Typed HttpClients (`OrdersClient`, `CatalogClient`, `ReviewsClient`) з адресами
`http+https://orders-api` тощо. Ендпоінт `GET /api/order-card/{orderId}`:

1. читає замовлення (без нього агрегувати нічого);
2. **паралельно** через `Task.WhenAll` опитує `catalog-api` і `reviews-api`;
3. якщо сервіс недоступний — повертає доступні дані й додає текст у `Warnings`,
   а не 500;
4. `CancellationToken` передається в усі виклики; `.Result` і `Task.WaitAll`
   не використовуються.

Композитний DTO (`OrderCardDto`) містить `order`, `products`, `reviews`,
`warnings` і `diagnostics` з тривалістю кожного виклику — видно, що каталог і
відгуки опитуються одночасно.

## Запуск

```bash
# Docker Desktop має бути запущений (у ньому піднімуться SQL Server і MongoDB)
dotnet user-secrets --project src/ElectroShop.AppHost set "Parameters:sql-password" "Str0ng!Passw0rd"

dotnet run --project src/ElectroShop.AppHost
```

Aspire Dashboard відкриється автоматично; усі ресурси (`sql`, `mongo`,
`orders-api`, `catalog-api`, `reviews-api`, `aggregator`, `gateway`) мають бути
в статусі **Running**.

Бази з Лаб. 01: Catalog і Reviews наповнюються самі (міграції + сідінг),
для Orders виконайте скрипти з гілки `lab-01` проти контейнера
(`localhost,11433`, користувач `sa`).

## Перевірка

```bash
# усі запити — через Gateway (порт 5000)
curl -i http://localhost:5000/api/orders/1          # → orders-api
curl -i http://localhost:5000/api/products/1        # → catalog-api
curl -i http://localhost:5000/api/reviews           # → reviews-api
curl -i http://localhost:5000/api/order-card/1      # → aggregator → три сервіси

# у кожній відповіді є заголовок X-Correlation-Id
curl -s -D - -o /dev/null http://localhost:5000/api/orders/1 | grep -i correlation

# власний CorrelationId зберігається наскрізно
curl -i -H "X-Correlation-Id: my-trace-001" http://localhost:5000/api/order-card/1
```

| Перевірка | Де дивитися | Очікувано |
|---|---|---|
| усі ресурси піднялися | Dashboard → Resources | статус Running |
| один запит через усі сервіси | Dashboard → Traces | ієрархія Gateway → Aggregator → сервіси → БД, spans SQL і MongoDB |
| паралельність | той самий trace | spans `catalog-api` і `reviews-api` перекриваються в часі |
| наскрізні логи | Dashboard → Structured logs, фільтр за `CorrelationId` | записи Gateway, Aggregator і трьох сервісів |
| властивості логів | будь-який запис | `ServiceName`, `Environment`, `MachineName`, `TraceId`, `SpanId`, `CorrelationId` |
| часткова відмова | зупинити `reviews-api` в Dashboard і викликати `/api/order-card/1` | 200 з `order` і `products`, у `warnings` — повідомлення про відгуки |
| Gateway не просто проксі | порівняти прямий виклик сервісу й через Gateway | через Gateway додається `X-Correlation-Id` і запис про маршрутизацію |

## Примітки

* Aspire призначає порти сервісам сам; фіксований лише Gateway (5000) —
  щоб клієнтські запити мали стабільну адресу.
* `WithReference()` передає сервісу адресу або рядок підключення ресурсу,
  `WaitFor()` відкладає старт до готовності ресурсу — потрібні обидва.
* CorrelationId (бізнес-ідентифікатор звернення) і TraceId (технічний
  ідентифікатор OpenTelemetry) співіснують: перший зручний для підтримки,
  другий — для аналізу продуктивності.
* Відповіді на контрольні питання — [docs/control-questions-lab05.md](docs/control-questions-lab05.md).
