using ElectroShop.ServiceDefaults.Authorization;
using ElectroShop.Ordering.Api.Messaging;
using ElectroShop.Ordering.Api.Infrastructure;
using ElectroShop.Ordering.Bll.Services;
using ElectroShop.ServiceDefaults.Metrics;
using ElectroShop.ServiceDefaults.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using ElectroShop.Ordering.Api.Grpc;
using ElectroShop.ServiceDefaults.Caching;
using ElectroShop.ServiceDefaults.Grpc;
using ElectroShop.ServiceDefaults;
using System.Reflection;
using AutoMapper;
using ElectroShop.Ordering.Api.Infrastructure;
using ElectroShop.Ordering.Bll;
using ElectroShop.Ordering.Dal.Infrastructure;
using Microsoft.AspNetCore.Mvc;

var builder = WebApplication.CreateBuilder(args);

// Лаб. 05: спільні логування, трасування, health checks і service discovery —
// єдина обов'язкова зміна в сервісі з попередніх робіт.
builder.AddServiceDefaults();

// Лаб. 06: кеш L1 (IMemoryCache з обмеженням розміру) + L2 (Redis) і метрики.
builder.AddPlatformCaching();
builder.AddRedisDistributedCache("redis");   // ім'я збігається з ресурсом AppHost

// Лаб. 08: споживач подій Каталогу — оновлює локальну копію довідника.
builder.AddRabbitMQClient("messaging");
builder.Services.AddScoped<IProcessedEventStore, SqlProcessedEventStore>();
builder.Services.AddHostedService<CatalogSyncConsumer>();

// gRPC-сервер із серверним interceptor'ом логування.

// --- Лаб. 07: health checks залежностей -----------------------------------
// Перевірки легкі (SELECT 1 / PING) — вони виконуються регулярно.
builder.Services.AddHealthChecks()
    .AddSqlServer(
        connectionString: builder.Configuration.GetConnectionString("OrderingDb")!,
        healthQuery: "SELECT 1;",
        name: "orders-db",
        failureStatus: HealthStatus.Unhealthy,
        tags: ["database", "ready"],
        timeout: TimeSpan.FromSeconds(5))
    .AddRedis(
        redisConnectionString: builder.Configuration.GetConnectionString("redis") ?? "localhost:6379",
        name: "orders-cache",
        failureStatus: HealthStatus.Degraded,     // кеш — НЕобов'язкова залежність
        tags: ["cache", "ready"],
        timeout: TimeSpan.FromSeconds(3));

// Стандартний gRPC Health Checking Protocol — його опитує Aggregator.
builder.Services.AddGrpcHealthChecks();
builder.Services.AddGrpc(options => options.Interceptors.Add<GrpcLoggingInterceptor>());
builder.Services.AddSingleton<GrpcLoggingInterceptor>();


// --- Шари застосунку: Api → Bll → Dal ---------------------------------------
// Рядок підключення береться з ConnectionStrings:OrderingDb і може бути
// перевизначений змінною оточення ConnectionStrings__OrderingDb
// (подвійне підкреслення замість двокрапки). Саме її підставляє Aspire.
builder.Services.AddDataAccessLayer(builder.Configuration);
builder.Services.AddBusinessLogicLayer();

// Лаб. 07: декоратор з бізнес-метриками (orders.created, orders.confirmed,
// orders.operation.duration) — бізнес-логіка Лаб. 02 не змінюється.
builder.Services.AddScoped<OrderService>();
builder.Services.AddScoped<IOrderService>(sp => new MeteredOrderService(
    sp.GetRequiredService<OrderService>(),
    sp.GetRequiredService<BusinessMetrics>()));

// --- Єдиний обробник помилок + ProblemDetails (RFC 9457) --------------------
builder.Services.AddExceptionHandler<DomainExceptionHandler>();
builder.Services.AddProblemDetails(options =>
{
    options.CustomizeProblemDetails = context =>
    {
        if (!context.ProblemDetails.Extensions.ContainsKey("traceId"))
            context.ProblemDetails.Extensions["traceId"] = context.HttpContext.TraceIdentifier;
        context.ProblemDetails.Instance ??=
            $"{context.HttpContext.Request.Method} {context.HttpContext.Request.Path}";
    };
});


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

// Помилки модельної валідації (DataAnnotations) теж у форматі ProblemDetails.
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

// --- OpenAPI / Swagger -------------------------------------------------------
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new Microsoft.OpenApi.Models.OpenApiInfo
    {
        Title = "ElectroShop Ordering API",
        Version = "v1",
        Description = "Мікросервіс замовлень (Лаб. 02): DAL на ADO.NET + Dapper, BLL, Web/API."
    });

    var xmlFile = $"{Assembly.GetExecutingAssembly().GetName().Name}.xml";
    var xmlPath = Path.Combine(AppContext.BaseDirectory, xmlFile);
    if (File.Exists(xmlPath))
        options.IncludeXmlComments(xmlPath);
});

var app = builder.Build();

// Перевірка конфігурації мапінгу — помилка профілю видно відразу, а не в рантаймі.
if (app.Environment.IsDevelopment())
{
    app.Services.GetRequiredService<IMapper>().ConfigurationProvider.AssertConfigurationIsValid();
}

app.UseExceptionHandler();        // глобальний обробник → ProblemDetails
app.UseStatusCodePages();
app.UseServiceDefaults();      // CorrelationId + структурований лог запитів

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/swagger/v1/swagger.json", "ElectroShop Ordering API v1");
        options.DocumentTitle = "ElectroShop Ordering API";
    });
}

app.MapDefaultEndpoints();     // /health і /alive
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapGrpcService<OrdersGrpcService>();    // gRPC-ендпоінт замовлень
app.MapGrpcHealthChecksService();            // gRPC health endpoint
app.MapHealthEndpoints();                    // /health/live, /health/ready, /health

// Проста перевірка живості (детальні health checks — Лаб. 07).
app.MapGet("/health", () => Results.Ok(new { status = "Healthy" })).ExcludeFromDescription();

app.Run();
