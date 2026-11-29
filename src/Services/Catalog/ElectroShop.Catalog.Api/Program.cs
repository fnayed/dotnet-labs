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


// --- Шари: Api → Bll → Dal ---------------------------------------------------
builder.Services.AddCatalogDataAccess(builder.Configuration);
builder.Services.AddCatalogBusinessLogic();

// --- Централізована обробка помилок -----------------------------------------
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddProblemDetails();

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
app.MapControllers();
app.MapGet("/health", () => Results.Ok(new { status = "Healthy" })).ExcludeFromDescription();

app.Run();
