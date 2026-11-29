/* =====================================================================
   Проєкт №1 — збережувані процедури (6 шт.)
   1. ord.usp_Customer_Upsert        — CRUD (створення/оновлення покупця + профіль)
   2. ord.usp_Customer_SoftDelete    — CRUD (м'яке видалення з перевіркою)
   3. ord.usp_Order_Create           — бізнес-операція в транзакції (знімки цін)
   4. ord.usp_Order_GetById          — читання агрегату
   5. ord.usp_Order_ChangeStatus     — ТРАНЗАКЦІЙНА зміна статусу з перевіркою переходу
   6. ord.usp_Order_ApplyPromotion   — бізнес-операція M:N у транзакції
   ===================================================================== */
USE ElectroShop_Ordering;
GO
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

/* ---------------------------------------------------------------- 1 */
CREATE OR ALTER PROCEDURE ord.usp_Customer_Upsert
    @CustomerId      BIGINT        = NULL OUTPUT,
    @Email           NVARCHAR(256),
    @FullName        NVARCHAR(200),
    @Phone           NVARCHAR(32)  = NULL,
    @ShippingAddress NVARCHAR(400),
    @City            NVARCHAR(100),
    @PostalCode      NVARCHAR(16)  = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;                      -- будь-яка помилка відкочує транзакцію

    BEGIN TRY
        BEGIN TRANSACTION;

        SELECT @CustomerId = Id
        FROM   ord.Customers WITH (UPDLOCK, HOLDLOCK)   -- блокує рядок/діапазон до кінця транзакції
        WHERE  Email = @Email AND IsDeleted = 0;

        IF @CustomerId IS NULL
        BEGIN
            INSERT INTO ord.Customers (Email, FullName)
            VALUES (@Email, @FullName);

            SET @CustomerId = SCOPE_IDENTITY();

            INSERT INTO ord.CustomerProfiles (CustomerId, Phone, ShippingAddress, City, PostalCode)
            VALUES (@CustomerId, @Phone, @ShippingAddress, @City, @PostalCode);
        END
        ELSE
        BEGIN
            UPDATE ord.Customers
            SET    FullName  = @FullName,
                   UpdatedAt = SYSUTCDATETIME(),
                   UpdatedBy = SUSER_SNAME()
            WHERE  Id = @CustomerId;

            UPDATE ord.CustomerProfiles
            SET    Phone           = @Phone,
                   ShippingAddress = @ShippingAddress,
                   City            = @City,
                   PostalCode      = @PostalCode,
                   UpdatedAt       = SYSUTCDATETIME(),
                   UpdatedBy       = SUSER_SNAME()
            WHERE  CustomerId = @CustomerId;
        END

        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END
GO

/* ---------------------------------------------------------------- 2 */
CREATE OR ALTER PROCEDURE ord.usp_Customer_SoftDelete
    @CustomerId BIGINT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    IF NOT EXISTS (SELECT 1 FROM ord.Customers WHERE Id = @CustomerId AND IsDeleted = 0)
        THROW 51010, N'Покупця не знайдено або його вже видалено.', 1;

    -- не можна «видаляти» покупця з незавершеними замовленнями
    IF EXISTS (SELECT 1
               FROM   ord.Orders o
               JOIN   ord.OrderStatuses s ON s.Id = o.StatusId
               WHERE  o.CustomerId = @CustomerId AND o.IsDeleted = 0 AND s.IsFinal = 0)
        THROW 51011, N'У покупця є незавершені замовлення — видалення заборонено.', 1;

    UPDATE ord.Customers
    SET    IsDeleted = 1,
           UpdatedAt = SYSUTCDATETIME(),
           UpdatedBy = SUSER_SNAME()
    WHERE  Id = @CustomerId;
END
GO

/* ---------------------------------------------------------------- 3
   Створення замовлення у явній транзакції.
   @Items — TVP не використовуємо задля простоти виклику з Dapper:
   позиції приходять як JSON [{"productId":1,"quantity":2}, ...].
   Ціна й назва беруться з ЛОКАЛЬНОЇ КОПІЇ каталогу і фіксуються ЗНІМКОМ.
*/
CREATE OR ALTER PROCEDURE ord.usp_Order_Create
    @CustomerId BIGINT,
    @ItemsJson  NVARCHAR(MAX),
    @OrderId    BIGINT = NULL OUTPUT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    BEGIN TRY
        BEGIN TRANSACTION;

        IF NOT EXISTS (SELECT 1 FROM ord.Customers WHERE Id = @CustomerId AND IsDeleted = 0)
            THROW 51020, N'Покупця не знайдено.', 1;

        DECLARE @Items TABLE (ProductId BIGINT PRIMARY KEY, Quantity INT NOT NULL);

        INSERT INTO @Items (ProductId, Quantity)
        SELECT j.ProductId, SUM(j.Quantity)
        FROM   OPENJSON(@ItemsJson)
               WITH (ProductId BIGINT N'$.productId', Quantity INT N'$.quantity') AS j
        GROUP BY j.ProductId;

        IF NOT EXISTS (SELECT 1 FROM @Items)
            THROW 51021, N'Замовлення не може бути порожнім.', 1;

        IF EXISTS (SELECT 1 FROM @Items WHERE Quantity <= 0)
            THROW 51022, N'Кількість товару має бути більшою за нуль.', 1;

        -- товари мають бути у локальній копії каталогу й бути активними
        IF EXISTS (SELECT 1
                   FROM   @Items i
                   LEFT   JOIN ord.CatalogProductsReplica p ON p.Id = i.ProductId AND p.IsActive = 1
                   WHERE  p.Id IS NULL)
            THROW 51023, N'Один або кілька товарів відсутні в локальній копії каталогу або неактивні.', 1;

        DECLARE @Address NVARCHAR(400) =
            (SELECT ShippingAddress FROM ord.CustomerProfiles WHERE CustomerId = @CustomerId);

        INSERT INTO ord.Orders (OrderNumber, CustomerId, StatusId, ShippingAddress, TotalAmount)
        VALUES (CONCAT(N'ORD-', FORMAT(SYSUTCDATETIME(), N'yyyyMMddHHmmssfff')),
                @CustomerId, 1, ISNULL(@Address, N'—'), 0);

        SET @OrderId = SCOPE_IDENTITY();

        INSERT INTO ord.OrderItems (OrderId, ProductId, ProductName, UnitPrice, Quantity)
        SELECT @OrderId, p.Id, p.Name, p.Price, i.Quantity   -- ЗНІМОК назви та ціни
        FROM   @Items i
        JOIN   ord.CatalogProductsReplica p ON p.Id = i.ProductId;

        UPDATE o
        SET    o.TotalAmount = x.Total
        FROM   ord.Orders o
        CROSS  APPLY (SELECT SUM(LineTotal) AS Total FROM ord.OrderItems WHERE OrderId = @OrderId) x
        WHERE  o.Id = @OrderId;

        INSERT INTO ord.OrderStatusHistory (OrderId, FromStatusId, ToStatusId, Reason)
        VALUES (@OrderId, NULL, 1, N'Замовлення створено');

        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END
GO

/* ---------------------------------------------------------------- 4 */
CREATE OR ALTER PROCEDURE ord.usp_Order_GetById
    @OrderId BIGINT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT * FROM ord.vw_OrderSummary WHERE Id = @OrderId;

    SELECT Id, ProductId, ProductName, UnitPrice, Quantity, LineTotal
    FROM   ord.OrderItems
    WHERE  OrderId = @OrderId
    ORDER  BY Id;

    SELECT p.Code, op.DiscountAmount, op.AppliedAt
    FROM   ord.OrderPromotions op
    JOIN   ord.Promotions p ON p.Id = op.PromotionId
    WHERE  op.OrderId = @OrderId;
END
GO

/* ---------------------------------------------------------------- 5
   НАЙВАЖЛИВІША ПРОЦЕДУРА: транзакційна зміна статусу.
   * явна транзакція + XACT_ABORT;
   * UPDLOCK блокує рядок замовлення до кінця транзакції;
   * недопустимий перехід (напр. Paid потрібен перед Shipped) завершується
     КЕРОВАНОЮ помилкою (THROW), дія не виконується;
   * підтримує оптимістичну конкурентність через необов'язковий @RowVer.
*/
CREATE OR ALTER PROCEDURE ord.usp_Order_ChangeStatus
    @OrderId      BIGINT,
    @NewStatus    NVARCHAR(30),
    @Reason       NVARCHAR(400) = NULL,
    @ExpectedRowVer BINARY(8)   = NULL     -- NULL = не перевіряти версію
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;                     -- будь-яка помилка відкочує транзакцію

    BEGIN TRY
        BEGIN TRANSACTION;

        DECLARE @CurrentStatusId TINYINT, @CurrentCode NVARCHAR(30), @RowVer BINARY(8);

        SELECT @CurrentStatusId = o.StatusId,
               @RowVer          = o.RowVer
        FROM   ord.Orders o WITH (UPDLOCK, ROWLOCK)      -- блокує рядок до кінця транзакції
        WHERE  o.Id = @OrderId AND o.IsDeleted = 0;

        IF @CurrentStatusId IS NULL
            THROW 51030, N'Замовлення не знайдено.', 1;

        IF @ExpectedRowVer IS NOT NULL AND @RowVer <> @ExpectedRowVer
            THROW 51031, N'Замовлення змінено іншим користувачем (конфлікт конкурентності).', 1;

        DECLARE @NewStatusId TINYINT =
            (SELECT Id FROM ord.OrderStatuses WHERE Code = @NewStatus);

        IF @NewStatusId IS NULL
            THROW 51032, N'Невідомий статус замовлення.', 1;

        SELECT @CurrentCode = Code FROM ord.OrderStatuses WHERE Id = @CurrentStatusId;

        -- ПЕРЕВІРКА ДОПУСТИМОСТІ ПЕРЕХОДУ
        IF NOT EXISTS (SELECT 1 FROM ord.OrderStatusTransitions
                       WHERE FromStatusId = @CurrentStatusId AND ToStatusId = @NewStatusId)
        BEGIN
            DECLARE @msg NVARCHAR(200) =
                CONCAT(N'Недопустимий перехід статусу: ', @CurrentCode, N' -> ', @NewStatus, N'.');
            THROW 51033, @msg, 1;          -- керована помилка, дія НЕ виконується
        END

        -- додаткове бізнес-правило: відвантажити можна лише оплачене
        IF @NewStatus = N'Shipped'
           AND NOT EXISTS (SELECT 1 FROM ord.Orders WHERE Id = @OrderId AND PaidAt IS NOT NULL)
            THROW 51034, N'Не можна відвантажити неоплачене замовлення.', 1;

        UPDATE ord.Orders
        SET    StatusId  = @NewStatusId,
               PaidAt    = CASE WHEN @NewStatus = N'Paid'    THEN SYSUTCDATETIME() ELSE PaidAt    END,
               ShippedAt = CASE WHEN @NewStatus = N'Shipped' THEN SYSUTCDATETIME() ELSE ShippedAt END,
               UpdatedAt = SYSUTCDATETIME(),
               UpdatedBy = SUSER_SNAME()
        WHERE  Id = @OrderId;

        INSERT INTO ord.OrderStatusHistory (OrderId, FromStatusId, ToStatusId, Reason)
        VALUES (@OrderId, @CurrentStatusId, @NewStatusId, @Reason);

        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END
GO

/* ---------------------------------------------------------------- 6 */
CREATE OR ALTER PROCEDURE ord.usp_Order_ApplyPromotion
    @OrderId       BIGINT,
    @PromotionCode NVARCHAR(32)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    BEGIN TRY
        BEGIN TRANSACTION;

        DECLARE @StatusId TINYINT, @Total DECIMAL(18,2);

        SELECT @StatusId = StatusId, @Total = TotalAmount
        FROM   ord.Orders WITH (UPDLOCK, ROWLOCK)
        WHERE  Id = @OrderId AND IsDeleted = 0;

        IF @StatusId IS NULL
            THROW 51040, N'Замовлення не знайдено.', 1;

        IF EXISTS (SELECT 1 FROM ord.Orders WHERE Id = @OrderId AND PaidAt IS NOT NULL)
            THROW 51041, N'Акцію не можна застосувати до оплаченого замовлення.', 1;

        DECLARE @PromotionId INT, @Pct DECIMAL(5,2);

        SELECT @PromotionId = Id, @Pct = DiscountPct
        FROM   ord.Promotions
        WHERE  Code = @PromotionCode
          AND  IsDeleted = 0
          AND  CAST(SYSUTCDATETIME() AS DATE) BETWEEN ValidFrom AND ValidTo;

        IF @PromotionId IS NULL
            THROW 51042, N'Акція не знайдена або недійсна на поточну дату.', 1;

        IF EXISTS (SELECT 1 FROM ord.OrderPromotions WHERE OrderId = @OrderId AND PromotionId = @PromotionId)
            THROW 51043, N'Цю акцію вже застосовано до замовлення.', 1;

        DECLARE @Discount DECIMAL(18,2) = ROUND(@Total * @Pct / 100.0, 2);

        INSERT INTO ord.OrderPromotions (OrderId, PromotionId, DiscountAmount)
        VALUES (@OrderId, @PromotionId, @Discount);

        UPDATE ord.Orders
        SET    DiscountAmount = (SELECT SUM(DiscountAmount) FROM ord.OrderPromotions WHERE OrderId = @OrderId),
               UpdatedAt      = SYSUTCDATETIME(),
               UpdatedBy      = SUSER_SNAME()
        WHERE  Id = @OrderId;

        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH
END
GO

PRINT N'procedures.sql: 6 збережуваних процедур створено.';
GO
