# ЛР №07 — Резильєнтність, метрики та Health Checks

Платформа з [Лаб. 05](../../tree/lab-05)–[06](../../tree/lab-06) доповнена
механізмами надійності й спостережуваності: політики resilience за критичністю
сервісів, власні бізнес-метрики через Meter API та health checks усіх
залежностей із розділенням liveness/readiness.

## Що додано

| Елемент | Файл |
|---|---|
| Політики resilience | `src/ElectroShop.ServiceDefaults/Resilience/ResilienceExtensions.cs` |
| Бізнес-метрики | `src/ElectroShop.ServiceDefaults/Metrics/BusinessMetrics.cs` |
| Liveness / readiness | `src/ElectroShop.ServiceDefaults/HealthChecks/HealthCheckExtensions.cs` |
| Health check залежностей Aggregator | `src/ElectroShop.Aggregator/HealthChecks/AggregatorDependenciesHealthCheck.cs` |
| Декоратор з метриками | `src/Services/Orders/.../Infrastructure/MeteredOrderService.cs` |
| Health probes в оркестрації | `src/ElectroShop.AppHost/Program.cs` — `WithHttpHealthCheck("/health/ready")` |

## Частина 1. Resilience

Standard Resilience Handler (на базі Polly) уже підключений у ServiceDefaults
через `ConfigureHttpClientDefaults`, тому діє і для typed `HttpClient`
(Лаб. 05), і для gRPC-клієнтів (Лаб. 06) — вони створюються тією самою
фабрикою. Додавати `AddStandardResilienceHandler()` вдруге не можна:
обробники нашаровувалися б. Для кастомізації спершу
`RemoveAllResilienceHandlers()`, потім власні налаштування.

### Обґрунтування політик

| Клієнт | Критичність | Retry | Таймаут спроби / загальний | Circuit breaker | Чому так |
|---|---|---|---|---|---|
| `orders-api` | критичний | 4, експонента + jitter | 5 с / 30 с | ratio 0.3, min 10, sampling 20 с, break 10 с | без замовлення картку зібрати неможливо — тиснемо довше |
| `catalog-api` | критичний | 4, експонента + jitter | 5 с / 30 с | ratio 0.3, min 10, sampling 20 с, break 10 с | без товарів відповідь майже порожня |
| `reviews-api` | некритичний | 1 | 2 с / 6 с | ratio 0.7, min 10, sampling 10 с, break 15 с | Aggregator і без відгуків поверне часткову відповідь — краще швидко здатися |

* `MinimumThroughput = 10` замість стандартних 100: на навчальному стенді
  трафіку мало, інакше circuit breaker ніколи не спрацює.
* `SamplingDuration` ≥ 2 × `AttemptTimeout` — інакше застосунок не стартує
  (валідація налаштувань).
* `UseJitter` розмиває затримки, щоб клієнти не повторювали синхронно
  (thundering herd).

### Retry для gRPC

HTTP-обробник **не повторює** gRPC-помилки: gRPC віддає статус у трейлерах
відповіді з HTTP 200, і для HTTP це успіх. Тому повтори за gRPC-статусами
(`Unavailable`, `DeadlineExceeded`, `ResourceExhausted`) задані вбудованою
retry-політикою каналу через `ServiceConfig` / `MethodConfig`.

### Graceful degradation кешу

`TwoLevelCache` з Лаб. 06 ловить помилки Redis і йде в базу даних: сервіс
працює повільніше, але не падає. Health check Redis повертає **Degraded**, а
не Unhealthy, бо кеш — необов'язкова залежність.

## Частина 2. Бізнес-метрики (Meter API)

| Інструмент | Назва | Теги |
|---|---|---|
| Counter | `orders.created` | `order.status`, `order.size` (кошик, не точна кількість) |
| Counter | `orders.confirmed`, `orders.cancelled` | `reason` |
| Counter | `catalog.products.updated`, `reviews.published` | `operation` |
| Histogram | `orders.operation.duration` (мс) | `operation`, `result` (success/failure) |
| Gauge | `orders.pending` | — (знімок поточного стану) |

* **Counter** лише зростає, **Histogram** дає розподіл тривалостей,
  **Gauge** показує миттєве значення через callback.
* **Кардинальність**: теги — статус, операція, результат; ідентифікатори
  користувачів чи замовлень тегами не стають (кожна унікальна комбінація = окремий
  часовий ряд, а id створили б мільйони рядів).
* Meter додано в `AddMeter` ServiceDefaults, тож метрики видно у вкладці
  Metrics Dashboard.

## Частина 3. Health checks

| Сервіс | Перевірки | Статус при збої |
|---|---|---|
| orders-api | `orders-db` (SQL `SELECT 1`), `orders-cache` (Redis PING) | Unhealthy / **Degraded** |
| catalog-api | `catalog-db`, `catalog-cache` | Unhealthy / **Degraded** |
| reviews-api | `reviews-db` (MongoDB ping), `reviews-cache` | Unhealthy / **Degraded** |
| aggregator | `aggregator-dependencies` (gRPC Health трьох сервісів), `aggregator-cache` | Unhealthy, якщо впав критичний сервіс; інакше Degraded |

Кожен сервіс піднімає стандартний **gRPC Health Checking Protocol**
(`AddGrpcHealthChecks()` + `MapGrpcHealthChecksService()`), а Aggregator
опитує його власним `IHealthCheck` з дедлайном 2 с.

### Розділення endpoints

| Endpoint | Що перевіряє | Реакція оркестратора |
|---|---|---|
| `/health/live` | лише процес (тег `live`), < 100 мс | перезапуск контейнера |
| `/health/ready` | БД, кеш, залежні сервіси (тег `ready`) | тимчасове виключення з балансування |
| `/health` | повний звіт з деталями кожної перевірки | діагностика вручну |

`Degraded` на `/health/ready` повертає 200 — сервіс приймає трафік, але стан
видно в Dashboard. У AppHost кожен ресурс має
`WithHttpHealthCheck("/health/ready")`, тому `WaitFor` чекає саме **Healthy**,
а не просто факт запуску.

## Запуск і перевірка

```bash
dotnet run --project src/ElectroShop.AppHost
```

| Сценарій | Дія | Очікувано |
|---|---|---|
| часткова відмова | зупинити `reviews-api` у Dashboard, викликати `/api/order-card/1` | швидка часткова відповідь із `warnings`, у метриках — повтори |
| circuit breaker | серія збоїв критичного сервісу | у логах перехід в `Open`, наступні запити відхиляються одразу, через `BreakDuration` — пробний запит |
| кеш | зупинити `redis` | `/health/ready` → `Degraded`, сервіс відповідає з БД |
| база | зупинити SQL Server | `/health/live` → 200, `/health/ready` → 503 |
| метрики | створити кілька замовлень | `orders.created` зростає, `orders.operation.duration` показує розподіл |

```bash
curl -s http://localhost:5000/api/orders/1 > /dev/null     # через Gateway
curl -s <URL orders-api>/health/ready | jq                 # деталі кожної перевірки
```

## Контрольні питання

**1. Які стратегії поєднує Standard Resilience Handler і в якому порядку?**
Від зовнішньої до внутрішньої: rate limiter → загальний таймаут → retry →
circuit breaker → таймаут однієї спроби. Тобто повтори відбуваються всередині
загального таймауту, а кожна спроба обмежена власним.

**2. Як експоненційна затримка з jitter запобігає thundering herd?**
Без jitter усі клієнти, що зазнали збою одночасно, повторять запит через
однаковий інтервал і знову «завалять» сервіс. Jitter додає випадкове
зміщення, тому повтори розмазуються в часі й сервіс встигає відновитися.

**3. Які стандартні налаштування circuit breaker і коли їх змінювати?**
Розмикається при частці збоїв ≥ 10 % за вікно 30 с і щонайменше 100 запитів,
лишається розімкненим 5 с. Змінювати треба, коли трафіку мало (інакше поріг
у 100 запитів недосяжний) і під SLA конкретного сервісу: критичному —
чутливіший поріг, некритичному — вищу толерантність.

**4. Три стани circuit breaker і переходи між ними.**
`Closed` — запити проходять, рахується частка збоїв. При перевищенні порогу →
`Open`: виклики відхиляються одразу (fail-fast), сервіс отримує паузу. Після
`BreakDuration` → `Half-Open`: пропускається пробний запит; успіх повертає в
`Closed`, збій — знову в `Open`.

**5. Чому HTTP-обробник не повторює gRPC `Unavailable` і як це вирішити?**
Для HTTP така відповідь — 200 OK, бо помилка gRPC лежить у трейлерах. HTTP-
стратегії дивляться на статус-код і мережеві винятки, тож нічого не бачать.
Рішення — вбудована retry-політика gRPC-каналу (`ServiceConfig` з
`RetryableStatusCodes`).

**6. Чому не можна просто додати `AddStandardResilienceHandler()` ще раз?**
Обробники — це конвеєр: другий додасться поверх першого, і виходить
«повтори повторів» (до N² спроб), подвійні таймаути й два незалежні circuit
breaker'и. Спочатку `RemoveAllResilienceHandlers()`, потім власний.

**7. Counter, Histogram, Gauge — різниця.**
Counter монотонно зростає (кількість подій). Histogram збирає розподіл значень
(тривалість, розмір) і дає перцентилі. Gauge — миттєвий знімок стану
(кількість у черзі, активні з'єднання), читається callback'ом під час збирання.

**8. Що таке кардинальність і чим небезпечні теги з ідентифікаторами?**
Кардинальність — кількість унікальних комбінацій значень тегів; кожна
комбінація зберігається як окремий часовий ряд. Тег із userId чи orderId
породжує сотні тисяч рядів, роздуває пам'ять системи метрик і робить запити
повільними, а користі в агрегованих графіках не дає.

**9. Liveness проти readiness і реакція оркестратора.**
Liveness відповідає на питання «процес живий?» і не чіпає залежностей; її збій
означає, що процес завис — оркестратор перезапускає контейнер. Readiness
перевіряє залежності; її збій означає «тимчасово не можу обслуговувати» —
под виключається з балансування, але не перезапускається.

**10. Чому health check Redis повертає Degraded, а не Unhealthy?**
Кеш — необов'язкова залежність: без нього сервіс читає з бази й лишається
працездатним. Якби перевірка повертала Unhealthy, оркестратор вивів би з
ротації справний сервіс і перетворив деградацію продуктивності на повну
відмову.
