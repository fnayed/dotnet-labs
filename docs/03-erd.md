# ERD-діаграми

Вихідні тексти для [dbdiagram.io](https://dbdiagram.io/d):
[`erd-project1-ordering.dbml`](erd-project1-ordering.dbml),
[`erd-project2-catalog.dbml`](erd-project2-catalog.dbml).
Нижче ті самі схеми у вигляді Mermaid (рендеряться прямо в GitHub).

## Загальна карта: три бази, між ними лише логічні посилання

```mermaid
flowchart LR
    subgraph O["БД №1 ElectroShop_Ordering (SQL, Dapper)"]
        OC[Customers] --> OO[Orders] --> OI[OrderItems]
        OP[(CatalogProductsReplica)]
    end
    subgraph C["БД №2 ElectroShop_Catalog (SQL, EF Core)"]
        CP[Products] --- CC[Categories]
        CP --- CB[Brands]
    end
    subgraph R["БД №3 electroshop_reviews (MongoDB)"]
        RR[reviews] --> RD[discussions] --> RM[discussionMessages]
    end
    OI -. "ProductId + знімок Name/Price (без FK)" .-> CP
    CP -. "подія ProductChanged" .-> OP
    RR -. "productId + productName (без FK)" .-> CP
    RR -. "author.customerId (без FK)" .-> OC
    RR -. "подія ProductRatingRecalculated" .-> CP
```

Пунктир — міжсервісне логічне посилання за ідентифікатором (**FOREIGN KEY
немає**). Суцільні лінії — звичайні FK усередині однієї бази.

## Проєкт №1 — Замовлення

```mermaid
erDiagram
    Customers      ||--|| CustomerProfiles : "1:1 (PK=FK)"
    Customers      ||--o{ Orders           : "1:N"
    Orders         ||--o{ OrderItems       : "1:N (cascade)"
    Orders         }o--|| OrderStatuses    : "N:1 довідник"
    Orders         ||--o{ OrderStatusHistory : "аудит"
    Orders         ||--o{ OrderPromotions   : "M:N"
    Promotions     ||--o{ OrderPromotions   : "M:N"
    OrderStatuses  ||--o{ OrderStatusTransitions : "допустимі переходи"

    Customers {
        bigint Id PK
        nvarchar Email UK
        nvarchar FullName
        bit IsDeleted
        rowversion RowVer
    }
    CustomerProfiles {
        bigint CustomerId PK_FK
        nvarchar ShippingAddress
        nvarchar City
    }
    Orders {
        bigint Id PK
        nvarchar OrderNumber UK
        bigint CustomerId FK
        tinyint StatusId FK
        datetime2 PaidAt
        decimal TotalAmount
        rowversion RowVer
    }
    OrderItems {
        bigint Id PK
        bigint OrderId FK
        bigint ProductId "посилання без FK"
        nvarchar ProductName "знімок"
        decimal UnitPrice "знімок"
        int Quantity
    }
    OrderPromotions {
        bigint OrderId PK_FK
        int PromotionId PK_FK
        decimal DiscountAmount "власне поле"
        datetime2 AppliedAt "власне поле"
    }
    CatalogProductsReplica {
        bigint Id PK "Id з БД Каталогу"
        nvarchar Name "копія для читання"
        decimal Price "копія для читання"
    }
```

### Діаграма станів замовлення

```mermaid
stateDiagram-v2
    [*] --> Submitted
    Submitted --> AwaitingValidation
    AwaitingValidation --> StockConfirmed
    StockConfirmed --> Paid
    Paid --> Shipped
    Submitted --> Cancelled
    AwaitingValidation --> Cancelled
    StockConfirmed --> Cancelled
    Shipped --> [*]
    Cancelled --> [*]
```

Скасування можливе **лише до оплати**; будь-який інший перехід
(наприклад `StockConfirmed → Shipped`) процедура `ord.usp_Order_ChangeStatus`
відхиляє керованою помилкою 51033.

## Проєкт №2 — Каталог

```mermaid
erDiagram
    Brands     ||--o{ Products          : "1:N"
    Products   ||--|| ProductDetails    : "1:1 (PK=FK)"
    Products   ||--o{ ProductImages     : "1:N (cascade)"
    Products   ||--o{ ProductCategories : "M:N"
    Categories ||--o{ ProductCategories : "M:N"
    Categories ||--o{ Categories        : "1:N (ієрархія)"

    Products {
        bigint Id PK
        nvarchar Sku UK
        nvarchar Name
        decimal Price "CHECK > 0"
        int BrandId FK
        decimal AverageRating "копія з сервісу Відгуків"
        rowversion RowVer
    }
    ProductDetails {
        bigint ProductId PK_FK
        nvarchar SpecsJson "CHECK ISJSON"
        tinyint WarrantyMon
    }
    ProductCategories {
        bigint ProductId PK_FK
        int CategoryId PK_FK
        datetime2 AddedAt "власне поле"
        bit IsPrimary "власне поле"
    }
    Categories {
        int Id PK
        nvarchar Slug UK
        int ParentCategoryId FK
    }
```

## Проєкт №3 — Відгуки (структура колекцій)

```mermaid
flowchart TB
    subgraph reviews
        direction TB
        A["_id, productId*, productName†,<br/>rating, type, status"]
        B["author { customerId*, displayName† }<br/>— EMBEDDING (об'єкт)"]
        C["comments[ { author, text, createdAt } ]<br/>— EMBEDDING (масив)"]
        D["photos[], videoUrl, ratings{}<br/>— поля лише в частини документів"]
        E["discussionId → REFERENCING"]
    end
    E --> F[(discussions)]
    F --> G[(discussionMessages)]
    H[(reviewers)]
    A -. "customerId" .-> H

    classDef n fill:#eef,stroke:#88a;
    class A,B,C,D,E n;
```

`*` — посилання на чужий контекст (без FK) · `†` — денормалізоване поле з
таблиці політики дублювання.
