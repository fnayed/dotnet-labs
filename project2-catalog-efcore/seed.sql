SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

/* =====================================================================
   Проєкт №2 — ІДЕМПОТЕНТНИЙ seed довідникових і демонстраційних даних.
   Id товарів збігаються з ord.CatalogProductsReplica у Проєкті №1.
   Повторний запуск не створює дублікатів.
   ===================================================================== */
USE ElectroShop_Catalog;
GO
SET XACT_ABORT ON;
SET NOCOUNT ON;
GO

/* --- Бренди (довідникові дані) --------------------------------------- */
MERGE cat.Brands AS t
USING (VALUES (N'Lenta',  N'Україна'),
              (N'Nordic', N'Польща'),
              (N'Kinex',  N'Чехія')) AS s (Name, Country)
   ON t.Name = s.Name
WHEN NOT MATCHED BY TARGET THEN INSERT (Name, Country) VALUES (s.Name, s.Country);
GO

/* --- Категорії: спершу кореневі, потім дочірні ------------------------ */
MERGE cat.Categories AS t
USING (VALUES (N'Комп''ютерна техніка', N'computers'),
              (N'Аудіо',               N'audio'),
              (N'Аксесуари',           N'accessories')) AS s (Name, Slug)
   ON t.Slug = s.Slug
WHEN NOT MATCHED BY TARGET THEN INSERT (Name, Slug) VALUES (s.Name, s.Slug);
GO

MERGE cat.Categories AS t
USING (SELECT v.Name, v.Slug, p.Id AS ParentId
       FROM  (VALUES (N'Ноутбуки',   N'laptops',    N'computers'),
                     (N'Монітори',   N'monitors',   N'computers'),
                     (N'Смартфони',  N'phones',     N'computers'),
                     (N'Навушники',  N'headphones', N'audio'),
                     (N'Клавіатури', N'keyboards',  N'accessories'),
                     (N'Накопичувачі', N'storage',  N'accessories')) AS v (Name, Slug, ParentSlug)
       JOIN  cat.Categories p ON p.Slug = v.ParentSlug) AS s
   ON t.Slug = s.Slug
WHEN NOT MATCHED BY TARGET
     THEN INSERT (Name, Slug, ParentCategoryId) VALUES (s.Name, s.Slug, s.ParentId);
GO

/* --- Товари (IDENTITY_INSERT, щоб Id збігалися з реплікою Замовлень) --- */
SET IDENTITY_INSERT cat.Products ON;

MERGE cat.Products AS t
USING (SELECT v.Id, v.Sku, v.Name, v.Price, v.Stock, b.Id AS BrandId, v.IsActive
       FROM  (VALUES
                (CAST(1 AS BIGINT), N'NB-X15-16-512', N'Ноутбук X15 16/512',       CAST(42999.00 AS DECIMAL(18,2)), 12, N'Lenta',  CAST(1 AS BIT)),
                (2, N'PH-A54-8-256',  N'Смартфон A54 8/256',       18499.00, 30, N'Nordic', 1),
                (3, N'HD-Q35-BT',     N'Навушники Q35 Bluetooth',   4299.00, 55, N'Nordic', 1),
                (4, N'MN-27-QHD',     N'Монітор 27" QHD 165 Hz',   11250.00,  8, N'Lenta',  1),
                (5, N'KB-MECH-RGB',   N'Клавіатура механічна RGB',  2399.00, 40, N'Kinex',  1),
                (6, N'SSD-1TB-NVME',  N'SSD 1 ТБ NVMe',             3150.00,  0, N'Kinex',  0)
              ) AS v (Id, Sku, Name, Price, Stock, BrandName, IsActive)
       JOIN  cat.Brands b ON b.Name = v.BrandName) AS s
   ON t.Id = s.Id
WHEN MATCHED AND (t.Name <> s.Name OR t.Price <> s.Price OR t.StockQuantity <> s.Stock)
     THEN UPDATE SET Name = s.Name, Price = s.Price, StockQuantity = s.Stock,
                     UpdatedAt = SYSUTCDATETIME(), UpdatedBy = SUSER_SNAME()
WHEN NOT MATCHED BY TARGET
     THEN INSERT (Id, Sku, Name, Price, StockQuantity, BrandId, IsActive)
          VALUES (s.Id, s.Sku, s.Name, s.Price, s.Stock, s.BrandId, s.IsActive);

SET IDENTITY_INSERT cat.Products OFF;
GO

/* --- 1:1 характеристики ------------------------------------------------ */
MERGE cat.ProductDetails AS t
USING (VALUES
        (CAST(1 AS BIGINT), N'Ігровий ноутбук 15.6" з IPS-матрицею.', 2100, CAST(24 AS TINYINT), N'{"cpu":"Ryzen 7","ram":"16GB","ssd":"512GB"}'),
        (2, N'Смартфон з AMOLED-екраном 6.4".',                        198, 12, N'{"screen":"6.4 AMOLED","battery":"5000mAh"}'),
        (3, N'Бездротові навушники з шумозаглушенням.',                250, 12, N'{"anc":true,"playtime":"30h"}'),
        (4, N'Монітор 27" 165 Гц для ігор.',                          5400, 24, N'{"refresh":"165Hz","panel":"IPS"}'),
        (5, N'Механічна клавіатура з RGB-підсвіткою.',                 980, 12, N'{"switches":"Red","layout":"UA/EN"}'),
        (6, N'NVMe-накопичувач 1 ТБ, PCIe 4.0.',                        10, 36, N'{"read":"7000MB/s"}')
      ) AS s (ProductId, Description, WeightGrams, WarrantyMon, SpecsJson)
   ON t.ProductId = s.ProductId
WHEN NOT MATCHED BY TARGET
     THEN INSERT (ProductId, Description, WeightGrams, WarrantyMon, SpecsJson)
          VALUES (s.ProductId, s.Description, s.WeightGrams, s.WarrantyMon, s.SpecsJson);
GO

/* --- 1:N зображення ---------------------------------------------------- */
MERGE cat.ProductImages AS t
USING (VALUES
        (CAST(1 AS BIGINT), N'https://cdn.electroshop.ua/p/1/main.webp', N'Ноутбук X15',  0, CAST(1 AS BIT)),
        (1, N'https://cdn.electroshop.ua/p/1/side.webp', N'Ноутбук X15 збоку', 1, 0),
        (2, N'https://cdn.electroshop.ua/p/2/main.webp', N'Смартфон A54',      0, 1),
        (3, N'https://cdn.electroshop.ua/p/3/main.webp', N'Навушники Q35',     0, 1),
        (4, N'https://cdn.electroshop.ua/p/4/main.webp', N'Монітор 27"',       0, 1),
        (5, N'https://cdn.electroshop.ua/p/5/main.webp', N'Клавіатура RGB',    0, 1),
        (6, N'https://cdn.electroshop.ua/p/6/main.webp', N'SSD 1 ТБ',          0, 1)
      ) AS s (ProductId, Url, Alt, SortOrder, IsPrimary)
   ON t.ProductId = s.ProductId AND t.Url = s.Url
WHEN NOT MATCHED BY TARGET
     THEN INSERT (ProductId, Url, Alt, SortOrder, IsPrimary)
          VALUES (s.ProductId, s.Url, s.Alt, s.SortOrder, s.IsPrimary);
GO

/* --- M:N з власними полями --------------------------------------------- */
MERGE cat.ProductCategories AS t
USING (SELECT v.ProductId, c.Id AS CategoryId, v.IsPrimary, v.SortOrder
       FROM  (VALUES
                (CAST(1 AS BIGINT), N'laptops',    CAST(1 AS BIT), 0),
                (1, N'computers',  0, 1),
                (2, N'phones',     1, 0),
                (3, N'headphones', 1, 0),
                (3, N'accessories',0, 2),
                (4, N'monitors',   1, 0),
                (5, N'keyboards',  1, 0),
                (6, N'storage',    1, 0)
              ) AS v (ProductId, Slug, IsPrimary, SortOrder)
       JOIN  cat.Categories c ON c.Slug = v.Slug) AS s
   ON t.ProductId = s.ProductId AND t.CategoryId = s.CategoryId
WHEN NOT MATCHED BY TARGET
     THEN INSERT (ProductId, CategoryId, IsPrimary, SortOrder)
          VALUES (s.ProductId, s.CategoryId, s.IsPrimary, s.SortOrder);
GO

PRINT N'seed.sql: каталог заповнено (повторний запуск безпечний).';
GO

/* --- Перевірочні запити ------------------------------------------------ */
SELECT * FROM sys.foreign_keys;        -- жодного посилання за межі бази
SELECT * FROM cat.vw_ProductCard ORDER BY Price DESC;

-- M:N з власним полем: коли товар додали в категорію
SELECT p.Name, c.Name AS Category, pc.AddedAt, pc.IsPrimary
FROM   cat.ProductCategories pc
JOIN   cat.Products p   ON p.Id = pc.ProductId
JOIN   cat.Categories c ON c.Id = pc.CategoryId
ORDER  BY p.Name, pc.SortOrder;
GO
