# ЛР №02 — Тришарова архітектура на ADO.NET та Dapper

Мікросервіс **Ordering** (контекст «Замовлення» з [Лаб. 01](../../tree/lab-01))
як вертикальний зріз: `DAL → BLL → Web/API`, запуск через **.NET Aspire**.

## Схема рішення

```
src/
  ElectroShop.Ordering.Domain/   моделі, доменні винятки, константи  (спільні для DAL і BLL)
  ElectroShop.Ordering.Dal/      репозиторії (ADO.NET + Dapper), Unit of Work
  ElectroShop.Ordering.Bll/      DTO, профілі AutoMapper, сервіси з бізнес-логікою
  ElectroShop.Ordering.Api/      контролери, глобальний обробник помилок, Swagger
  ElectroShop.Ordering.AppHost/  .NET Aspire: запуск API разом із базою
db/
  01-add-stock-to-replica.sql    доповнення схеми Лаб. 01 (залишки товару)
```

Залежності спрямовані в один бік: **Api → Bll → Dal**, `Domain` підключають і
`Dal`, і `Bll`. Контролер ніколи не звертається до репозиторію напряму — лише
через сервіс; жоден SQL-запит не з'являється поза DAL.

```
HTTP → Controller (тонкий) → IOrderService (BLL) → IUnitOfWork + репозиторії (DAL) → SQL Server
```

## Що є в кожному шарі

### DAL

| Елемент | Файл | Призначення |
|---|---|---|
| `IGenericRepository<T>` | `Abstractions/IGenericRepository.cs` | узагальнений CRUD; конкретні інтерфейси успадковують його й додають лише свої запити |
| `IDbSession` | `Abstractions/IDbSession.cs` | спільне з'єднання + **поточна транзакція** Unit of Work |
| `CustomerRepository` | `Repositories/CustomerRepository.cs` | **чистий ADO.NET**: `SqlCommand`, параметри, `SqlDataReader`; свідомо **не** успадковує Generic Repository |
| `BaseDapperRepository<T>` | `Repositories/BaseDapperRepository.cs` | спільний CRUD для Dapper-репозиторіїв написано один раз |
| `OrderRepository` | `Repositories/OrderRepository.cs` | Dapper: **multi-mapping** (замовлення з позиціями), виклик процедури `ord.usp_Order_ChangeStatus` |
| `CatalogProductRepository` | `Repositories/CatalogProductRepository.cs` | Dapper: локальна копія Каталогу, атомарне списання залишку |
| `PromotionRepository` | `Repositories/PromotionRepository.cs` | Dapper: акції, виклик `ord.usp_Order_ApplyPromotion` |
| `UnitOfWork` | `Infrastructure/UnitOfWork.cs` | одне з'єднання і одна транзакція на всі репозиторії; `Commit` / `Rollback` / `DisposeAsync` |
| `SqlExceptionTranslator` | `Infrastructure/SqlExceptionTranslator.cs` | `SqlException` → доменний виняток (raw SQL-текст в API не потрапляє) |

**Параметризація.** Усі значення передаються виключно параметрами
(`command.Parameters.Add(...)` або анонімні об'єкти Dapper). У текст запиту
підставляються лише назви таблиць-констант із коду. Ім'я `O'Brien` у пошуку
синтаксичної помилки не спричиняє.

**З'єднання.** `UnitOfWork` відкриває з'єднання ліниво й звільняє його в
`DisposeAsync` (Scoped → одне на HTTP-запит); команди і reader'и — через
`await using`. Dapper сам з'єднань не відкриває — він лише розширює ADO.NET.

### Unit of Work і рівень ізоляції

`BeginTransactionAsync(IsolationLevel.ReadCommitted)` — рівень за замовчуванням.
Компроміс: `ReadCommitted` не дає брудних читань і при цьому тримає менше
блокувань, ніж `Serializable`, тож ризик взаємних блокувань (deadlock) нижчий.
Гонку за залишком товару закриває не рівень ізоляції, а атомарний
`UPDATE … WHERE StockQuantity >= @quantity` (перевірка й зміна в одному
стейтменті) та `UPDLOCK` усередині процедур з Лаб. 01. Таймаут — стандартні
30 с `SqlCommand`; для довгих звітів його варто піднімати точково.

### BLL

* DTO з `DataAnnotations` (`Dtos/`) — **валідація рівня 1**, відхиляє запит ще
  до виклику сервісу.
* Профілі AutoMapper зібрані централізовано (`Mapping/OrderingProfile.cs`) і
  перевіряються `AssertConfigurationIsValid()` під час старту в Development.
* `OrderService`, `CustomerService` — **валідація рівня 2** (правила, яким
  потрібен стан БД: чи існує покупець, чи активний товар) і доменні винятки
  `NotFoundException` / `BusinessConflictException` / `DomainValidationException`.

### Web/API

* Атрибутна маршрутизація, `ActionResult<T>`, `201 + Location` через
  `CreatedAtAction`, `204` для дій без тіла.
* `CancellationToken` проходить наскрізь: контролер → сервіс → репозиторій →
  `SqlCommand`. Жодного `.Result` / `.Wait()`.
* Один глобальний обробник `DomainExceptionHandler` + `AddProblemDetails()`.

| Ситуація | Статус |
|---|---|
| успішне створення (POST) | 201 |
| успішне читання | 200 |
| успіх без тіла (confirm, PUT status, DELETE) | 204 |
| `DomainValidationException`, помилка DataAnnotations | 400 |
| `NotFoundException` | 404 |
| `BusinessConflictException` (недопустимий перехід, нестача товару) | 409 |
| решта | 500 |

Помилки процедур з Лаб. 01 → доменні винятки: `51010`, `51020`, `51030`, `51040`
→ 404; `51033` (недопустимий перехід), `51034`, `51011`, `51041`, `51043` → 409;
`51021`, `51022` → 400; `2601`/`2627` (UNIQUE) → 409.

## Запуск

### Вимоги

* **.NET 9 SDK** (перевірити: `dotnet --list-sdks`)
* SQL Server з базою `ElectroShop_Ordering` з Лаб. 01
* Docker Desktop — лише для варіанта 2 в AppHost (база в контейнері)

### 1. Підготувати базу

```bash
# схема, процедури і дані з Лаб. 01 (гілка lab-01 цього репозиторію)
sqlcmd -S localhost -E -C -i project1-ordering-sql/schema.sql
sqlcmd -S localhost -E -C -i project1-ordering-sql/procedures.sql
sqlcmd -S localhost -E -C -i project1-ordering-sql/seed.sql

# доповнення Лаб. 02: залишки товару в локальній копії каталогу
sqlcmd -S localhost -E -C -i db/01-add-stock-to-replica.sql
```

### 2. Налаштувати рядок підключення

`src/ElectroShop.Ordering.AppHost/appsettings.json` →
`ConnectionStrings:OrderingDb`. Перевизначення змінною оточення (подвійне
підкреслення замість двокрапки):

```bash
set ConnectionStrings__OrderingDb=Server=localhost;Database=ElectroShop_Ordering;Trusted_Connection=True;TrustServerCertificate=True
```

### 3. Запустити через Aspire (одна команда)

```bash
dotnet run --project src/ElectroShop.Ordering.AppHost
```

У консолі з'явиться посилання на **Aspire Dashboard**: ресурси `ordering-api`
та `OrderingDb` мають бути в статусі **Running**. URL API беремо з Dashboard,
Swagger — за адресою `<URL>/swagger`.

Запустити лише API, без Aspire:

```bash
dotnet run --project src/ElectroShop.Ordering.Api
```

## Ендпоінти та приклади запитів

| Метод | Маршрут | Призначення |
|---|---|---|
| GET | `/api/customers/{id}` | покупець із профілем |
| GET | `/api/customers?name=&page=&pageSize=` | пошук із пагінацією |
| POST | `/api/customers` | створити покупця (201 + Location) |
| PUT | `/api/customers/{id}` | оновити ім'я (204) |
| DELETE | `/api/customers/{id}` | м'яке видалення (204 / 409) |
| GET | `/api/orders/{id}` | замовлення з позиціями |
| GET | `/api/orders?customerId=&status=&page=` | замовлення покупця |
| POST | `/api/orders` | створити замовлення (201 + Location) |
| POST | `/api/orders/{id}/confirm` | **транзакційне підтвердження** (204 / 409) |
| PUT | `/api/orders/{id}/status` | зміна статусу (204 / 409) |
| GET | `/api/orders/{id}/history` | історія статусів |

```bash
# створити покупця
curl -i -X POST http://localhost:5080/api/customers \
  -H "Content-Type: application/json" \
  -d '{"email":"o.brien@example.com","fullName":"Кетрін O'\''Brien","shippingAddress":"вул. Миру, 7","city":"Чернігів","phone":"+380671234567"}'

# створити замовлення (ціна й назва зафіксуються знімком)
curl -i -X POST http://localhost:5080/api/orders \
  -H "Content-Type: application/json" \
  -d '{"customerId":1,"items":[{"productId":1,"quantity":1},{"productId":3,"quantity":2}]}'

# підтвердити: резерв залишків + перехід у StockConfirmed в одній транзакції → 204
curl -i -X POST http://localhost:5080/api/orders/1/confirm

# повторне підтвердження → 409 ProblemDetails
curl -i -X POST http://localhost:5080/api/orders/1/confirm

# неіснуючий Id → 404, а не 500
curl -i http://localhost:5080/api/orders/999999

# недопустимий перехід статусу (відвантажити неоплачене) → 409 від процедури Лаб. 01
curl -i -X PUT http://localhost:5080/api/orders/1/status \
  -H "Content-Type: application/json" -d '{"status":"Shipped"}'

# пошук з апострофом — параметризація, синтаксичної помилки SQL немає
curl -i "http://localhost:5080/api/customers?name=O%27Brien"
```

Приклад відповіді з помилкою (RFC 9457):

```json
{
  "type": "https://httpstatuses.io/409",
  "title": "Конфлікт бізнес-правила",
  "status": 409,
  "detail": "Недопустимий перехід статусу: Submitted -> Shipped.",
  "instance": "PUT /api/orders/1/status",
  "traceId": "0HN7A2K9VQ1P3:00000003",
  "sqlErrorNumber": 51033
}
```

## Перевірка себе перед здачею

| Перевірка | Як | Очікувано |
|---|---|---|
| спецсимвол у запиті | `GET /api/customers?name=O'Brien` | 200, без помилки SQL |
| відкат транзакції | замовити більше товару, ніж є на складі, і викликати `confirm` | 409; залишки й статус **не** змінилися |
| повторне підтвердження | `POST /api/orders/{id}/confirm` двічі | 409 у форматі ProblemDetails |
| неіснуючий ресурс | `GET /api/orders/999999` | 404, не 500 |
| Aspire | `dotnet run --project src/ElectroShop.Ordering.AppHost` | у Dashboard API і база — `Running` |
| Swagger | `<URL>/swagger` | усі ендпоінти, відповіді з коректними статусами |

Перевірка відкату вручну:

```sql
SELECT Id, Name, StockQuantity FROM ord.CatalogProductsReplica;      -- до
-- POST /api/orders/{id}/confirm із завеликою кількістю → 409
SELECT Id, Name, StockQuantity FROM ord.CatalogProductsReplica;      -- без змін
SELECT Id, StatusId FROM ord.Orders WHERE Id = 1;                    -- статус той самий
```

## Примітки

* **AutoMapper** з версії 15 поширюється за комерційною ліцензією з безкоштовною
  Community-редакцією (навчальне та некомерційне використання). Тут використано
  14.0.0; без ключа застосунок працює, у логах можливе повідомлення про ліцензію.
* Тести (Крок E завдання) — додаткові, у цій здачі не реалізовані.
* Детальні health checks — Лаб. 07; інтеграційні події, що оновлюють
  `CatalogProductsReplica`, — Лаб. 08.
* Відповіді на контрольні питання — [docs/control-questions.md](docs/control-questions.md).
