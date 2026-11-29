# Проєкт №2 — модель EF Core (Code First + Fluent API)

Схема спроєктована так, щоб її можна було один-в-один описати Code First і
згенерувати міграцією (`dotnet ef migrations add InitialCatalog`). Реалізація —
Лаб. 03; тут наведено цільову конфігурацію.

## Сутності (6)

| Сутність | PK | Зв'язки |
|---|---|---|
| `Brand` | `int` IDENTITY | 1:N → `Product` |
| `Category` | `int` IDENTITY | 1:N сама на себе (`ParentCategoryId`), M:N ↔ `Product` |
| `Product` | `long` IDENTITY | N:1 → `Brand`; 1:1 ↔ `ProductDetails`; 1:N → `ProductImage`; M:N ↔ `Category` |
| `ProductDetails` | `long` = FK `ProductId` | 1:1 ↔ `Product` |
| `ProductImage` | `long` IDENTITY | N:1 → `Product` |
| `ProductCategory` | складений (`ProductId`, `CategoryId`) | проміжна сутність M:N **з власними полями** `AddedAt`, `AddedBy`, `IsPrimary`, `SortOrder` |

## Вибір первинного ключа

`BIGINT IDENTITY` / `INT IDENTITY`: записи створює лише сервіс Каталогу,
послідовний ключ дає компактний кластерний індекс. `GUID` обирали б, якби
ідентифікатори генерувалися офлайн-клієнтами або в кількох інсталяціях
одночасно (тоді `NEWSEQUENTIALID()` як DEFAULT, щоб уникнути фрагментації).

## Ключові фрагменти Fluent API

```csharp
// 1:1 — PK залежної сутності є водночас FK
modelBuilder.Entity<ProductDetails>(b =>
{
    b.ToTable("ProductDetails", "cat");
    b.HasKey(d => d.ProductId);
    b.HasOne(d => d.Product)
     .WithOne(p => p.Details)
     .HasForeignKey<ProductDetails>(d => d.ProductId)
     .OnDelete(DeleteBehavior.Cascade);       // частина агрегату «Товар»
    b.ToTable(t => t.HasCheckConstraint("CK_ProductDetails_Weight", "WeightGrams IS NULL OR WeightGrams > 0"));
});

// 1:N — FK на боці «багатьох»
modelBuilder.Entity<Product>(b =>
{
    b.ToTable("Products", "cat");
    b.Property(p => p.Price).HasPrecision(18, 2);
    b.Property(p => p.RowVer).IsRowVersion();                 // оптимістична конкурентність
    b.HasQueryFilter(p => !p.IsDeleted);                      // м'яке видалення
    b.HasOne(p => p.Brand).WithMany(br => br.Products)
     .HasForeignKey(p => p.BrandId)
     .OnDelete(DeleteBehavior.Restrict);                      // бренд — довідник
    b.HasIndex(p => p.Sku).IsUnique().HasFilter("IsDeleted = 0");
    b.HasIndex(p => new { p.BrandId, p.Price })               // запит вітрини
     .IncludeProperties(p => new { p.Name, p.Sku, p.StockQuantity })
     .HasFilter("IsDeleted = 0 AND IsActive = 1");
    b.ToTable(t => t.HasCheckConstraint("CK_Products_Price", "Price > 0"));
});

// M:N з проміжною сутністю, що має ВЛАСНІ поля
modelBuilder.Entity<ProductCategory>(b =>
{
    b.ToTable("ProductCategories", "cat");
    b.HasKey(pc => new { pc.ProductId, pc.CategoryId });
    b.Property(pc => pc.AddedAt).HasDefaultValueSql("SYSUTCDATETIME()");
    b.HasOne(pc => pc.Product).WithMany(p => p.ProductCategories)
     .HasForeignKey(pc => pc.ProductId).OnDelete(DeleteBehavior.Cascade);
    b.HasOne(pc => pc.Category).WithMany(c => c.ProductCategories)
     .HasForeignKey(pc => pc.CategoryId).OnDelete(DeleteBehavior.Restrict);
    b.HasIndex(pc => new { pc.CategoryId, pc.SortOrder });
});

// Ієрархія категорій (1:N сама на себе)
modelBuilder.Entity<Category>()
    .HasOne(c => c.Parent).WithMany(c => c.Children)
    .HasForeignKey(c => c.ParentCategoryId)
    .OnDelete(DeleteBehavior.Restrict);

// Довідникові seed-дані (ідемпотентні за визначенням: EF порівнює за PK)
modelBuilder.Entity<Brand>().HasData(
    new Brand { Id = 1, Name = "Lenta",  Country = "Україна" },
    new Brand { Id = 2, Name = "Nordic", Country = "Польща"  },
    new Brand { Id = 3, Name = "Kinex",  Country = "Чехія"   });
```

## Міграції (Крок 7)

```bash
dotnet ef migrations add InitialCatalog -o Migrations
dotnet ef database update
dotnet ef migrations script -o catalog-migration.sql   # для промислового розгортання
```

Приклад наступної зміни структури: додавання поля `Products.Barcode` —
`dotnet ef migrations add AddProductBarcode`, опис змін у коментарі міграції.

## Поля з таблиці політики дублювання

* `Products.AverageRating`, `Products.ReviewsCount` — **копія для читання**,
  власник даних — сервіс Відгуків (MongoDB), оновлюється подією
  `ProductRatingRecalculated`. Каталог ці поля сам ніколи не обчислює.
* `Products.Id`, `Products.Name`, `Products.Price` — Каталог є **власником**;
  інші сервіси зберігають їх як знімок або копію для читання (див.
  [docs/02-duplication-policy.md](../docs/02-duplication-policy.md)).
