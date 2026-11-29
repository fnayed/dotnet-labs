using ElectroShop.ServiceDefaults.Authorization;
using ElectroShop.ServiceDefaults.Messaging;
using ElectroShop.ServiceDefaults.Metrics;
using ElectroShop.ServiceDefaults.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using ElectroShop.Catalog.Api.Infrastructure;
using ElectroShop.Catalog.Bll.Services;
using ElectroShop.Catalog.Api.Grpc;
using ElectroShop.ServiceDefaults.Caching;
using ElectroShop.ServiceDefaults.Grpc;
using ElectroShop.ServiceDefaults;
using System.Reflection;
using AutoMapper;
using ElectroShop.Catalog.Api.Infrastructure;
using ElectroShop.Catalog.Bll;
using ElectroShop.Catalog.Dal;
using ElectroShop.Catalog.Dal.Seeding;
using Microsoft.AspNetCore.Mvc;

var builder = WebApplication.CreateBuilder(args);

// Лаб. 05: спільні логування, трасування, health checks і service discovery —
// єдина обов'язкова зміна в сервісі з попередніх робіт.
builder.AddServiceDefaults();

// Лаб. 06: кеш L1 (IMemoryCache з обмеженням розміру) + L2 (Redis) і метрики.
builder.AddPlatformCaching();
builder.AddRedisDistributedCache("redis");   // ім'я збігається з ресурсом AppHost

// Лаб. 08: Каталог — видавець подій про зміни товарів.
builder.AddRabbitMQClient("messaging");      // IConnection, health check і телеметрія
builder.Services.AddSingleton<IEventPublisher, EventPublisher>();

// gRPC-сервер із серверним interceptor'ом логування.

// --- Лаб. 07: health checks залежностей -----------------------------------
builder.Services.AddHealthChecks()
    .AddSqlServer(
        connectionString: builder.Configuration.GetConnectionString("CatalogDb")!,
        healthQuery: "SELECT 1;",
        name: "catalog-db",
        failureStatus: HealthStatus.Unhealthy,
        tags: ["database", "ready"],
        timeout: TimeSpan.FromSeconds(5))
    .AddRedis(
        redisConnectionString: builder.Configuration.GetConnectionString("redis") ?? "localhost:6379",
        name: "catalog-cache",
        failureStatus: HealthStatus.Degraded,     // сервіс працює й без кешу
        tags: ["cache", "ready"],
        timeout: TimeSpan.FromSeconds(3));

builder.Services.AddGrpcHealthChecks();
builder.Services.AddGrpc(options => options.Interceptors.Add<GrpcLoggingInterceptor>());
builder.Services.AddSingleton<GrpcLoggingInterceptor>();


// --- Шари: Api → Bll → Dal ---------------------------------------------------
builder.Services.AddCatalogDataAccess(builder.Configuration);
builder.Services.AddCatalogBusinessLogic();

// Лаб. 06: кеш-декоратор над IProductService (cache-aside + інвалідація при записі).
builder.Services.AddScoped<ProductService>();
// Лаб. 08: Publishing → Cached → ProductService. Події публікуються ПІСЛЯ
// успішного збереження змін, кеш інвалідовано ще раніше в декораторі.
builder.Services.AddScoped<IProductService>(sp => new PublishingProductService(
    new CachedProductService(
        sp.GetRequiredService<ProductService>(),
        sp.GetRequiredService<ITwoLevelCache>(),
        sp.GetRequiredService<ILogger<CachedProductService>>()),
    sp.GetRequiredService<IEventPublisher>(),
    sp.GetRequiredService<BusinessMetrics>(),
    sp.GetRequiredService<ILogger<PublishingProductService>>()));

// --- Централізована обробка помилок -----------------------------------------
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddProblemDetails();


// --- Лаб. 09: автентифікація через Keycloak й permission-авторизація -------
// Ключі підпису завантажуються з OIDC discovery document realm'а; сервіс
// валідує токен НЕЗАЛЕЖНО, не звертаючись до Identity Provider на кожен запит.
builder.Services.AddAuthentication()
    .AddKeycloakJwtBearer(
        serviceName: "keycloak",
        realm: builder.Configuration["Keycloak:Realm"] ?? "DevRealmDrivers",
        options =>
        {
            options.Audience = builder.Configuration["Keycloak:Audience"];
            options.RequireHttpsMetadata = !builder.Environment.IsDevelopment();
        });

builder.Services.AddPermissionAuthorization();
builder.Services.AddControllers();

// Помилки DataAnnotations теж у форматі ValidationProblemDetails.
builder.Services.Configure<ApiBehaviorOptions>(options =>
{
    options.InvalidModelStateResponseFactory = context =>
    {
        var problem = new ValidationProblemDetails(context.ModelState)
        {
            Status = StatusCodes.Status400BadRequest,
            Title = "Помилка валідації запиту",
            Type = "https://httpstatuses.io/400",
            Instance = $"{context.HttpContext.Request.Method} {context.HttpContext.Request.Path}"
        };
        problem.Extensions["traceId"] = context.HttpContext.TraceIdentifier;
        return new BadRequestObjectResult(problem) { ContentTypes = { "application/problem+json" } };
    };
});

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new Microsoft.OpenApi.Models.OpenApiInfo
    {
        Title = "ElectroShop Catalog API",
        Version = "v1",
        Description = "Мікросервіс каталогу (Лаб. 03): EF Core Code First, Repository/UoW, специфікації."
    });

    var xmlPath = Path.Combine(AppContext.BaseDirectory,
        $"{Assembly.GetExecutingAssembly().GetName().Name}.xml");
    if (File.Exists(xmlPath))
        options.IncludeXmlComments(xmlPath);
});

var app = builder.Build();

// --- Міграції + ідемпотентний сідінг (вимикається конфігурацією) -------------
await using (var scope = app.Services.CreateAsyncScope())
{
    var context = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
    var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();
    var seedDemoData = app.Configuration.GetValue("Catalog:SeedDemoData", true);

    await CatalogDbInitializer.MigrateAndSeedAsync(context, logger, seedDemoData);

    if (app.Environment.IsDevelopment())
        scope.ServiceProvider.GetRequiredService<IMapper>().ConfigurationProvider.AssertConfigurationIsValid();
}

app.UseExceptionHandler();        // єдиний обробник → ProblemDetails
app.UseStatusCodePages();

// Структурований лог кожного запиту з корисними властивостями.
app.UseServiceDefaults();      // CorrelationId + структурований лог запитів

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/swagger/v1/swagger.json", "ElectroShop Catalog API v1");
        options.DocumentTitle = "ElectroShop Catalog API";
    });
}

app.MapDefaultEndpoints();     // /health і /alive
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapGrpcService<CatalogGrpcService>();   // gRPC-ендпоінт каталогу
app.MapGrpcHealthChecksService();
app.MapHealthEndpoints();
app.MapGet("/health", () => Results.Ok(new { status = "Healthy" })).ExcludeFromDescription();

app.Run();
