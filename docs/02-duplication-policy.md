# Крок 2. Таблиця політики дублювання даних і узгодженості

Між базами **немає FOREIGN KEY**. Поле-посилання (`ProductId`, `CustomerId`, …) —
звичайний стовпець/поле без обмеження; цілісність перевіряє прикладний код.

Два допустимі режими дублювання:

* **Знімок (snapshot)** — значення фіксується на момент події й **свідомо не
  оновлюється** (ціна та назва товару в позиції замовлення — як `OrderItem` в
  Microsoft eShop).
* **Копія для читання (read replica)** — оновлюється **подіями від сервісу-власника**
  (eventual consistency, інтеграційні події — Лаб. 08).

Заборонено: дві копії, які незалежно редагуються в різних сервісах без
визначеного власника (**dual write**).

## Політика дублювання

| № | Поле | Де зберігається (споживач) | Джерело (власник даних) | Тип | Політика узгодженості |
|---|------|---------------------------|-------------------------|-----|------------------------|
| 1 | `ProductId` | `Ordering.OrderItems.ProductId`, `Ordering.CatalogProductsReplica.Id` | `Catalog.Products.Id` | посилання | той самий Id, що в БД Каталогу; **без FK**, валідація в коді через Catalog API |
| 2 | `ProductName` | `Ordering.OrderItems.ProductName` | `Catalog.Products.Name` | знімок | фіксується в момент оформлення замовлення і **ніколи не оновлюється** — у чеку має лишатися назва на момент покупки |
| 3 | `UnitPrice` | `Ordering.OrderItems.UnitPrice` | `Catalog.Products.Price` | знімок | фіксується в момент оформлення; зміна ціни в Каталозі не змінює вже оформлені замовлення |
| 4 | `Name`, `Price`, `Sku`, `IsActive` | `Ordering.CatalogProductsReplica` | `Catalog.Products` | копія для читання | оновлюється подією `ProductChanged` від сервісу Каталогу (eventual consistency); сервіс Замовлень **ніколи не редагує** ці поля |
| 5 | `BrandName` | `Ordering.CatalogProductsReplica.BrandName` | `Catalog.Brands.Name` | копія для читання | денормалізація в тій самій події `ProductChanged` |
| 6 | `CustomerId` | `Reviews.reviews.author.customerId` | `Ordering.Customers.Id` | посилання | лише ідентифікатор; без FK |
| 7 | `displayName` | `Reviews.reviews.author.displayName`, `Reviews.reviewers.displayName` | `Ordering.Customers.FullName` | копія для читання | оновлюється подією `CustomerRenamed`; у старих відгуках допускається відставання |
| 8 | `productId` | `Reviews.reviews.productId`, `Reviews.discussions.productId` | `Catalog.Products.Id` | посилання | без FK; «битий» Id відсіює модерація |
| 9 | `productName` | `Reviews.reviews.productName` | `Catalog.Products.Name` | копія для читання | денормалізовано заради читання списку відгуків без виклику Каталогу; оновлюється подією `ProductChanged` |
| 10 | `AverageRating`, `ReviewsCount` | `Catalog.Products.AverageRating`, `Catalog.Products.ReviewsCount` | `Reviews.reviews` (агрегація) | копія для читання | перераховується сервісом Відгуків і надсилається подією `ProductRatingRecalculated`; Каталог лише приймає значення |

## Пари сервісів, що взаємодіють

| Пара | Напрям | Рядки таблиці |
|---|---|---|
| Каталог → Замовлення | `ProductChanged` | 1, 2, 3, 4, 5 |
| Замовлення → Відгуки | `CustomerRenamed`, `OrderPaid` (право залишити відгук) | 6, 7 |
| Каталог → Відгуки | `ProductChanged` | 8, 9 |
| Відгуки → Каталог | `ProductRatingRecalculated` | 10 |

## Перевірка

```sql
-- у кожній SQL-базі: жодного FK за межі цієї бази
SELECT * FROM sys.foreign_keys;
```
