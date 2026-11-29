using Reviews.WebApi.Messaging;
using ElectroShop.ServiceDefaults.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using ElectroShop.ServiceDefaults.Caching;
using ElectroShop.ServiceDefaults.Grpc;
using Reviews.WebApi.Grpc;
using ElectroShop.ServiceDefaults;
using System.Reflection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Reviews.Application;
using Reviews.Infrastructure;
using Reviews.Infrastructure.Configuration;
using Reviews.Infrastructure.Seeding;
using Reviews.WebApi.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

// Лаб. 05: спільні логування, трасування, health checks і service discovery —
// єдина обов'язкова зміна в сервісі з попередніх робіт.
builder.AddServiceDefaults();

// Лаб. 06: кеш L1 (IMemoryCache з обмеженням розміру) + L2 (Redis) і метрики.
builder.AddPlatformCaching();
builder.AddRedisDistributedCache("redis");   // ім'я збігається з ресурсом AppHost

// Лаб. 08: споживач подій Каталогу — оновлює денормалізований productName.
builder.AddRabbitMQClient("messaging");
builder.Services.AddScoped<IProcessedEventStore, MongoProcessedEventStore>();
builder.Services.AddHostedService<CatalogSyncConsumer>();

// gRPC-сервер із серверним interceptor'ом логування.

// --- Лаб. 07: health checks залежностей -----------------------------------
builder.Services.AddHealthChecks()
    .AddMongoDb(
        sp => sp.GetRequiredService<Reviews.Infrastructure.Persistence.MongoDbContext>().Client,
        name: "reviews-db",
        failureStatus: HealthStatus.Unhealthy,
        tags: ["database", "ready"],
        timeout: TimeSpan.FromSeconds(5))
    .AddRedis(
        redisConnectionString: builder.Configuration.GetConnectionString("redis") ?? "localhost:6379",
        name: "reviews-cache",
        failureStatus: HealthStatus.Degraded,
        tags: ["cache", "ready"],
        timeout: TimeSpan.FromSeconds(3));

builder.Services.AddGrpcHealthChecks();
builder.Services.AddGrpc(options => options.Interceptors.Add<GrpcLoggingInterceptor>());
builder.Services.AddSingleton<GrpcLoggingInterceptor>();


// --- Кожен шар реєструє себе власним методом розширення ---------------------
builder.Services.AddApplication();                               // MediatR + behaviors + валідатори
builder.Services.AddInfrastructure(builder.Configuration);       // MongoDB, репозиторії, запити
builder.Services.AddAutoMapper(Assembly.GetExecutingAssembly()); // профілі Presentation

// --- Централізована обробка помилок (включно з MongoDB-винятками) -----------
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddProblemDetails();

builder.Services.AddControllers();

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
        Title = "ElectroShop Reviews API",
        Version = "v1",
        Description = "Мікросервіс відгуків (Лаб. 04): Clean Architecture, CQRS з MediatR, MongoDB."
    });

    var xmlPath = Path.Combine(AppContext.BaseDirectory,
        $"{Assembly.GetExecutingAssembly().GetName().Name}.xml");
    if (File.Exists(xmlPath))
        options.IncludeXmlComments(xmlPath);
});

var app = builder.Build();

// --- Старт: індекси MongoDB + ідемпотентний сідінг --------------------------
await using (var scope = app.Services.CreateAsyncScope())
{
    var settings = scope.ServiceProvider.GetRequiredService<IOptions<MongoDbSettings>>().Value;

    await scope.ServiceProvider.GetRequiredService<IIndexCreationService>().CreateIndexesAsync();

    if (settings.SeedData)
        await scope.ServiceProvider.GetRequiredService<IDataSeeder>().SeedAsync();
}

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseServiceDefaults();      // CorrelationId + структурований лог запитів

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/swagger/v1/swagger.json", "ElectroShop Reviews API v1");
        options.DocumentTitle = "ElectroShop Reviews API";
    });
}

app.MapDefaultEndpoints();     // /health і /alive
app.MapControllers();
app.MapGrpcService<ReviewsGrpcService>();   // gRPC-ендпоінт відгуків
app.MapGrpcHealthChecksService();
app.MapHealthEndpoints();
app.MapGet("/health", () => Results.Ok(new { status = "Healthy" })).ExcludeFromDescription();

app.Run();
