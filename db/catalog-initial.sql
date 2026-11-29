/* =====================================================================
   ElectroShop_Catalog — SQL-скрипт початкової міграції InitialCreate.
   Еквівалент команди:
     dotnet ef migrations script -i -o db/catalog-initial.sql
       --project src/ElectroShop.Catalog.Dal
       --startup-project src/ElectroShop.Catalog.Api

   Скрипт ідемпотентний (-i): перевіряє __EFMigrationsHistory, тож повторний
   запуск нічого не змінює. Потрібен, коли міграції застосовує DBA вручну.
   ===================================================================== */
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

IF OBJECT_ID(N'[__EFMigrationsHistory]') IS NULL
BEGIN
    CREATE TABLE [__EFMigrationsHistory] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
    );
END
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (SELECT * FROM [__EFMigrationsHistory] WHERE [MigrationId] = N'20261129120000_InitialCreate')
BEGIN
    IF SCHEMA_ID(N'cat') IS NULL EXEC(N'CREATE SCHEMA [cat];');
END
GO

IF NOT EXISTS (SELECT * FROM [__EFMigrationsHistory] WHERE [MigrationId] = N'20261129120000_InitialCreate')
BEGIN
    CREATE TABLE [cat].[Brands] (
        [Id] int NOT NULL IDENTITY,
        [Name] nvarchar(100) NOT NULL,
        [Country] nvarchar(60) NULL,
        [IsDeleted] bit NOT NULL DEFAULT CAST(0 AS bit),
        [CreatedAt] datetime2 NOT NULL DEFAULT (SYSUTCDATETIME()),
        [UpdatedAt] datetime2 NULL,
        CONSTRAINT [PK_Brands] PRIMARY KEY ([Id])
    );

    CREATE TABLE [cat].[Categories] (
        [Id] int NOT NULL IDENTITY,
        [Name] nvarchar(120) NOT NULL,
        [Slug] nvarchar(140) NOT NULL,
        [ParentCategoryId] int NULL,
        [IsDeleted] bit NOT NULL DEFAULT CAST(0 AS bit),
        [CreatedAt] datetime2 NOT NULL DEFAULT (SYSUTCDATETIME()),
        [UpdatedAt] datetime2 NULL,
        CONSTRAINT [PK_Categories] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_Categories_NotSelfParent] CHECK ([ParentCategoryId] IS NULL OR [ParentCategoryId] <> [Id]),
        CONSTRAINT [FK_Categories_Categories_ParentCategoryId] FOREIGN KEY ([ParentCategoryId])
            REFERENCES [cat].[Categories] ([Id])
    );

    CREATE TABLE [cat].[Products] (
        [Id] bigint NOT NULL IDENTITY,
        [Sku] nvarchar(64) NOT NULL,
        [Name] nvarchar(200) NOT NULL,
        [Price] decimal(18,2) NOT NULL,
        [StockQuantity] int NOT NULL DEFAULT 0,
        [BrandId] int NOT NULL,
        [IsActive] bit NOT NULL DEFAULT CAST(1 AS bit),
        [AverageRating] decimal(3,2) NULL,
        [ReviewsCount] int NOT NULL DEFAULT 0,
        [IsDeleted] bit NOT NULL DEFAULT CAST(0 AS bit),
        [CreatedAt] datetime2 NOT NULL DEFAULT (SYSUTCDATETIME()),
        [UpdatedAt] datetime2 NULL,
        [RowVer] rowversion NULL,
        CONSTRAINT [PK_Products] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_Products_Price] CHECK ([Price] > 0),
        CONSTRAINT [CK_Products_Stock] CHECK ([StockQuantity] >= 0),
        CONSTRAINT [CK_Products_Rating] CHECK ([AverageRating] IS NULL OR ([AverageRating] >= 1 AND [AverageRating] <= 5)),
        CONSTRAINT [FK_Products_Brands_BrandId] FOREIGN KEY ([BrandId]) REFERENCES [cat].[Brands] ([Id])
    );

    CREATE TABLE [cat].[ProductDetails] (
        [ProductId] bigint NOT NULL,
        [Description] nvarchar(4000) NULL,
        [WeightGrams] int NULL,
        [WarrantyMonths] tinyint NOT NULL DEFAULT CAST(12 AS tinyint),
        [SpecsJson] nvarchar(4000) NULL,
        CONSTRAINT [PK_ProductDetails] PRIMARY KEY ([ProductId]),
        CONSTRAINT [CK_ProductDetails_Weight] CHECK ([WeightGrams] IS NULL OR [WeightGrams] > 0),
        CONSTRAINT [CK_ProductDetails_Specs] CHECK ([SpecsJson] IS NULL OR ISJSON([SpecsJson]) = 1),
        CONSTRAINT [FK_ProductDetails_Products_ProductId] FOREIGN KEY ([ProductId])
            REFERENCES [cat].[Products] ([Id]) ON DELETE CASCADE
    );

    CREATE TABLE [cat].[ProductImages] (
        [Id] bigint NOT NULL IDENTITY,
        [ProductId] bigint NOT NULL,
        [Url] nvarchar(400) NOT NULL,
        [Alt] nvarchar(200) NULL,
        [SortOrder] int NOT NULL DEFAULT 0,
        [IsPrimary] bit NOT NULL DEFAULT CAST(0 AS bit),
        [CreatedAt] datetime2 NOT NULL DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT [PK_ProductImages] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_ProductImages_Products_ProductId] FOREIGN KEY ([ProductId])
            REFERENCES [cat].[Products] ([Id]) ON DELETE CASCADE
    );

    CREATE TABLE [cat].[ProductCategories] (
        [ProductId] bigint NOT NULL,
        [CategoryId] int NOT NULL,
        [AddedAt] datetime2 NOT NULL DEFAULT (SYSUTCDATETIME()),
        [AddedBy] nvarchar(100) NOT NULL DEFAULT N'system',
        [IsPrimary] bit NOT NULL DEFAULT CAST(0 AS bit),
        [SortOrder] int NOT NULL DEFAULT 0,
        CONSTRAINT [PK_ProductCategories] PRIMARY KEY ([ProductId], [CategoryId]),
        CONSTRAINT [FK_ProductCategories_Products_ProductId] FOREIGN KEY ([ProductId])
            REFERENCES [cat].[Products] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_ProductCategories_Categories_CategoryId] FOREIGN KEY ([CategoryId])
            REFERENCES [cat].[Categories] ([Id])
    );

    /* --- статичні довідкові дані (HasData) --- */
    SET IDENTITY_INSERT [cat].[Brands] ON;
    INSERT INTO [cat].[Brands] ([Id], [Name], [Country], [IsDeleted], [CreatedAt])
    VALUES (1, N'Lenta', N'Україна', CAST(0 AS bit), '2026-01-01T00:00:00'),
           (2, N'Nordic', N'Польща', CAST(0 AS bit), '2026-01-01T00:00:00'),
           (3, N'Kinex', N'Чехія', CAST(0 AS bit), '2026-01-01T00:00:00');
    SET IDENTITY_INSERT [cat].[Brands] OFF;

    SET IDENTITY_INSERT [cat].[Categories] ON;
    INSERT INTO [cat].[Categories] ([Id], [Name], [Slug], [ParentCategoryId], [IsDeleted], [CreatedAt])
    VALUES (1, N'Комп''ютерна техніка', N'computers', NULL, CAST(0 AS bit), '2026-01-01T00:00:00'),
           (2, N'Аудіо', N'audio', NULL, CAST(0 AS bit), '2026-01-01T00:00:00'),
           (3, N'Аксесуари', N'accessories', NULL, CAST(0 AS bit), '2026-01-01T00:00:00'),
           (4, N'Ноутбуки', N'laptops', 1, CAST(0 AS bit), '2026-01-01T00:00:00'),
           (5, N'Монітори', N'monitors', 1, CAST(0 AS bit), '2026-01-01T00:00:00'),
           (6, N'Смартфони', N'phones', 1, CAST(0 AS bit), '2026-01-01T00:00:00'),
           (7, N'Навушники', N'headphones', 2, CAST(0 AS bit), '2026-01-01T00:00:00'),
           (8, N'Клавіатури', N'keyboards', 3, CAST(0 AS bit), '2026-01-01T00:00:00'),
           (9, N'Накопичувачі', N'storage', 3, CAST(0 AS bit), '2026-01-01T00:00:00');
    SET IDENTITY_INSERT [cat].[Categories] OFF;

    /* --- індекси --- */
    CREATE UNIQUE INDEX [UX_Brands_Name] ON [cat].[Brands] ([Name]);
    CREATE UNIQUE INDEX [UX_Categories_Slug_Alive] ON [cat].[Categories] ([Slug]) WHERE [IsDeleted] = 0;
    CREATE INDEX [IX_Categories_Parent] ON [cat].[Categories] ([ParentCategoryId]);

    CREATE UNIQUE INDEX [UX_Products_Sku_Alive] ON [cat].[Products] ([Sku]) WHERE [IsDeleted] = 0;
    CREATE INDEX [IX_Products_Brand_Price] ON [cat].[Products] ([BrandId], [Price])
        INCLUDE ([Name], [Sku], [StockQuantity]) WHERE [IsDeleted] = 0 AND [IsActive] = 1;
    CREATE INDEX [IX_Products_Name] ON [cat].[Products] ([Name]);

    CREATE UNIQUE INDEX [UX_ProductImages_Url] ON [cat].[ProductImages] ([ProductId], [Url]);
    CREATE INDEX [IX_ProductImages_Product_Sort] ON [cat].[ProductImages] ([ProductId], [SortOrder])
        INCLUDE ([Url], [Alt]);
    CREATE UNIQUE INDEX [UX_ProductImages_OnePrimary] ON [cat].[ProductImages] ([ProductId]) WHERE [IsPrimary] = 1;

    CREATE INDEX [IX_PC_Category_Sort] ON [cat].[ProductCategories] ([CategoryId], [SortOrder]);
    CREATE UNIQUE INDEX [UX_PC_OnePrimary] ON [cat].[ProductCategories] ([ProductId]) WHERE [IsPrimary] = 1;

    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261129120000_InitialCreate', N'9.0.0');
END
GO

COMMIT;
GO
