# ЛР №03 — Тришарова архітектура на Entity Framework Core

Мікросервіс **Catalog** (Проєкт №2 з [Лаб. 01](../../tree/lab-01)) на EF Core
Code First: моделі з інкапсульованими бізнес-правилами, Fluent API, міграції,
Repository / Unit of Work, специфікації, пагінація й валідація.

## Схема рішення

```
src/
  ElectroShop.Catalog.Domain/   сутності з бізнес-правилами, винятки, специфікації (Ardalis)
  ElectroShop.Catalog.Dal/      CatalogDbContext, IEntityTypeConfiguration<T>, репозиторії,
                                Unit of Work, Migrations, сідінг
  ElectroShop.Catalog.Bll/      DTO, профілі AutoMapper, валідатори FluentValidation, сервіси
  ElectroShop.Catalog.Api/      контролери, глобальний обробник помилок, Serilog, Swagger
```

Залежності: **Api → Bll → Dal**, `Domain` підключають усі. Контролери **не
звертаються до DbContext** — лише до сервісів BLL; сервіси працюють через
репозиторії та Unit of Work.

## Частина 1. Моделі та Fluent API

* **Бізнес-правила — у сутності, а не у відкритих setter-ах.** `Product`
  (аналог `CatalogItem` з eShop) має приватні setter-и, валідацію в конструкторі
  (`ціна > 0`, непорожні SKU/назва) і методи `RemoveStock`, `AddStock`,
  `ChangePrice`, `AssignCategory`. Колекції закриті (`IReadOnlyCollection`),
  EF працює через backing fields.
* **Окремий `IEntityTypeConfiguration<T>` на кожну сутність**
  (`Dal/Configurations/`): таблиця, ключі, довжини рядків, `decimal(18,2)`,
  унікальні та фільтровані індекси, CHECK-обмеження. Підключені централізовано:
  `modelBuilder.ApplyConfigurationsFromAssembly(...)` в `OnModelCreating`.
* **Зв'язки:**

| Тип | Де | Як налаштовано |
|---|---|---|
| 1:1 | `Product` ↔ `ProductDetail` | `HasOne(p => p.Detail).WithOne(d => d.Product).HasForeignKey<ProductDetail>(d => d.ProductId)`; PK залежної сутності = FK |
| 1:N | `Brand` → `Product`, `Product` → `ProductImage`, `Category` → `Category` | FK на боці «багатьох»; каскад лише для частин агрегату |
| M:N | `Product` ↔ `Category` через **явну** `ProductCategory` | складений ключ `(ProductId, CategoryId)` + **власні поля** `AddedAt`, `AddedBy`, `IsPrimary`, `SortOrder` |

Автоматичний M:N зберегти `AddedAt` не дозволив би — тому проміжна сутність явна.

### Міграції

```bash
dotnet tool install --global dotnet-ef           # один раз

dotnet ef migrations add InitialCreate \
  --project src/ElectroShop.Catalog.Dal \
  --startup-project src/ElectroShop.Catalog.Api

dotnet ef database update \
  --project src/ElectroShop.Catalog.Dal \
  --startup-project src/ElectroShop.Catalog.Api

dotnet ef migrations script -i -o db/catalog-initial.sql \
  --project src/ElectroShop.Catalog.Dal \
  --startup-project src/ElectroShop.Catalog.Api
```

`DbContext` лежить у `Dal`, а рядок підключення — в `Api`, тому вказуються
обидва проєкти. Готова міграція — у
[`src/ElectroShop.Catalog.Dal/Migrations/`](src/ElectroShop.Catalog.Dal/Migrations).
Застосунок застосовує міграції автоматично під час старту (`MigrateAsync`).

## Частина 2. Репозиторії та Unit of Work

* **Async Generic Repository** (`GenericRepository<T>` над `DbSet<T>`):
  `AddAsync`, `GetByIdAsync`, `GetAllAsync`, `FindAsync`, `AnyAsync`,
  `CountAsync` — асинхронні; `Update` і `Delete` синхронні, бо лише змінюють
  стан у ChangeTracker.
* **Три специфічні репозиторії:**

| Репозиторій | Підхід | Що робить | SQL |
|---|---|---|---|
| `ProductRepository` | **Eager Loading** | `GetCardAsync` з `Include`/`ThenInclude` | **1 запит** |
| `CategoryRepository` | **Explicit Loading** | `Entry(category).Collection(...).Query().LoadAsync()` | **2 запити** (другий — лише коли дані справді потрібні) |
| `ProductCategoryRepository` | **LINQ через проміжну сутність** | вибірка M:N із сортуванням за власним полем `AddedAt`, агрегації | 1 запит |

* **Unit of Work** об'єднує репозиторії; `SaveChangesAsync()` викликається
  ОДИН раз наприкінці бізнес-операції — усі зміни потрапляють у базу однією
  транзакцією EF Core. `DbUpdateConcurrencyException` → `ConflictException`.

## Частина 3. BLL, DTO, AutoMapper, Web/API

* Сервіси (`ProductService`, `CategoryService`) не працюють з EF напряму.
  Правила сутності перевіряє сама сутність; сервіс — ті, для яких потрібна БД
  (унікальність SKU → `ConflictException`, відсутній бренд → `EntityNotFoundException`).
* DTO на кожен контракт + централізований профіль AutoMapper
  (`Bll/Mapping/CatalogProfile.cs`), перевірка `AssertConfigurationIsValid()`
  у Development.
* Контролери асинхронні, атрибутна маршрутизація, статуси 200 / 201 (+Location) /
  204 / 400 / 404 / 409, Swagger з XML-коментарями.

## Частина 4. Сідінг, пагінація, валідація, логування, специфікації

* **Сідінг двома режимами:** статичний `HasData` для довідників із фіксованими
  Id (Brands, Categories — частина міграції) і програмний `CatalogDbInitializer`
  після `MigrateAsync()` з перевіркою наявності перед вставкою. Вимикається
  налаштуванням `Catalog:SeedDemoData=false` (для production/CI).
* **Пагінація / фільтрація / сортування — на рівні SQL**: критерії описує
  специфікація, `Skip/Take` застосовуються ДО `ToListAsync()`, `totalCount`
  рахує окремий `COUNT(*)` без пагінації. Відповідь: `items`, `totalCount`,
  `page`, `pageSize`, `totalPages`, `hasNext`, `hasPrevious` + заголовки
  `X-Pagination-*`. Сортування — лише за дозволеними полями
  (`name`, `price`, `created`, `stock`).
* **Валідація двох рівнів:** `DataAnnotations` на DTO (обов'язковість, довжини,
  діапазони) + `FluentValidation` в окремих класах для складних правил
  (формат SKU, HTTPS для зображення, `maxPrice >= minPrice`). Валідатори
  зареєстровані через `AddValidatorsFromAssembly` і викликаються **явно**
  (`ValidateAndThrowAsync`) — застарілий `AddFluentValidation` не використовується.
  Помилки → `ValidationProblemDetails` з переліком по полях.
* **ProblemDetails:** один `GlobalExceptionHandler`; `EntityNotFoundException` → 404,
  `ValidationException` → 400, `ConflictException`/`DomainException` → 409,
  решта → 500. Деталі й стек — лише в Development; кожен виняток логується один раз.
* **Serilog:** структуровані логи, sink'и Console + File (`logs/catalog-*.log`),
  enrich `FromLogContext`/`MachineName`/`ThreadId`, `UseSerilogRequestLogging`
  з властивостями `CorrelationId`, `UserId`, `RequestPath`; рівень
  `Microsoft.EntityFrameworkCore.Database.Command = Information` показує SQL EF Core.
* **Specification pattern** (Ardalis.Specification): `ProductsByFilterSpec`,
  `ProductWithDetailsSpec`, `LowStockProductsSpec` описують Where/Include/OrderBy/
  Skip/Take окремо від репозиторію; репозиторій лише застосовує їх через
  `WithSpecification(spec)` — друга специфікація працює без змін у репозиторії.

## Запуск

```bash
# 1. рядок підключення
#    src/ElectroShop.Catalog.Api/appsettings.json → ConnectionStrings:CatalogDb
#    або змінна оточення:
set ConnectionStrings__CatalogDb=Server=localhost;Database=ElectroShop_Catalog;Trusted_Connection=True;TrustServerCertificate=True

# 2. запуск (міграції застосуються автоматично, далі — ідемпотентний сідінг)
dotnet run --project src/ElectroShop.Catalog.Api

# Swagger: http://localhost:5090/swagger
```

Вимоги: **.NET 9 SDK**, SQL Server, `dotnet-ef` (для ручних міграцій).

## Ендпоінти

| Метод | Маршрут | Призначення |
|---|---|---|
| GET | `/api/products?page=&pageSize=&search=&brandId=&categoryId=&minPrice=&maxPrice=&onlyInStock=&sortBy=&sortDir=` | список із пагінацією |
| GET | `/api/products/{id}` | картка товару (eager, 1 запит) |
| GET | `/api/products/{id}/categories` | категорії товару + `AddedAt` (M:N) |
| GET | `/api/products/low-stock?threshold=` | друга специфікація |
| POST | `/api/products` | створити (201 + Location; дубль SKU → 409) |
| PUT | `/api/products/{id}` | оновити назву й ціну (204) |
| POST | `/api/products/{id}/stock/remove` | списати залишок (нестача → 409) |
| POST | `/api/products/{id}/stock/add` | поповнити залишок |
| POST | `/api/products/{id}/categories/{categoryId}` | додати в категорію (повтор → 409) |
| DELETE | `/api/products/{id}` | м'яке видалення (204) |
| GET | `/api/categories` | довідник категорій |
| GET | `/api/categories/{id}/products/explicit` | **explicit loading** (2 запити) |
| GET | `/api/categories/{id}/products` | **LINQ M:N** через проміжну сутність |
| GET | `/api/categories/stats` | кількість товарів у категоріях |

```bash
# пагінація: totalCount рахується по всіх записах, не по сторінці
curl -i "http://localhost:5090/api/products?page=2&pageSize=5&sortBy=price&sortDir=desc"

# 400 з переліком помилок по полях
curl -i -X POST http://localhost:5090/api/products \
  -H "Content-Type: application/json" \
  -d '{"sku":"","name":"","price":0,"brandId":0}'

# 201 + Location
curl -i -X POST http://localhost:5090/api/products \
  -H "Content-Type: application/json" \
  -d '{"sku":"TV-55-OLED","name":"Телевізор 55 OLED","price":35999,"stockQuantity":4,"brandId":1,"primaryCategoryId":1,"imageUrl":"https://cdn.electroshop.ua/p/7/main.webp"}'

# повторний SKU → 409
curl -i -X POST http://localhost:5090/api/products \
  -H "Content-Type: application/json" \
  -d '{"sku":"TV-55-OLED","name":"Дубль","price":1000,"brandId":1}'

# нестача товару → 409 (правило в сутності RemoveStock)
curl -i -X POST http://localhost:5090/api/products/1/stock/remove \
  -H "Content-Type: application/json" -d '{"quantity":999999}'

# неіснуючий Id → 404 у форматі ProblemDetails
curl -i http://localhost:5090/api/products/999999

# eager (1 запит) проти explicit (2 запити) — порівняти в лозі SQL
curl -s http://localhost:5090/api/products/1 > /dev/null
curl -s http://localhost:5090/api/categories/4/products/explicit > /dev/null
```

## Перевірка себе перед здачею

| Перевірка | Очікувано |
|---|---|
| лог SQL: `/api/products/1` проти `/api/categories/{id}/products/explicit` | один запит проти двох |
| POST з порожнім `name` | 400 зі списком помилок по полях, не 500 |
| повторний SKU | 409 ProblemDetails |
| неіснуючий Id | 404 ProblemDetails |
| `page=2&pageSize=5` | `totalCount` = кількість усіх записів фільтра |
| повторний запуск застосунку | seed не дублюється |
| `low-stock` | друга специфікація працює через той самий `WithSpecification()` |

## Примітки

* Якщо `dotnet ef migrations add` покаже зайву різницю — знімок моделі
  в репозиторії написано вручну (SDK під час підготовки був недоступний):
  виконайте `dotnet ef migrations remove` і згенеруйте `InitialCreate` заново,
  схема від цього не зміниться.
* **AutoMapper** 15+ потребує безкоштовного Community-ключа (`automapper.io`);
  тут використано 14.0.0 — без ключа працює, у лог може писати попередження.
* Відповіді на контрольні питання — [docs/control-questions-lab03.md](docs/control-questions-lab03.md).
