SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

/* =====================================================================
   Проєкт №1 — ІДЕМПОТЕНТНИЙ seed.
   Повторний запуск НЕ створює дублікатів: кожна вставка захищена
   перевіркою наявності (MERGE / IF NOT EXISTS).
   ===================================================================== */
USE ElectroShop_Ordering;
GO
SET XACT_ABORT ON;
SET NOCOUNT ON;
GO

/* 1. Довідник статусів (як OrderStatus в eShop) */
MERGE ord.OrderStatuses AS t
USING (VALUES (1, N'Submitted',          0),
              (2, N'AwaitingValidation', 0),
              (3, N'StockConfirmed',     0),
              (4, N'Paid',               0),
              (5, N'Shipped',            1),
              (6, N'Cancelled',          1)) AS s (Id, Code, IsFinal)
   ON t.Id = s.Id
WHEN MATCHED AND (t.Code <> s.Code OR t.IsFinal <> s.IsFinal)
     THEN UPDATE SET Code = s.Code, IsFinal = s.IsFinal
WHEN NOT MATCHED BY TARGET
     THEN INSERT (Id, Code, IsFinal) VALUES (s.Id, s.Code, s.IsFinal);
GO

/* 2. Допустимі переходи: Submitted → AwaitingValidation → StockConfirmed
      → Paid → Shipped; скасування (Cancelled) — лише ДО оплати. */
MERGE ord.OrderStatusTransitions AS t
USING (VALUES (1,2),(2,3),(3,4),(4,5),
              (1,6),(2,6),(3,6)) AS s (FromStatusId, ToStatusId)
   ON t.FromStatusId = s.FromStatusId AND t.ToStatusId = s.ToStatusId
WHEN NOT MATCHED BY TARGET
     THEN INSERT (FromStatusId, ToStatusId) VALUES (s.FromStatusId, s.ToStatusId);
GO

/* 3. Локальна копія довідника Каталогу.
      Id збігаються з Catalog.Products.Id (див. project2/seed.sql). */
MERGE ord.CatalogProductsReplica AS t
USING (VALUES
        (1, N'NB-X15-16-512', N'Ноутбук X15 16/512',        N'Lenta',   42999.00, 1),
        (2, N'PH-A54-8-256',  N'Смартфон A54 8/256',        N'Nordic',  18499.00, 1),
        (3, N'HD-Q35-BT',     N'Навушники Q35 Bluetooth',   N'Nordic',   4299.00, 1),
        (4, N'MN-27-QHD',     N'Монітор 27" QHD 165 Hz',    N'Lenta',   11250.00, 1),
        (5, N'KB-MECH-RGB',   N'Клавіатура механічна RGB',  N'Kinex',    2399.00, 1),
        (6, N'SSD-1TB-NVME',  N'SSD 1 ТБ NVMe',             N'Kinex',    3150.00, 0)
      ) AS s (Id, Sku, Name, BrandName, Price, IsActive)
   ON t.Id = s.Id
WHEN MATCHED AND (t.Name <> s.Name OR t.Price <> s.Price OR t.IsActive <> s.IsActive
                  OR ISNULL(t.BrandName, N'') <> ISNULL(s.BrandName, N'') OR t.Sku <> s.Sku)
     THEN UPDATE SET Sku = s.Sku, Name = s.Name, BrandName = s.BrandName,
                     Price = s.Price, IsActive = s.IsActive, SyncedAt = SYSUTCDATETIME()
WHEN NOT MATCHED BY TARGET
     THEN INSERT (Id, Sku, Name, BrandName, Price, IsActive)
          VALUES (s.Id, s.Sku, s.Name, s.BrandName, s.Price, s.IsActive);
GO

/* 4. Акції */
MERGE ord.Promotions AS t
USING (VALUES (N'WELCOME5',  N'Знижка новому покупцю',  5.00,  '2026-01-01', '2026-12-31'),
              (N'BLACK15',   N'Чорна п''ятниця',       15.00, '2026-11-01', '2026-12-05')
      ) AS s (Code, Description, DiscountPct, ValidFrom, ValidTo)
   ON t.Code = s.Code
WHEN NOT MATCHED BY TARGET
     THEN INSERT (Code, Description, DiscountPct, ValidFrom, ValidTo)
          VALUES (s.Code, s.Description, s.DiscountPct, s.ValidFrom, s.ValidTo);
GO

/* 5. Покупці + профілі (через процедуру — вона сама ідемпотентна за e-mail) */
DECLARE @c1 BIGINT, @c2 BIGINT;

EXEC ord.usp_Customer_Upsert
     @CustomerId = @c1 OUTPUT, @Email = N'olena.kovalenko@example.com',
     @FullName = N'Олена Коваленко', @Phone = N'+380671112233',
     @ShippingAddress = N'вул. Шевченка, 10, кв. 5', @City = N'Чернігів', @PostalCode = N'14000';

EXEC ord.usp_Customer_Upsert
     @CustomerId = @c2 OUTPUT, @Email = N'andrii.bondar@example.com',
     @FullName = N'Андрій Бондар', @Phone = N'+380502223344',
     @ShippingAddress = N'просп. Миру, 44, кв. 12', @City = N'Київ', @PostalCode = N'02000';

/* 6. Демонстраційні замовлення — створюються лише якщо у покупця їх ще немає */
DECLARE @o1 BIGINT, @o2 BIGINT;

IF NOT EXISTS (SELECT 1 FROM ord.Orders WHERE CustomerId = @c1)
BEGIN
    EXEC ord.usp_Order_Create
         @CustomerId = @c1,
         @ItemsJson  = N'[{"productId":1,"quantity":1},{"productId":3,"quantity":2}]',
         @OrderId    = @o1 OUTPUT;

    EXEC ord.usp_Order_ApplyPromotion @OrderId = @o1, @PromotionCode = N'WELCOME5';
    EXEC ord.usp_Order_ChangeStatus   @OrderId = @o1, @NewStatus = N'AwaitingValidation', @Reason = N'seed';
    EXEC ord.usp_Order_ChangeStatus   @OrderId = @o1, @NewStatus = N'StockConfirmed',     @Reason = N'seed';
    EXEC ord.usp_Order_ChangeStatus   @OrderId = @o1, @NewStatus = N'Paid',               @Reason = N'seed';
END

IF NOT EXISTS (SELECT 1 FROM ord.Orders WHERE CustomerId = @c2)
BEGIN
    EXEC ord.usp_Order_Create
         @CustomerId = @c2,
         @ItemsJson  = N'[{"productId":2,"quantity":1},{"productId":5,"quantity":1}]',
         @OrderId    = @o2 OUTPUT;
END
GO

PRINT N'seed.sql: дані завантажено (повторний запуск безпечний).';
GO
