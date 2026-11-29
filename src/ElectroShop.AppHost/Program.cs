// AppHost — оркестратор усієї платформи. Бізнес-логіки тут немає: лише опис
// ресурсів, їхніх залежностей і порядку запуску.
//
//   БД (контейнери) → мікросервіси → Aggregator → Gateway

var builder = DistributedApplication.CreateBuilder(args);

// --- Параметр-секрет: пароль SQL Server не зашивається у відкритий код ------
// Значення задається через `dotnet user-secrets set Parameters:sql-password "<...>"`
// у проєкті AppHost або вводиться в Dashboard під час першого запуску.
var sqlPassword = builder.AddParameter("sql-password", secret: true);

// --- Контейнери баз даних із ПОСТІЙНИМ сховищем ----------------------------
// Без WithDataVolume() дані губилися б при кожному перезапуску.
var sql = builder.AddSqlServer("sql", password: sqlPassword, port: 11433)
                 .WithDataVolume("electroshop-sql-data")
                 .WithLifetime(ContainerLifetime.Persistent);

var mongo = builder.AddMongoDB("mongo", port: 27017)
                   .WithDataVolume("electroshop-mongo-data")
                   .WithLifetime(ContainerLifetime.Persistent);

// Імена баз збігаються з іменами рядків підключення, які сервіси вже читають
// з конфігурації (Лаб. 02–04), тому код сервісів змінювати не довелося.
var ordersDb = sql.AddDatabase("OrderingDb", databaseName: "ElectroShop_Ordering");   // Лаб. 02
var catalogDb = sql.AddDatabase("CatalogDb", databaseName: "ElectroShop_Catalog");    // Лаб. 03
var reviewsDb = mongo.AddDatabase("ReviewsDb", databaseName: "electroshop_reviews");  // Лаб. 04

// --- Лаб. 06: Redis як рівень L2 розподіленого кешу ------------------------
// Ім'я ресурсу "redis" має збігатися з іменем у builder.AddRedisDistributedCache("redis").
var redis = builder.AddRedis("redis", port: 6379)
                   .WithDataVolume("electroshop-redis-data")
                   .WithLifetime(ContainerLifetime.Persistent);

// --- Лаб. 08: брокер повідомлень -------------------------------------------
// Облікові дані генерує Aspire; WithManagementPlugin дає веб-інтерфейс (15672).
var messaging = builder.AddRabbitMQ("messaging", port: 5672)
                       .WithDataVolume("electroshop-rabbit-data")
                       .WithManagementPlugin()
                       .WithLifetime(ContainerLifetime.Persistent);

// --- Мікросервіси ----------------------------------------------------------
// Ім'я ресурсу (orders-api) стає логічним іменем для service discovery
// замість localhost:port; порти призначає Aspire.
var ordersApi = builder.AddProject<Projects.ElectroShop_Ordering_Api>("orders-api")
                       .WithHttpHealthCheck("/health/ready")   // Лаб. 07: Dashboard бачить стан
                       .WithReference(ordersDb)      // → ConnectionStrings:OrderingDb
                       .WaitFor(ordersDb)            // не стартує, доки база не готова
                       .WithReference(redis)        // → ConnectionStrings:redis (кеш L2)
                       .WaitFor(redis)
                       .WithReference(messaging)
                       .WaitFor(messaging)
                       .WithReference(keycloak)
                       .WithExternalHttpEndpoints();

var catalogApi = builder.AddProject<Projects.ElectroShop_Catalog_Api>("catalog-api")
                        .WithHttpHealthCheck("/health/ready")
                        .WithReference(catalogDb)    // → ConnectionStrings:CatalogDb
                        .WaitFor(catalogDb)
                        .WithReference(redis)
                        .WaitFor(redis)
                       .WithReference(messaging)
                       .WaitFor(messaging)
                       .WithReference(keycloak)
                        .WithExternalHttpEndpoints();

var reviewsApi = builder.AddProject<Projects.Reviews_WebApi>("reviews-api")
                        .WithHttpHealthCheck("/health/ready")
                        .WithReference(reviewsDb)    // → ConnectionStrings:ReviewsDb
                        .WaitFor(reviewsDb)
                        .WithReference(redis)
                        .WaitFor(redis)
                       .WithReference(messaging)
                       .WaitFor(messaging)
                       .WithReference(keycloak)
                        .WithExternalHttpEndpoints();


// --- Лаб. 09: автентифікація й авторизація ---------------------------------
// Бази Identity й IdentityServer — ОКРЕМІ від бізнес-сервісів (ізоляція безпеки).
var identityDb = sql.AddDatabase("IdentityDb", databaseName: "ElectroShop_Identity");
var identityServerDb = sql.AddDatabase("IdentityServerDb", databaseName: "ElectroShop_IdentityServer");

// Keycloak (траєкторія Б — готова інтеграція Aspire): контейнер, service
// discovery і налаштування JWT Bearer у мікросервісах мінімальним кодом.
// WithDataVolume зберігає realm і користувачів між перезапусками.
var keycloak = builder.AddKeycloak("keycloak", port: 8080)
                      .WithDataVolume("electroshop-keycloak-data")
                      .WithLifetime(ContainerLifetime.Persistent);

var authService = builder.AddProject<Projects.ElectroShop_AuthService>("auth-service")
                         .WithReference(identityDb)
                         .WaitFor(identityDb)
                         .WithHttpHealthCheck("/health/ready")
                         .WithExternalHttpEndpoints();

var identityServer = builder.AddProject<Projects.ElectroShop_IdentityServer>("identity-server")
                            .WithReference(identityServerDb)
                            .WaitFor(identityServerDb)
                            .WithExternalHttpEndpoints();

var paymentsApi = builder.AddProject<Projects.ElectroShop_Payments>("payments-api")
                         .WithReference(keycloak)
                         .WaitFor(keycloak)
                         .WithHttpHealthCheck("/health/ready")
                         .WithExternalHttpEndpoints();
// --- Aggregator: звертається до сервісів за логічними іменами ---------------
var aggregator = builder.AddProject<Projects.ElectroShop_Aggregator>("aggregator")
                        .WithHttpHealthCheck("/health/ready")
                        .WithReference(ordersApi)
                        .WithReference(catalogApi)
                        .WithReference(reviewsApi)
                        .WaitFor(ordersApi)
                        .WaitFor(catalogApi)
                        .WaitFor(reviewsApi)
                        .WithReference(redis)        // кеш агрегованих відповідей
                        .WaitFor(redis)
                       .WithReference(messaging)
                       .WaitFor(messaging)
                       .WithReference(keycloak)
                        .WithExternalHttpEndpoints();

// --- Gateway: єдина точка входу з фіксованим портом -------------------------
builder.AddProject<Projects.ElectroShop_Gateway>("gateway")
       .WithReference(ordersApi)
       .WithReference(catalogApi)
       .WithReference(reviewsApi)
       .WithReference(aggregator)
       .WithReference(authService)
       .WithReference(identityServer)
       .WithReference(paymentsApi)
       .WaitFor(aggregator)
       .WithHttpEndpoint(port: 5000, name: "public")   // фіксований порт для клієнтів
       .WithExternalHttpEndpoints();

builder.Build().Run();
