/* =====================================================================
   Лаб. 02 — доповнення до схеми з Лаб. 01.
   Бізнес-операція «підтвердити замовлення» резервує залишок товару, тому
   локальна копія довідника Каталогу отримує стовпець StockQuantity.
   Скрипт ІДЕМПОТЕНТНИЙ: повторний запуск нічого не ламає.

   Запуск:
     sqlcmd -S localhost -d ElectroShop_Ordering -E -C -i db\01-add-stock-to-replica.sql
   ===================================================================== */
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

USE ElectroShop_Ordering;
GO

IF COL_LENGTH(N'ord.CatalogProductsReplica', N'StockQuantity') IS NULL
BEGIN
    ALTER TABLE ord.CatalogProductsReplica
        ADD StockQuantity INT NOT NULL CONSTRAINT DF_CPR_StockQuantity DEFAULT (0);

    PRINT N'Додано стовпець ord.CatalogProductsReplica.StockQuantity';
END
ELSE
    PRINT N'Стовпець StockQuantity вже існує';
GO

IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_CatalogProductsReplica_Stock')
    ALTER TABLE ord.CatalogProductsReplica
        ADD CONSTRAINT CK_CatalogProductsReplica_Stock CHECK (StockQuantity >= 0);
GO

/* Початкові залишки для товарів із seed-даних Лаб. 01 (лише там, де ще 0). */
UPDATE ord.CatalogProductsReplica
SET    StockQuantity = v.Stock, SyncedAt = SYSUTCDATETIME()
FROM   ord.CatalogProductsReplica r
JOIN   (VALUES (1, 12), (2, 30), (3, 55), (4, 8), (5, 40), (6, 0)) AS v (Id, Stock)
       ON v.Id = r.Id
WHERE  r.StockQuantity = 0 AND v.Stock > 0;
GO

/* Індекс під запит резервування: «активні товари з достатнім залишком». */
IF IndexProperty(OBJECT_ID(N'ord.CatalogProductsReplica'), N'IX_CPR_Active_Stock', N'IndexID') IS NULL
CREATE INDEX IX_CPR_Active_Stock
    ON ord.CatalogProductsReplica (IsActive, StockQuantity) INCLUDE (Name, Price);
GO

SELECT Id, Sku, Name, Price, StockQuantity, IsActive FROM ord.CatalogProductsReplica ORDER BY Id;
GO
