SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

/* =====================================================================
   Проєкт №1 — перевірочні запити (CRUD, пошук, пагінація, транзакції).
   Виконувати після schema.sql → procedures.sql → seed.sql.
   ===================================================================== */
USE ElectroShop_Ordering;
GO

/* --- 0. САМОПЕРЕВІРКА: жодного FK за межі цієї бази ------------------ */
SELECT name, OBJECT_NAME(parent_object_id) AS FromTable,
       OBJECT_NAME(referenced_object_id)   AS ToTable
FROM   sys.foreign_keys;          -- усі посилання — всередині ElectroShop_Ordering
GO

/* --- 1. READ: зведення замовлень + пагінація ------------------------- */
SELECT * FROM ord.vw_OrderSummary
ORDER  BY OrderDate DESC
OFFSET 0 ROWS FETCH NEXT 10 ROWS ONLY;
GO

/* --- 2. READ: агрегат замовлення (3 результуючі набори) -------------- */
DECLARE @id BIGINT = (SELECT MIN(Id) FROM ord.Orders);
EXEC ord.usp_Order_GetById @OrderId = @id;
GO

/* --- 3. Пошук: замовлення клієнта з певним статусом (під IX_Orders_Customer_Status_Date) */
SELECT o.OrderNumber, o.OrderDate, o.TotalAmount
FROM   ord.Orders o
JOIN   ord.OrderStatuses s ON s.Id = o.StatusId
WHERE  o.CustomerId = 1 AND s.Code = N'Paid' AND o.IsDeleted = 0
ORDER  BY o.OrderDate DESC;
GO

/* --- 4. CREATE: нове замовлення в транзакції ------------------------- */
DECLARE @newOrder BIGINT;
EXEC ord.usp_Order_Create
     @CustomerId = 1,
     @ItemsJson  = N'[{"productId":4,"quantity":1}]',
     @OrderId    = @newOrder OUTPUT;
SELECT @newOrder AS NewOrderId;
GO

/* --- 5. НЕГАТИВНИЙ СЦЕНАРІЙ: недопустимий перехід статусу ------------
   «Відвантажити» щойно створене (неоплачене) замовлення.
   Очікуваний результат: керована помилка 51033, UPDATE не виконується. */
BEGIN TRY
    DECLARE @bad BIGINT = (SELECT MAX(Id) FROM ord.Orders);
    EXEC ord.usp_Order_ChangeStatus @OrderId = @bad, @NewStatus = N'Shipped';
    PRINT N'ПОМИЛКА ТЕСТУ: перехід мав бути відхилений!';
END TRY
BEGIN CATCH
    PRINT CONCAT(N'OK, керована помилка ', ERROR_NUMBER(), N': ', ERROR_MESSAGE());
END CATCH
GO

/* --- 6. ПОЗИТИВНИЙ СЦЕНАРІЙ: дозволений ланцюжок переходів ----------- */
DECLARE @ok BIGINT = (SELECT MAX(Id) FROM ord.Orders);
EXEC ord.usp_Order_ChangeStatus @OrderId = @ok, @NewStatus = N'AwaitingValidation';
EXEC ord.usp_Order_ChangeStatus @OrderId = @ok, @NewStatus = N'StockConfirmed';
EXEC ord.usp_Order_ChangeStatus @OrderId = @ok, @NewStatus = N'Paid';
EXEC ord.usp_Order_ChangeStatus @OrderId = @ok, @NewStatus = N'Shipped';

SELECT h.ChangedAt, f.Code AS FromStatus, t.Code AS ToStatus
FROM   ord.OrderStatusHistory h
LEFT   JOIN ord.OrderStatuses f ON f.Id = h.FromStatusId
JOIN   ord.OrderStatuses t      ON t.Id = h.ToStatusId
WHERE  h.OrderId = @ok
ORDER  BY h.ChangedAt;
GO

/* --- 7. Скасування після оплати має бути відхилено ------------------- */
BEGIN TRY
    DECLARE @paid BIGINT = (SELECT MAX(Id) FROM ord.Orders);
    EXEC ord.usp_Order_ChangeStatus @OrderId = @paid, @NewStatus = N'Cancelled';
    PRINT N'ПОМИЛКА ТЕСТУ: скасування оплаченого мало бути відхилено!';
END TRY
BEGIN CATCH
    PRINT CONCAT(N'OK, керована помилка ', ERROR_NUMBER(), N': ', ERROR_MESSAGE());
END CATCH
GO

/* --- 8. Поле-знімок: ціна в замовленні не змінюється за каталогом ----- */
UPDATE ord.CatalogProductsReplica SET Price = Price * 2, SyncedAt = SYSUTCDATETIME() WHERE Id = 1;

SELECT i.ProductId, i.ProductName, i.UnitPrice AS SnapshotPrice, p.Price AS CatalogPriceNow
FROM   ord.OrderItems i
JOIN   ord.CatalogProductsReplica p ON p.Id = i.ProductId
WHERE  i.ProductId = 1;            -- SnapshotPrice лишився старим — так і має бути
GO

/* --- 9. Перевірка індексів і обмежень -------------------------------- */
SELECT t.name AS TableName, i.name AS IndexName, i.type_desc, i.is_unique, i.filter_definition
FROM   sys.indexes i JOIN sys.tables t ON t.object_id = i.object_id
WHERE  i.name IS NOT NULL
ORDER  BY t.name, i.name;

SELECT name, type_desc FROM sys.check_constraints ORDER BY name;
GO
