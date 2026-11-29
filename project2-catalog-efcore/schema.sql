SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

/* =====================================================================
   Проєкт №2 — Контекст «Каталог» (Catalog)
   СУБД: SQL Server 2019+        Доступ з коду: EF Core Code First (Лаб. 03)
   Файл: schema.sql — еквівалент схеми, яку згенерує перша міграція EF Core.

   6 сутностей: Brands, Categories, Products, ProductDetails,
                ProductImages, ProductCategories.
   Типи зв'язків:
     1:1  Products  ↔ ProductDetails  (PK залежної таблиці = FK)
     1:N  Brands    → Products,  Products → ProductImages,
          Categories → Categories (self-reference, ієрархія)
     M:N  Products  ↔ Categories через ProductCategories
          з ВЛАСНИМИ полями (AddedAt, IsPrimary, SortOrder)
   ===================================================================== */

IF DB_ID(N'ElectroShop_Catalog') IS NULL
    EXEC(N'CREATE DATABASE ElectroShop_Catalog');
GO
USE ElectroShop_Catalog;
GO
IF SCHEMA_ID(N'cat') IS NULL EXEC(N'CREATE SCHEMA cat');
GO

/* --- Бренди (довідник) ----------------------------------------------- */
IF OBJECT_ID(N'cat.Brands', N'U') IS NULL
CREATE TABLE cat.Brands
(
    Id        INT            IDENTITY(1,1) NOT NULL,
    Name      NVARCHAR(100)  NOT NULL,
    Country   NVARCHAR(60)   NULL,
    IsDeleted BIT            NOT NULL CONSTRAINT DF_Brands_IsDeleted DEFAULT (0),
    CreatedAt DATETIME2(3)   NOT NULL CONSTRAINT DF_Brands_CreatedAt DEFAULT SYSUTCDATETIME(),
    CreatedBy NVARCHAR(100)  NOT NULL CONSTRAINT DF_Brands_CreatedBy DEFAULT SUSER_SNAME(),
    UpdatedAt DATETIME2(3)   NULL,
    UpdatedBy NVARCHAR(100)  NULL,
    RowVer    ROWVERSION     NOT NULL,
    CONSTRAINT PK_Brands PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT UQ_Brands_Name UNIQUE (Name)
);
GO

/* --- Категорії: 1:N сама на себе (ієрархія) --------------------------- */
IF OBJECT_ID(N'cat.Categories', N'U') IS NULL
CREATE TABLE cat.Categories
(
    Id               INT            IDENTITY(1,1) NOT NULL,
    Name             NVARCHAR(120)  NOT NULL,
    Slug             NVARCHAR(140)  NOT NULL,
    ParentCategoryId INT            NULL,              -- FK на себе → 1:N
    IsDeleted        BIT            NOT NULL CONSTRAINT DF_Categories_IsDeleted DEFAULT (0),
    CreatedAt        DATETIME2(3)   NOT NULL CONSTRAINT DF_Categories_CreatedAt DEFAULT SYSUTCDATETIME(),
    CreatedBy        NVARCHAR(100)  NOT NULL CONSTRAINT DF_Categories_CreatedBy DEFAULT SUSER_SNAME(),
    UpdatedAt        DATETIME2(3)   NULL,
    UpdatedBy        NVARCHAR(100)  NULL,
    RowVer           ROWVERSION     NOT NULL,
    CONSTRAINT PK_Categories PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT FK_Categories_Parent FOREIGN KEY (ParentCategoryId)
        REFERENCES cat.Categories (Id),                -- без каскаду: циклічні каскади заборонені
    CONSTRAINT CK_Categories_NotSelfParent CHECK (ParentCategoryId IS NULL OR ParentCategoryId <> Id)
);
GO
-- Запит: пошук категорії за ЧПУ-адресою (/catalog/{slug}); унікальність серед «живих».
IF IndexProperty(OBJECT_ID(N'cat.Categories'), N'UX_Categories_Slug_Alive', N'IndexID') IS NULL
CREATE UNIQUE INDEX UX_Categories_Slug_Alive ON cat.Categories (Slug) WHERE IsDeleted = 0;
GO
-- Запит: «підкатегорії заданої категорії» (побудова дерева меню).
IF IndexProperty(OBJECT_ID(N'cat.Categories'), N'IX_Categories_Parent', N'IndexID') IS NULL
CREATE INDEX IX_Categories_Parent ON cat.Categories (ParentCategoryId) INCLUDE (Name, Slug);
GO

/* --- Товари: ВЛАСНИК даних Name / Price / Sku ------------------------- */
IF OBJECT_ID(N'cat.Products', N'U') IS NULL
CREATE TABLE cat.Products
(
    Id            BIGINT         IDENTITY(1,1) NOT NULL,
    Sku           NVARCHAR(64)   NOT NULL,
    Name          NVARCHAR(200)  NOT NULL,
    Price         DECIMAL(18,2)  NOT NULL,
    StockQuantity INT            NOT NULL CONSTRAINT DF_Products_Stock DEFAULT (0),
    BrandId       INT            NOT NULL,            -- FK на боці «багатьох» → 1:N
    IsActive      BIT            NOT NULL CONSTRAINT DF_Products_IsActive DEFAULT (1),
    -- копія для читання з сервісу Відгуків (рядок 10 політики дублювання)
    AverageRating DECIMAL(3,2)   NULL,
    ReviewsCount  INT            NOT NULL CONSTRAINT DF_Products_ReviewsCount DEFAULT (0),
    IsDeleted     BIT            NOT NULL CONSTRAINT DF_Products_IsDeleted DEFAULT (0),
    CreatedAt     DATETIME2(3)   NOT NULL CONSTRAINT DF_Products_CreatedAt DEFAULT SYSUTCDATETIME(),
    CreatedBy     NVARCHAR(100)  NOT NULL CONSTRAINT DF_Products_CreatedBy DEFAULT SUSER_SNAME(),
    UpdatedAt     DATETIME2(3)   NULL,
    UpdatedBy     NVARCHAR(100)  NULL,
    RowVer        ROWVERSION     NOT NULL,            -- оптимістична конкурентність (.IsRowVersion() у Fluent API)
    CONSTRAINT PK_Products PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT FK_Products_Brands FOREIGN KEY (BrandId)
        REFERENCES cat.Brands (Id),                   -- без каскаду: бренд — довідник
    CONSTRAINT CK_Products_Price  CHECK (Price > 0),  -- «позитивні значення цін»
    CONSTRAINT CK_Products_Stock  CHECK (StockQuantity >= 0),
    CONSTRAINT CK_Products_Rating CHECK (AverageRating IS NULL OR (AverageRating >= 1 AND AverageRating <= 5))
);
GO
-- Унікальний артикул серед «живих» товарів (запит: пошук за SKU).
IF IndexProperty(OBJECT_ID(N'cat.Products'), N'UX_Products_Sku_Alive', N'IndexID') IS NULL
CREATE UNIQUE INDEX UX_Products_Sku_Alive ON cat.Products (Sku) WHERE IsDeleted = 0;
GO
-- Запит: «активні товари бренду, дешевші за X, за зростанням ціни» — покриваючий.
IF IndexProperty(OBJECT_ID(N'cat.Products'), N'IX_Products_Brand_Price', N'IndexID') IS NULL
CREATE INDEX IX_Products_Brand_Price ON cat.Products (BrandId, Price)
    INCLUDE (Name, Sku, StockQuantity) WHERE IsDeleted = 0 AND IsActive = 1;
GO
-- Запит: пошук товару за назвою (LIKE N'слово%') на вітрині.
IF IndexProperty(OBJECT_ID(N'cat.Products'), N'IX_Products_Name', N'IndexID') IS NULL
CREATE INDEX IX_Products_Name ON cat.Products (Name) INCLUDE (Price) WHERE IsDeleted = 0;
GO

/* --- ЗВ'ЯЗОК 1:1 — характеристики товару ------------------------------ */
IF OBJECT_ID(N'cat.ProductDetails', N'U') IS NULL
CREATE TABLE cat.ProductDetails
(
    ProductId    BIGINT         NOT NULL,             -- PK = FK → 1:1
    Description  NVARCHAR(MAX)  NULL,
    WeightGrams  INT            NULL,
    WarrantyMon  TINYINT        NOT NULL CONSTRAINT DF_PD_Warranty DEFAULT (12),
    SpecsJson    NVARCHAR(MAX)  NULL,                 -- гнучкі характеристики
    CreatedAt    DATETIME2(3)   NOT NULL CONSTRAINT DF_PD_CreatedAt DEFAULT SYSUTCDATETIME(),
    CreatedBy    NVARCHAR(100)  NOT NULL CONSTRAINT DF_PD_CreatedBy DEFAULT SUSER_SNAME(),
    UpdatedAt    DATETIME2(3)   NULL,
    UpdatedBy    NVARCHAR(100)  NULL,
    RowVer       ROWVERSION     NOT NULL,
    CONSTRAINT PK_ProductDetails PRIMARY KEY CLUSTERED (ProductId),
    CONSTRAINT FK_ProductDetails_Products FOREIGN KEY (ProductId)
        REFERENCES cat.Products (Id) ON DELETE CASCADE,   -- частина агрегату «Товар»
    CONSTRAINT CK_ProductDetails_Weight CHECK (WeightGrams IS NULL OR WeightGrams > 0),
    CONSTRAINT CK_ProductDetails_Specs  CHECK (SpecsJson IS NULL OR ISJSON(SpecsJson) = 1)
);
GO

/* --- ЗВ'ЯЗОК 1:N — зображення товару ---------------------------------- */
IF OBJECT_ID(N'cat.ProductImages', N'U') IS NULL
CREATE TABLE cat.ProductImages
(
    Id        BIGINT         IDENTITY(1,1) NOT NULL,
    ProductId BIGINT         NOT NULL,
    Url       NVARCHAR(400)  NOT NULL,
    Alt       NVARCHAR(200)  NULL,
    SortOrder INT            NOT NULL CONSTRAINT DF_PI_SortOrder DEFAULT (0),
    IsPrimary BIT            NOT NULL CONSTRAINT DF_PI_IsPrimary DEFAULT (0),
    CreatedAt DATETIME2(3)   NOT NULL CONSTRAINT DF_PI_CreatedAt DEFAULT SYSUTCDATETIME(),
    CreatedBy NVARCHAR(100)  NOT NULL CONSTRAINT DF_PI_CreatedBy DEFAULT SUSER_SNAME(),
    CONSTRAINT PK_ProductImages PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT FK_ProductImages_Products FOREIGN KEY (ProductId)
        REFERENCES cat.Products (Id) ON DELETE CASCADE,
    CONSTRAINT UQ_ProductImages_Url UNIQUE (ProductId, Url)
);
GO
-- Запит: «усі зображення товару в порядку показу» (картка товару).
IF IndexProperty(OBJECT_ID(N'cat.ProductImages'), N'IX_ProductImages_Product_Sort', N'IndexID') IS NULL
CREATE INDEX IX_ProductImages_Product_Sort ON cat.ProductImages (ProductId, SortOrder) INCLUDE (Url, Alt);
GO
-- Лише одне «головне» зображення на товар (фільтрований UNIQUE).
IF IndexProperty(OBJECT_ID(N'cat.ProductImages'), N'UX_ProductImages_OnePrimary', N'IndexID') IS NULL
CREATE UNIQUE INDEX UX_ProductImages_OnePrimary ON cat.ProductImages (ProductId) WHERE IsPrimary = 1;
GO

/* --- ЗВ'ЯЗОК M:N — товари ↔ категорії з ВЛАСНИМИ полями --------------- */
IF OBJECT_ID(N'cat.ProductCategories', N'U') IS NULL
CREATE TABLE cat.ProductCategories
(
    ProductId  BIGINT        NOT NULL,
    CategoryId INT           NOT NULL,
    AddedAt    DATETIME2(3)  NOT NULL CONSTRAINT DF_PC_AddedAt DEFAULT SYSUTCDATETIME(), -- власне поле
    AddedBy    NVARCHAR(100) NOT NULL CONSTRAINT DF_PC_AddedBy DEFAULT SUSER_SNAME(),
    IsPrimary  BIT           NOT NULL CONSTRAINT DF_PC_IsPrimary DEFAULT (0),            -- основна категорія товару
    SortOrder  INT           NOT NULL CONSTRAINT DF_PC_SortOrder DEFAULT (0),
    CONSTRAINT PK_ProductCategories PRIMARY KEY CLUSTERED (ProductId, CategoryId),
    CONSTRAINT FK_PC_Products   FOREIGN KEY (ProductId)  REFERENCES cat.Products (Id)   ON DELETE CASCADE,
    CONSTRAINT FK_PC_Categories FOREIGN KEY (CategoryId) REFERENCES cat.Categories (Id) -- довідник не каскадуємо
);
GO
-- Запит: «товари категорії в заданому порядку» — головний запит вітрини.
IF IndexProperty(OBJECT_ID(N'cat.ProductCategories'), N'IX_PC_Category_Sort', N'IndexID') IS NULL
CREATE INDEX IX_PC_Category_Sort ON cat.ProductCategories (CategoryId, SortOrder) INCLUDE (ProductId);
GO
-- Одна основна категорія на товар.
IF IndexProperty(OBJECT_ID(N'cat.ProductCategories'), N'UX_PC_OnePrimary', N'IndexID') IS NULL
CREATE UNIQUE INDEX UX_PC_OnePrimary ON cat.ProductCategories (ProductId) WHERE IsPrimary = 1;
GO

/* --- Представлення для читання вітрини -------------------------------- */
IF OBJECT_ID(N'cat.vw_ProductCard', N'V') IS NOT NULL DROP VIEW cat.vw_ProductCard;
GO
CREATE VIEW cat.vw_ProductCard
AS
SELECT  p.Id, p.Sku, p.Name, p.Price, p.StockQuantity,
        b.Name AS BrandName,
        p.AverageRating, p.ReviewsCount,
        (SELECT TOP (1) Url FROM cat.ProductImages i
         WHERE i.ProductId = p.Id ORDER BY i.IsPrimary DESC, i.SortOrder) AS PrimaryImageUrl,
        (SELECT c.Name FROM cat.ProductCategories pc
         JOIN cat.Categories c ON c.Id = pc.CategoryId
         WHERE pc.ProductId = p.Id AND pc.IsPrimary = 1)                  AS PrimaryCategory
FROM    cat.Products p
JOIN    cat.Brands b ON b.Id = p.BrandId
WHERE   p.IsDeleted = 0 AND p.IsActive = 1;
GO

/* --- Таблиця історії міграцій EF Core (Крок 7) ------------------------
   Створюється автоматично командою `dotnet ef database update`; наведена
   тут, щоб скрипт і міграції давали ідентичну схему.                   */
IF OBJECT_ID(N'dbo.__EFMigrationsHistory', N'U') IS NULL
CREATE TABLE dbo.__EFMigrationsHistory
(
    MigrationId    NVARCHAR(150) NOT NULL,
    ProductVersion NVARCHAR(32)  NOT NULL,
    CONSTRAINT PK___EFMigrationsHistory PRIMARY KEY (MigrationId)
);
GO

PRINT N'schema.sql: ElectroShop_Catalog готова.';
GO
