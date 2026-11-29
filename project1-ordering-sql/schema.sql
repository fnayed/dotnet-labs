SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

/* =====================================================================
   Проєкт №1 — Контекст «Замовлення» (Ordering)
   СУБД: SQL Server 2019+        Доступ з коду: ADO.NET + Dapper (Лаб. 02)
   Файл: schema.sql — таблиці, ключі, обмеження, індекси, представлення.

   Принципи:
     * жодного FOREIGN KEY за межі цієї бази (ProductId — звичайний стовпець);
     * аудитні колонки + м'яке видалення + rowversion (оптимістична
       конкурентність) там, де можливий паралельний запис;
     * кожен індекс створено під конкретний запит (див. коментар над ним).
   ===================================================================== */

IF DB_ID(N'ElectroShop_Ordering') IS NULL
    EXEC(N'CREATE DATABASE ElectroShop_Ordering');
GO
USE ElectroShop_Ordering;
GO

IF SCHEMA_ID(N'ord') IS NULL EXEC(N'CREATE SCHEMA ord');
GO

/* ---------------------------------------------------------------------
   1. Покупці.  Вибір PK: BIGINT IDENTITY.
      Обґрунтування: рядки вставляє єдине джерело (сервіс Замовлень),
      послідовний ключ дає щільний кластерний індекс і менше сторінкових
      розщеплень, ніж випадковий GUID. GUID знадобився б, якби Id
      генерувався на клієнті або в кількох інсталяціях одночасно.
   --------------------------------------------------------------------- */
IF OBJECT_ID(N'ord.Customers', N'U') IS NULL
CREATE TABLE ord.Customers
(
    Id          BIGINT         IDENTITY(1,1) NOT NULL,
    Email       NVARCHAR(256)  NOT NULL,
    FullName    NVARCHAR(200)  NOT NULL,
    -- аудит
    CreatedAt   DATETIME2(3)   NOT NULL CONSTRAINT DF_Customers_CreatedAt DEFAULT SYSUTCDATETIME(),
    CreatedBy   NVARCHAR(100)  NOT NULL CONSTRAINT DF_Customers_CreatedBy DEFAULT SUSER_SNAME(),
    UpdatedAt   DATETIME2(3)   NULL,
    UpdatedBy   NVARCHAR(100)  NULL,
    IsDeleted   BIT            NOT NULL CONSTRAINT DF_Customers_IsDeleted DEFAULT (0),
    RowVer      ROWVERSION     NOT NULL,                     -- оптимістична конкурентність
    CONSTRAINT PK_Customers PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT CK_Customers_Email CHECK (Email LIKE N'%_@_%._%')
);
GO
-- UNIQUE на e-mail лише серед «живих» записів: м'яко видалений покупець
-- не блокує повторну реєстрацію з тією ж адресою.
IF IndexProperty(OBJECT_ID(N'ord.Customers'), N'UX_Customers_Email_Alive', N'IndexID') IS NULL
CREATE UNIQUE INDEX UX_Customers_Email_Alive
    ON ord.Customers (Email) WHERE IsDeleted = 0;         -- запит: вхід/пошук за e-mail
GO

/* ---------------------------------------------------------------------
   2. ЗВ'ЯЗОК 1:1 — профіль покупця.
      FK є водночас первинним ключем залежної таблиці.
      Каскад ON DELETE CASCADE доречний: профіль не існує без покупця.
   --------------------------------------------------------------------- */
IF OBJECT_ID(N'ord.CustomerProfiles', N'U') IS NULL
CREATE TABLE ord.CustomerProfiles
(
    CustomerId      BIGINT        NOT NULL,                  -- PK = FK  → 1:1
    Phone           NVARCHAR(32)  NULL,
    ShippingAddress NVARCHAR(400) NOT NULL,
    City            NVARCHAR(100) NOT NULL,
    PostalCode      NVARCHAR(16)  NULL,
    MarketingOptIn  BIT           NOT NULL CONSTRAINT DF_CustProfiles_Opt DEFAULT (0),
    CreatedAt       DATETIME2(3)  NOT NULL CONSTRAINT DF_CustProfiles_CreatedAt DEFAULT SYSUTCDATETIME(),
    CreatedBy       NVARCHAR(100) NOT NULL CONSTRAINT DF_CustProfiles_CreatedBy DEFAULT SUSER_SNAME(),
    UpdatedAt       DATETIME2(3)  NULL,
    UpdatedBy       NVARCHAR(100) NULL,
    RowVer          ROWVERSION    NOT NULL,
    CONSTRAINT PK_CustomerProfiles PRIMARY KEY CLUSTERED (CustomerId),
    CONSTRAINT FK_CustomerProfiles_Customers FOREIGN KEY (CustomerId)
        REFERENCES ord.Customers (Id) ON DELETE CASCADE,
    CONSTRAINT CK_CustomerProfiles_Phone CHECK (Phone IS NULL OR LEN(Phone) >= 9)
);
GO

/* ---------------------------------------------------------------------
   3. Довідник статусів (як OrderStatus в eShop) і таблиця ДОПУСТИМИХ
      ПЕРЕХОДІВ — на неї спирається транзакційна процедура зміни статусу.
   --------------------------------------------------------------------- */
IF OBJECT_ID(N'ord.OrderStatuses', N'U') IS NULL
CREATE TABLE ord.OrderStatuses
(
    Id        TINYINT       NOT NULL,
    Code      NVARCHAR(30)  NOT NULL,
    IsFinal   BIT           NOT NULL CONSTRAINT DF_OrderStatuses_IsFinal DEFAULT (0),
    CONSTRAINT PK_OrderStatuses PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT UQ_OrderStatuses_Code UNIQUE (Code)
);
GO

IF OBJECT_ID(N'ord.OrderStatusTransitions', N'U') IS NULL
CREATE TABLE ord.OrderStatusTransitions
(
    FromStatusId TINYINT NOT NULL,
    ToStatusId   TINYINT NOT NULL,
    CONSTRAINT PK_OrderStatusTransitions PRIMARY KEY CLUSTERED (FromStatusId, ToStatusId),
    CONSTRAINT FK_OST_From FOREIGN KEY (FromStatusId) REFERENCES ord.OrderStatuses (Id),
    CONSTRAINT FK_OST_To   FOREIGN KEY (ToStatusId)   REFERENCES ord.OrderStatuses (Id),
    CONSTRAINT CK_OST_NotSelf CHECK (FromStatusId <> ToStatusId)
);
GO

/* ---------------------------------------------------------------------
   4. ЛОКАЛЬНА КОПІЯ ДОВІДНИКА КАТАЛОГУ (рядки 4–5 політики дублювання).
      Id — той самий, що в БД Каталогу (НЕ IDENTITY, значення приходить
      ззовні). FK на іншу базу немає й бути не може.
      Оновлюється лише обробником події ProductChanged.
   --------------------------------------------------------------------- */
IF OBJECT_ID(N'ord.CatalogProductsReplica', N'U') IS NULL
CREATE TABLE ord.CatalogProductsReplica
(
    Id              BIGINT         NOT NULL,                 -- той самий Id, що в БД Каталогу
    Sku             NVARCHAR(64)   NOT NULL,
    Name            NVARCHAR(200)  NOT NULL,
    BrandName       NVARCHAR(100)  NULL,                     -- денормалізовано з Catalog.Brands
    Price           DECIMAL(18,2)  NOT NULL,
    IsActive        BIT            NOT NULL CONSTRAINT DF_CPR_IsActive DEFAULT (1),
    SourceVersion   BIGINT         NOT NULL CONSTRAINT DF_CPR_SourceVersion DEFAULT (0), -- номер події: захист від застарілих повідомлень
    SyncedAt        DATETIME2(3)   NOT NULL CONSTRAINT DF_CPR_SyncedAt DEFAULT SYSUTCDATETIME(),
    CONSTRAINT PK_CatalogProductsReplica PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT UQ_CatalogProductsReplica_Sku UNIQUE (Sku),
    CONSTRAINT CK_CatalogProductsReplica_Price CHECK (Price >= 0)
);
GO

/* ---------------------------------------------------------------------
   5. Замовлення. ЗВ'ЯЗОК 1:N — Customer → Orders.
      Каскаду НЕМАЄ свідомо: видалення покупця не повинно стирати історію
      замовлень (NO ACTION); покупець видаляється лише м'яко.
   --------------------------------------------------------------------- */
IF OBJECT_ID(N'ord.Orders', N'U') IS NULL
CREATE TABLE ord.Orders
(
    Id              BIGINT         IDENTITY(1,1) NOT NULL,
    OrderNumber     NVARCHAR(32)   NOT NULL,
    CustomerId      BIGINT         NOT NULL,                 -- FK у таблиці на боці «багатьох» → 1:N
    StatusId        TINYINT        NOT NULL CONSTRAINT DF_Orders_StatusId DEFAULT (1),
    OrderDate       DATETIME2(3)   NOT NULL CONSTRAINT DF_Orders_OrderDate DEFAULT SYSUTCDATETIME(),
    PaidAt          DATETIME2(3)   NULL,
    ShippedAt       DATETIME2(3)   NULL,
    ShippingAddress NVARCHAR(400)  NOT NULL,                 -- знімок адреси на момент оформлення
    TotalAmount     DECIMAL(18,2)  NOT NULL CONSTRAINT DF_Orders_Total DEFAULT (0),
    DiscountAmount  DECIMAL(18,2)  NOT NULL CONSTRAINT DF_Orders_Discount DEFAULT (0),
    CreatedAt       DATETIME2(3)   NOT NULL CONSTRAINT DF_Orders_CreatedAt DEFAULT SYSUTCDATETIME(),
    CreatedBy       NVARCHAR(100)  NOT NULL CONSTRAINT DF_Orders_CreatedBy DEFAULT SUSER_SNAME(),
    UpdatedAt       DATETIME2(3)   NULL,
    UpdatedBy       NVARCHAR(100)  NULL,
    IsDeleted       BIT            NOT NULL CONSTRAINT DF_Orders_IsDeleted DEFAULT (0),
    RowVer          ROWVERSION     NOT NULL,                 -- оптимістична конкурентність: менеджер і процес оплати пишуть у той самий рядок
    CONSTRAINT PK_Orders PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT UQ_Orders_OrderNumber UNIQUE (OrderNumber),
    CONSTRAINT FK_Orders_Customers FOREIGN KEY (CustomerId)
        REFERENCES ord.Customers (Id),                       -- без каскаду: історія важливіша
    CONSTRAINT FK_Orders_Statuses FOREIGN KEY (StatusId)
        REFERENCES ord.OrderStatuses (Id),
    CONSTRAINT CK_Orders_Total    CHECK (TotalAmount >= 0),
    CONSTRAINT CK_Orders_Discount CHECK (DiscountAmount >= 0 AND DiscountAmount <= TotalAmount),
    CONSTRAINT CK_Orders_PaidShipped CHECK (ShippedAt IS NULL OR PaidAt IS NOT NULL) -- не можна відвантажити неоплачене
);
GO
-- Індекс під конкретний запит: «замовлення клієнта з певним статусом,
-- найновіші спершу» (екран «Мої замовлення» + фільтр менеджера).
-- Фільтрований — лише активні записи; INCLUDE робить його покриваючим.
IF IndexProperty(OBJECT_ID(N'ord.Orders'), N'IX_Orders_Customer_Status_Date', N'IndexID') IS NULL
CREATE INDEX IX_Orders_Customer_Status_Date
    ON ord.Orders (CustomerId, StatusId, OrderDate DESC)
    INCLUDE (OrderNumber, TotalAmount)
    WHERE IsDeleted = 0;
GO
-- Запит: «усі неоплачені замовлення, старші за N годин» (фонове скасування).
IF IndexProperty(OBJECT_ID(N'ord.Orders'), N'IX_Orders_Unpaid_OrderDate', N'IndexID') IS NULL
CREATE INDEX IX_Orders_Unpaid_OrderDate
    ON ord.Orders (OrderDate)
    WHERE PaidAt IS NULL AND IsDeleted = 0;
GO

/* ---------------------------------------------------------------------
   6. Позиції замовлення — частина агрегату Order (ЗВ'ЯЗОК 1:N).
      ON DELETE CASCADE тут доречний: позиція не існує без замовлення.
      ProductId — ЗВИЧАЙНИЙ СТОВПЕЦЬ (посилання в БД Каталогу, без FK).
      ProductName / UnitPrice — ЗНІМОК на момент замовлення (рядки 2–3
      таблиці політики дублювання), навмисно не оновлюються.
   --------------------------------------------------------------------- */
IF OBJECT_ID(N'ord.OrderItems', N'U') IS NULL
CREATE TABLE ord.OrderItems
(
    Id          BIGINT         IDENTITY(1,1) NOT NULL,
    OrderId     BIGINT         NOT NULL,
    ProductId   BIGINT         NOT NULL,                     -- посилання на БД Каталогу, БЕЗ FK
    ProductName NVARCHAR(200)  NOT NULL,                     -- знімок на момент замовлення
    UnitPrice   DECIMAL(18,2)  NOT NULL,                     -- знімок на момент замовлення
    Quantity    INT            NOT NULL CONSTRAINT DF_OrderItems_Qty DEFAULT (1),
    LineTotal   AS (CAST(UnitPrice * Quantity AS DECIMAL(18,2))) PERSISTED,
    CreatedAt   DATETIME2(3)   NOT NULL CONSTRAINT DF_OrderItems_CreatedAt DEFAULT SYSUTCDATETIME(),
    CreatedBy   NVARCHAR(100)  NOT NULL CONSTRAINT DF_OrderItems_CreatedBy DEFAULT SUSER_SNAME(),
    UpdatedAt   DATETIME2(3)   NULL,
    UpdatedBy   NVARCHAR(100)  NULL,
    CONSTRAINT PK_OrderItems PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT FK_OrderItems_Orders FOREIGN KEY (OrderId)
        REFERENCES ord.Orders (Id) ON DELETE CASCADE,
    CONSTRAINT UQ_OrderItems_Order_Product UNIQUE (OrderId, ProductId), -- товар у замовленні один раз
    CONSTRAINT CK_OrderItems_Qty   CHECK (Quantity > 0),
    CONSTRAINT CK_OrderItems_Price CHECK (UnitPrice >= 0)
);
GO
-- Запит: «усі позиції замовлення» (завантаження агрегату) — покриваючий.
IF IndexProperty(OBJECT_ID(N'ord.OrderItems'), N'IX_OrderItems_OrderId', N'IndexID') IS NULL
CREATE INDEX IX_OrderItems_OrderId
    ON ord.OrderItems (OrderId) INCLUDE (ProductId, ProductName, UnitPrice, Quantity);
GO
-- Запит: «у скількох замовленнях купували товар X» (звіт продажів).
IF IndexProperty(OBJECT_ID(N'ord.OrderItems'), N'IX_OrderItems_ProductId', N'IndexID') IS NULL
CREATE INDEX IX_OrderItems_ProductId ON ord.OrderItems (ProductId) INCLUDE (Quantity, LineTotal);
GO

/* ---------------------------------------------------------------------
   7. ЗВ'ЯЗОК M:N — Orders ↔ Promotions через проміжну таблицю
      OrderPromotions з ДВОМА FK і власними полями.
   --------------------------------------------------------------------- */
IF OBJECT_ID(N'ord.Promotions', N'U') IS NULL
CREATE TABLE ord.Promotions
(
    Id            INT            IDENTITY(1,1) NOT NULL,
    Code          NVARCHAR(32)   NOT NULL,
    Description   NVARCHAR(200)  NULL,
    DiscountPct   DECIMAL(5,2)   NOT NULL,
    ValidFrom     DATE           NOT NULL,
    ValidTo       DATE           NOT NULL,
    IsDeleted     BIT            NOT NULL CONSTRAINT DF_Promotions_IsDeleted DEFAULT (0),
    CreatedAt     DATETIME2(3)   NOT NULL CONSTRAINT DF_Promotions_CreatedAt DEFAULT SYSUTCDATETIME(),
    CreatedBy     NVARCHAR(100)  NOT NULL CONSTRAINT DF_Promotions_CreatedBy DEFAULT SUSER_SNAME(),
    UpdatedAt     DATETIME2(3)   NULL,
    UpdatedBy     NVARCHAR(100)  NULL,
    CONSTRAINT PK_Promotions PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT UQ_Promotions_Code UNIQUE (Code),
    CONSTRAINT CK_Promotions_Pct   CHECK (DiscountPct > 0 AND DiscountPct <= 90),
    CONSTRAINT CK_Promotions_Dates CHECK (ValidTo >= ValidFrom)
);
GO

IF OBJECT_ID(N'ord.OrderPromotions', N'U') IS NULL
CREATE TABLE ord.OrderPromotions
(
    OrderId        BIGINT        NOT NULL,
    PromotionId    INT           NOT NULL,
    AppliedAt      DATETIME2(3)  NOT NULL CONSTRAINT DF_OrderPromotions_AppliedAt DEFAULT SYSUTCDATETIME(),
    DiscountAmount DECIMAL(18,2) NOT NULL,                   -- власне поле проміжної таблиці
    AppliedBy      NVARCHAR(100) NOT NULL CONSTRAINT DF_OrderPromotions_By DEFAULT SUSER_SNAME(),
    CONSTRAINT PK_OrderPromotions PRIMARY KEY CLUSTERED (OrderId, PromotionId),
    CONSTRAINT FK_OrderPromotions_Orders FOREIGN KEY (OrderId)
        REFERENCES ord.Orders (Id) ON DELETE CASCADE,        -- знижки гинуть разом із замовленням
    CONSTRAINT FK_OrderPromotions_Promotions FOREIGN KEY (PromotionId)
        REFERENCES ord.Promotions (Id),                      -- акцію-довідник не видаляємо каскадом
    CONSTRAINT CK_OrderPromotions_Amount CHECK (DiscountAmount >= 0)
);
GO
-- Запит: «скільки замовлень використали акцію X» (зворотний бік M:N).
IF IndexProperty(OBJECT_ID(N'ord.OrderPromotions'), N'IX_OrderPromotions_PromotionId', N'IndexID') IS NULL
CREATE INDEX IX_OrderPromotions_PromotionId ON ord.OrderPromotions (PromotionId) INCLUDE (DiscountAmount);
GO

/* ---------------------------------------------------------------------
   8. Журнал змін статусу — аудит бізнес-операції.
   --------------------------------------------------------------------- */
IF OBJECT_ID(N'ord.OrderStatusHistory', N'U') IS NULL
CREATE TABLE ord.OrderStatusHistory
(
    Id           BIGINT        IDENTITY(1,1) NOT NULL,
    OrderId      BIGINT        NOT NULL,
    FromStatusId TINYINT       NULL,
    ToStatusId   TINYINT       NOT NULL,
    ChangedAt    DATETIME2(3)  NOT NULL CONSTRAINT DF_OSH_ChangedAt DEFAULT SYSUTCDATETIME(),
    ChangedBy    NVARCHAR(100) NOT NULL CONSTRAINT DF_OSH_ChangedBy DEFAULT SUSER_SNAME(),
    Reason       NVARCHAR(400) NULL,
    CONSTRAINT PK_OrderStatusHistory PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT FK_OSH_Orders FOREIGN KEY (OrderId) REFERENCES ord.Orders (Id) ON DELETE CASCADE,
    CONSTRAINT FK_OSH_To   FOREIGN KEY (ToStatusId)   REFERENCES ord.OrderStatuses (Id),
    CONSTRAINT FK_OSH_From FOREIGN KEY (FromStatusId) REFERENCES ord.OrderStatuses (Id)
);
GO
-- Запит: «історія конкретного замовлення в хронологічному порядку».
IF IndexProperty(OBJECT_ID(N'ord.OrderStatusHistory'), N'IX_OSH_Order_ChangedAt', N'IndexID') IS NULL
CREATE INDEX IX_OSH_Order_ChangedAt ON ord.OrderStatusHistory (OrderId, ChangedAt DESC);
GO

/* ---------------------------------------------------------------------
   9. Денормалізоване представлення для читання (Крок 4).
   --------------------------------------------------------------------- */
IF OBJECT_ID(N'ord.vw_OrderSummary', N'V') IS NOT NULL DROP VIEW ord.vw_OrderSummary;
GO
CREATE VIEW ord.vw_OrderSummary
AS
SELECT  o.Id,
        o.OrderNumber,
        o.OrderDate,
        s.Code              AS Status,
        c.Id                AS CustomerId,
        c.FullName          AS CustomerName,
        c.Email             AS CustomerEmail,
        o.TotalAmount,
        o.DiscountAmount,
        o.TotalAmount - o.DiscountAmount AS PayableAmount,
        (SELECT COUNT(*) FROM ord.OrderItems i WHERE i.OrderId = o.Id) AS ItemsCount
FROM    ord.Orders o
JOIN    ord.Customers c     ON c.Id = o.CustomerId
JOIN    ord.OrderStatuses s ON s.Id = o.StatusId
WHERE   o.IsDeleted = 0;
GO

PRINT N'schema.sql: ElectroShop_Ordering готова.';
GO
