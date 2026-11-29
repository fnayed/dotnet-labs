/* =====================================================================
   Лаб. 08 — журнал оброблених подій у базі Замовлень.
   Основа ідемпотентності споживача: RabbitMQ гарантує доставку
   «щонайменше один раз», тож та сама подія може прийти повторно.
   Повторна вставка того самого EventId порушує PRIMARY KEY (помилка 2627),
   і споживач трактує це як «вже оброблено».

   Запуск:
     sqlcmd -S localhost -d ElectroShop_Ordering -E -C -i db\02-processed-events.sql
   ===================================================================== */
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

USE ElectroShop_Ordering;
GO

IF OBJECT_ID(N'ord.ProcessedEvents', N'U') IS NULL
BEGIN
    CREATE TABLE ord.ProcessedEvents
    (
        EventId     UNIQUEIDENTIFIER NOT NULL,
        EventType   NVARCHAR(200)    NOT NULL,
        ProcessedAt DATETIME2(3)     NOT NULL CONSTRAINT DF_ProcessedEvents_At DEFAULT SYSUTCDATETIME(),
        CONSTRAINT PK_ProcessedEvents PRIMARY KEY CLUSTERED (EventId)
    );

    PRINT N'Створено таблицю ord.ProcessedEvents';
END
ELSE
    PRINT N'Таблиця ord.ProcessedEvents вже існує';
GO

/* Прибирання старих записів (щоб журнал не ріс нескінченно) —
   виконується плановим завданням раз на добу. */
IF OBJECT_ID(N'ord.usp_ProcessedEvents_Cleanup', N'P') IS NOT NULL
    DROP PROCEDURE ord.usp_ProcessedEvents_Cleanup;
GO

CREATE PROCEDURE ord.usp_ProcessedEvents_Cleanup
    @RetentionDays INT = 30
AS
BEGIN
    SET NOCOUNT ON;

    DELETE FROM ord.ProcessedEvents
    WHERE ProcessedAt < DATEADD(DAY, -@RetentionDays, SYSUTCDATETIME());

    PRINT CONCAT(N'Видалено записів: ', @@ROWCOUNT);
END
GO

SELECT TOP (20) EventId, EventType, ProcessedAt
FROM   ord.ProcessedEvents
ORDER  BY ProcessedAt DESC;
GO
