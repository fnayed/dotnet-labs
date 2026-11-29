# ЛР №04 — Clean Architecture, CQRS (MediatR) і MongoDB

Мікросервіс **Reviews** (Проєкт №3 з [Лаб. 01](../../tree/lab-01)) за шаблоном
Clean Architecture: чотири шари, доменні сутності з Value Objects, команди й
запити MediatR, pipeline behaviors, інфраструктура MongoDB.

## Структура та правило залежностей

```
src/
  Reviews.Domain/          Common (BaseEntity, ValueObject), Entities, ValueObjects,
                           Exceptions, Interfaces (IReviewRepository)
  Reviews.Application/     Common/Behaviors, Common/Interfaces (IReviewQueries), Common/Models,
                           Reviews/Commands/*, Reviews/Queries/*, DependencyInjection
  Reviews.Infrastructure/  Persistence (MongoDbContext, BsonClassMap), Repositories,
                           Queries, Seeding (ReviewSeeder, IndexCreationService)
  Reviews.WebApi/          Controllers, Infrastructure (ProblemDetails, MappingProfile),
                           Program.cs, appsettings.json
```

| Проєкт | Посилається на | Пакети |
|---|---|---|
| `Reviews.Domain` | **ні на що** | лише `MongoDB.Bson` (тип `ObjectId`), **без** `MongoDB.Driver` |
| `Reviews.Application` | Domain | MediatR, FluentValidation, AutoMapper |
| `Reviews.Infrastructure` | Application, Domain | **MongoDB.Driver** |
| `Reviews.WebApi` | Application, Infrastructure (лише для DI) | Swashbuckle, Serilog, AutoMapper |

Внутрішні шари не знають про зовнішні: контракт доступу до даних оголошено в
`Domain/Interfaces`, контракт читання — в `Application/Common/Interfaces`, а обидві
реалізації живуть в `Infrastructure`.

## Доменний шар

* `BaseEntity` — `Id (ObjectId)`, `CreatedAt`, `UpdatedAt`, `Version`
  (оптимістична конкурентність); `Touch()` піднімає версію.
* `Review` — корінь агрегату: приватні setter-и, валідація в конструкторі й
  методах (`UpdateContent`, `AddComment`, `AddPhoto`, `Publish`, `Reject`,
  `LinkDiscussion`), вбудований масив `_comments`, масив `_photos`, reference
  `DiscussionId`. `Comment` — вбудований піддокумент. `Discussion` — окремий
  документ (повідомлень необмежено, тому referencing).
* **Value Objects** (`ValueObject` з `GetEqualityComponents`, порівняння за
  значенням, без setter-ів, валідація в конструкторі): `Author`, `Rating`,
  `ProductRef`. Усі три **вбудовані** в сутності.
* Доменні винятки: `DomainException`, `NotFoundException`, `ConflictException`.

```
Rating = 10 → DomainException ще до будь-якого звернення до БД.
```

## CQRS з MediatR

Базові контракти — `ICommand`, `ICommand<T>`, `IQuery<T>` і відповідні
обробники (`Application/Common/Messaging.cs`).

| Операція | Тип | Обробник працює через |
|---|---|---|
| `CreateReviewCommand` | Command | `IReviewRepository` |
| `UpdateReviewCommand` | Command (з `ExpectedVersion`) | `IReviewRepository` |
| `DeleteReviewCommand` | Command | `IReviewRepository` |
| `AddCommentCommand`, `PublishReviewCommand` | Command | `IReviewRepository` |
| `GetReviewByIdQuery` | Query | `IReviewQueries` |
| `GetReviewsListQuery` | Query | `IReviewQueries` |

Обробник запиту **не звертається до MongoDB напряму** — лише до `IReviewQueries`,
реалізація якого в Infrastructure використовує проєкції та aggregation pipeline
(так само, як `IOrderQueries` в eShop).

### Порядок behaviors

```csharp
cfg.AddOpenBehavior(typeof(LoggingBehavior<,>));      // зовнішній
cfg.AddOpenBehavior(typeof(PerformanceBehavior<,>));
cfg.AddOpenBehavior(typeof(ValidationBehavior<,>));   // біля обробника
```

* `ValidationBehavior` — виконує всі валідатори FluentValidation, збирає помилки
  разом і кидає `ValidationException`; **обробник не викликається**.
* `LoggingBehavior` — структуроване логування запиту/відповіді та винятків.
* `PerformanceBehavior` — попередження в лог, якщо обробник працює > 500 мс.

Кожен шар реєструється власним методом розширення: `AddApplication()`,
`AddInfrastructure(configuration)`.

## Інфраструктура MongoDB

* `MongoDbContext` — `IMongoDatabase` за `IOptions<MongoDbSettings>`, типізовані
  колекції, `StartSessionAsync()` для транзакційних сценаріїв (потребують
  replica set).
* `BsonMappingRegistration` — **мапінг налаштовано тут**, доменні класи без
  жодного атрибута MongoDB: конвенція camelCase, `IgnoreExtraElements` (гнучка
  схема), enum як рядок, приватні поля `_comments` → `comments`, `_photos` →
  `photos`, Value Objects створюються `MapCreator` через конструктор.
  Реєструється один раз, до першого звернення до бази.
* `ReviewRepository` — операції запису; оновлення застосовується лише до
  документа з **очікуваною версією** (`MatchedCount == 0` → конфлікт → 409).
* `ReviewQueries` — читання з **проєкцією одразу в DTO**, фільтри `$match`,
  `skip/limit`, курсорна пагінація (`_id < cursor`, `SortByDescending(_id)`) і
  aggregation pipeline для середнього рейтингу товару.
* `MongoIndexCreationService` — створює індекси під час старту: складений
  `{productId, status, createdAt}`, `{author.customerId, createdAt}`,
  **unique** `{productId, author.customerId}`, **text** по тексту й назві товару.
* `ReviewSeeder` — ідемпотентний сідінг через `InsertManyAsync` з перевіркою
  наявності; вимикається налаштуванням `MongoDb:SeedData=false`.

## Web/API

* Базовий `ApiControllerBase` з `ISender`; контролери лише відправляють команди
  й запити в MediatR.
* Коди: `200`, `201` (+ `Location` з рядковим `ObjectId`), `204`, `400`, `404`, `409`.
* `GET` повертає версію документа в `ETag`, `PUT` очікує її в `If-Match`
  (оптимістична конкурентність).
* `AutoMapper` мапить HTTP-запити в команди; `ObjectId → string` і розгортання
  Value Objects виконують проєкції запитів.

### Відповідність винятків HTTP-статусам

| Виняток | Статус |
|---|---|
| `NotFoundException` | 404 |
| `ValidationException` (FluentValidation) | 400 + помилки по полях |
| `ConflictException` (у т. ч. конфлікт версій), `DomainException` | 409 |
| `MongoWriteException` з `DuplicateKey` | 409 |
| інші `MongoWriteException` | 400 |
| `MongoConnectionException`, `TimeoutException` | 503 |
| решта | 500 |

## Запуск

```bash
# MongoDB у Docker (для транзакцій — одновузловий replica set)
docker run -d --name mongo -p 27017:27017 mongo:7

# налаштування: src/Reviews.WebApi/appsettings.json → секція MongoDb
dotnet run --project src/Reviews.WebApi

# Swagger: http://localhost:5100/swagger
```

Вимоги: **.NET 9 SDK**, MongoDB 6+ (або Docker), MongoDB Compass / mongosh.

## Ендпоінти

| Метод | Маршрут | Призначення |
|---|---|---|
| GET | `/api/reviews?productId=&status=&minRating=&search=&page=&pageSize=` | список (фільтри й пагінація в MongoDB) |
| GET | `/api/reviews/cursor?productId=&cursor=&pageSize=` | курсорна пагінація |
| GET | `/api/reviews/{id}` | відгук + `ETag` з версією |
| GET | `/api/products/{productId}/rating` | aggregation pipeline |
| POST | `/api/reviews` | створити (201 + Location) |
| PUT | `/api/reviews/{id}` | оновити (потрібен `If-Match`) |
| POST | `/api/reviews/{id}/publish` | опублікувати (повторно → 409) |
| POST | `/api/reviews/{id}/comments` | додати коментар у вбудований масив |
| DELETE | `/api/reviews/{id}` | м'яке видалення |

```bash
# створення — 201 із рядковим ObjectId
curl -i -X POST http://localhost:5100/api/reviews \
  -H "Content-Type: application/json" \
  -d '{"productId":1,"productName":"Ноутбук X15 16/512","customerId":"u-99","displayName":"Тест","rating":5,"text":"Супер"}'

# Rating = 10 → 400 ще ДО виклику обробника (видно в лозі LoggingBehavior)
curl -i -X POST http://localhost:5100/api/reviews \
  -H "Content-Type: application/json" \
  -d '{"productId":1,"productName":"X15","customerId":"u-1","displayName":"Тест","rating":10}'

# повторний відгук того самого автора на той самий товар → 400 (валідатор) або 409 (unique-індекс)
# некоректний ObjectId → 400, неіснуючий → 404
curl -i http://localhost:5100/api/reviews/not-an-objectid
curl -i http://localhost:5100/api/reviews/000000000000000000000000

# оптимістична конкурентність
curl -i http://localhost:5100/api/reviews/<id>                  # взяти ETag
curl -i -X PUT http://localhost:5100/api/reviews/<id> \
  -H "Content-Type: application/json" -H 'If-Match: "1"' \
  -d '{"rating":4,"text":"Оновлено"}'                           # застаріла версія → 409
```

```javascript
// перевірка в mongosh
use electroshop_reviews_dev
db.reviews.find().pretty()     // camelCase, вбудовані author і comments
db.reviews.getIndexes()        // ix_product_status_created, ux_one_review_per_customer, tx_review_text
```

## Перевірка себе перед здачею

| Перевірка | Очікувано |
|---|---|
| посилання `Reviews.Domain` | жодного проєкту рішення, лише `MongoDB.Bson` |
| контролери й обробники Application | жодного звернення до `IMongoCollection` |
| `rating = 10` | 400 до виклику обробника (у лозі немає запису про Handler) |
| `db.reviews.find()` | документи без витоку приватних полів .NET |
| `db.reviews.getIndexes()` | створені індекси, не лише `_id` |
| повторний відгук того самого автора | 400 або 409, не 500 |
| повторний запуск застосунку | seed не дублюється |

## Примітки

* `MediatR.Extensions.Microsoft.DependencyInjection` більше не потрібен —
  `AddMediatR()` вбудовано в MediatR з версії 12 (тут 12.4.1).
* MediatR 13+ і AutoMapper 15+ поширюються за комерційною ліцензією з
  безкоштовною Community-редакцією; тут узято версії 12.x і 14.x, які ключа не
  потребують.
* Транзакції MongoDB (`IClientSessionHandle`) працюють лише на replica set;
  метод `StartSessionAsync` у контексті є, сценарії з кількома документами
  можна загорнути в сесію за потреби.
* Відповіді на контрольні питання — [docs/control-questions-lab04.md](docs/control-questions-lab04.md).
