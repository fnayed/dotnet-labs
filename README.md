# ЛР №01 — Проєктування баз даних для мікросервісної архітектури

**Предметна область:** інтернет-магазин електроніки **ElectroShop**.
**Три незалежні контексти → три самостійні бази даних**, між якими немає
жодного `FOREIGN KEY`.

| Проєкт | Контекст | База | Технологія доступу | Папка |
|---|---|---|---|---|
| №1 | Замовлення | `ElectroShop_Ordering` (SQL Server) | ADO.NET + Dapper | [`project1-ordering-sql/`](project1-ordering-sql) |
| №2 | Каталог | `ElectroShop_Catalog` (SQL Server) | EF Core (Code First) | [`project2-catalog-efcore/`](project2-catalog-efcore) |
| №3 | Відгуки та обговорення | `electroshop_reviews` (MongoDB) | MongoDB driver | [`project3-reviews-mongo/`](project3-reviews-mongo) |

## Документація

| Документ | Що містить |
|---|---|
| [docs/01-domain-and-contexts.md](docs/01-domain-and-contexts.md) | опис домену, 3 контексти, розподіл сутностей, агрегати (Кроки 1–2) |
| [docs/02-duplication-policy.md](docs/02-duplication-policy.md) | **таблиця політики дублювання даних і узгодженості** |
| [docs/03-erd.md](docs/03-erd.md) | ERD Проєктів №1 і №2 (Mermaid) + карта трьох баз + діаграма станів |
| [docs/erd-project1-ordering.dbml](docs/erd-project1-ordering.dbml), [docs/erd-project2-catalog.dbml](docs/erd-project2-catalog.dbml) | вихідні тексти для [dbdiagram.io](https://dbdiagram.io/d) |
| [docs/04-control-questions.md](docs/04-control-questions.md) | відповіді на контрольні питання |
| [project2-catalog-efcore/model-fluent-api.md](project2-catalog-efcore/model-fluent-api.md) | модель EF Core, Fluent API, міграції |

## Структура репозиторію

```
project1-ordering-sql/     schema.sql · procedures.sql · seed.sql · queries.sql
project2-catalog-efcore/   schema.sql · seed.sql · model-fluent-api.md
project3-reviews-mongo/    init.js · seed.js · queries.js
docs/                      опис контекстів, політика дублювання, ERD, питання
```

---

# Порядок розгортання з нуля

## Вимоги

* SQL Server 2019+ (або Docker: `mcr.microsoft.com/mssql/server:2022-latest`)
* MongoDB 6+ і `mongosh` (або Docker: `mongo:7`)
* `sqlcmd` (Microsoft ODBC / SQL Server Command Line Tools)

Швидкий старт СУБД у Docker:

```bash
docker run -d --name mssql -p 1433:1433 \
  -e ACCEPT_EULA=Y -e MSSQL_SA_PASSWORD='Str0ng!Passw0rd' \
  mcr.microsoft.com/mssql/server:2022-latest

docker run -d --name mongo -p 27017:27017 mongo:7
```

## Проєкт №1 — ElectroShop_Ordering

```bash
cd project1-ordering-sql
sqlcmd -S localhost -U sa -P 'Str0ng!Passw0rd' -C -i schema.sql
sqlcmd -S localhost -U sa -P 'Str0ng!Passw0rd' -C -i procedures.sql
sqlcmd -S localhost -U sa -P 'Str0ng!Passw0rd' -C -i seed.sql
sqlcmd -S localhost -U sa -P 'Str0ng!Passw0rd' -C -i queries.sql   # перевірки
```

1. `schema.sql` — створює БД, схему `ord`, 9 таблиць, обмеження, індекси, view.
2. `procedures.sql` — 6 збережуваних процедур (CRUD + транзакційні бізнес-операції).
3. `seed.sql` — довідники, локальна копія каталогу, покупці, демо-замовлення.
   **Ідемпотентний**: повторний запуск не створює дублікатів.
4. `queries.sql` — CRUD, пагінація, пошук, позитивний і негативний сценарії
   зміни статусу, перевірка індексів.

## Проєкт №2 — ElectroShop_Catalog

```bash
cd project2-catalog-efcore
sqlcmd -S localhost -U sa -P 'Str0ng!Passw0rd' -C -i schema.sql
sqlcmd -S localhost -U sa -P 'Str0ng!Passw0rd' -C -i seed.sql
```

Альтернатива через EF Core (Лаб. 03): `dotnet ef database update` —
міграція створює ту саму схему, див.
[model-fluent-api.md](project2-catalog-efcore/model-fluent-api.md).

> Ідентифікатори товарів у `cat.Products` **збігаються** з
> `ord.CatalogProductsReplica` і з `reviews.productId` — це те саме логічне
> посилання між сервісами.

## Проєкт №3 — electroshop_reviews (MongoDB)

```bash
cd project3-reviews-mongo
mongosh "mongodb://localhost:27017" init.js      # колекції, JSON Schema, індекси
mongosh "mongodb://localhost:27017" seed.js      # документи (ідемпотентно)
mongosh "mongodb://localhost:27017" queries.js   # запити та агрегації
```

## Повний порядок одним списком

1. Підняти SQL Server і MongoDB.
2. `project1-ordering-sql/schema.sql` → `procedures.sql` → `seed.sql`.
3. `project2-catalog-efcore/schema.sql` → `seed.sql`.
4. `project3-reviews-mongo/init.js` → `seed.js`.
5. Переглянути таблицю політики дублювання
   ([docs/02-duplication-policy.md](docs/02-duplication-policy.md)).
6. Перевірки: `project1-ordering-sql/queries.sql`,
   `project3-reviews-mongo/queries.js`.

---

# Таблиця політики дублювання даних (стисло)

Повна версія з поясненнями — [docs/02-duplication-policy.md](docs/02-duplication-policy.md).

| Поле | Де зберігається | Джерело (власник) | Політика узгодженості |
|---|---|---|---|
| `ProductId` | `Ordering.OrderItems`, `Ordering.CatalogProductsReplica` | `Catalog.Products.Id` | той самий Id, **без FK**; перевіряє код |
| `ProductName` | `Ordering.OrderItems` | `Catalog.Products.Name` | **знімок** на момент замовлення — не оновлюється |
| `UnitPrice` | `Ordering.OrderItems` | `Catalog.Products.Price` | **знімок** на момент замовлення — не оновлюється |
| `Name`, `Price`, `Sku`, `IsActive` | `Ordering.CatalogProductsReplica` | `Catalog.Products` | копія для читання, подія `ProductChanged` |
| `BrandName` | `Ordering.CatalogProductsReplica` | `Catalog.Brands.Name` | копія для читання, подія `ProductChanged` |
| `author.customerId` | `Reviews.reviews` | `Ordering.Customers.Id` | посилання, без FK |
| `author.displayName` | `Reviews.reviews`, `Reviews.reviewers` | `Ordering.Customers.FullName` | копія для читання, подія `CustomerRenamed` |
| `productId` | `Reviews.reviews`, `Reviews.discussions` | `Catalog.Products.Id` | посилання, без FK |
| `productName` | `Reviews.reviews` | `Catalog.Products.Name` | копія для читання, подія `ProductChanged` |
| `AverageRating`, `ReviewsCount` | `Catalog.Products` | агрегація `Reviews.reviews` | копія для читання, подія `ProductRatingRecalculated` |

---

# Самоперевірка перед здачею

| Перевірка | Команда / файл | Очікуваний результат |
|---|---|---|
| немає FK за межі бази | `SELECT * FROM sys.foreign_keys;` у кожній SQL-базі | усі посилання — всередині своєї бази |
| недопустимий перехід статусу | `queries.sql`, пп. 5 і 7 | керована помилка 51033 / 51034, дія не виконана |
| допустимий ланцюжок | `queries.sql`, п. 6 | `Submitted → … → Shipped`, записи в `OrderStatusHistory` |
| знімок не оновлюється | `queries.sql`, п. 8 | `SnapshotPrice` ≠ `CatalogPriceNow` |
| гнучка схема Mongo | `queries.js`, п. 1 | документи з різними наборами полів |
| embedding / referencing / гібрид | `queries.js`, пп. 2–4 | коментарі всередині документа; `$lookup` на `discussions` |
| ідемпотентність seed | запустити `seed.sql` / `seed.js` двічі | кількість записів не змінюється |

# Що далі

Ці бази — основа наступних робіт: Лаб. 02 — Проєкт №1 на ADO.NET/Dapper,
Лаб. 03 — Проєкт №2 на EF Core, Лаб. 04 — Проєкт №3 на MongoDB,
Лаб. 08 — інтеграційні події, що оновлюють копії для читання.

---

# Статус перевірки

Усі скрипти прогнано на реальних СУБД у Docker
(`mcr.microsoft.com/mssql/server:2022-latest`, `mongo:7`):

| Перевірка | Результат |
|---|---|
| `project1/schema.sql` → `procedures.sql` → `seed.sql` | виконано без помилок |
| повторний запуск `project1/seed.sql` | кількість записів не змінилася (2 покупці, 2 замовлення, 4 позиції, 2 акції) |
| `project1/queries.sql`, негативний сценарій | `Недопустимий перехід статусу: Submitted -> Shipped` (помилка 51033), `UPDATE` не виконано |
| `project1/queries.sql`, позитивний сценарій | `Submitted → AwaitingValidation → StockConfirmed → Paid → Shipped`, історія записана |
| скасування після відвантаження | відхилено помилкою 51033 |
| `project2/schema.sql` → `seed.sql` (двічі) | 6 товарів, 9 категорій, 8 зв'язків M:N, 7 зображень; 6 FK — усі всередині бази |
| `project3/init.js` → `seed.js` (двічі) | 3 відгуки, 1 обговорення, 2 повідомлення, 2 автори — без дублікатів |
| `project3/queries.js` | embedding, `$lookup`, гібрид, агрегації та повнотекстовий пошук повертають дані |

> Скрипти SQL починаються з `SET QUOTED_IDENTIFIER ON` — це обов'язково для
> фільтрованих індексів та індексів з обчислюваними стовпцями при запуску
> через `sqlcmd`.
