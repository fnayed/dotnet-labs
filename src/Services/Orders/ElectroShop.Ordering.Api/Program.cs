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


// --- Шари застосунку: Api → Bll → Dal ---------------------------------------
// Рядок підключення береться з ConnectionStrings:OrderingDb і може бути
// перевизначений змінною оточення ConnectionStrings__OrderingDb
// (подвійне підкреслення замість двокрапки). Саме її підставляє Aspire.
builder.Services.AddDataAccessLayer(builder.Configuration);
builder.Services.AddBusinessLogicLayer();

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
app.MapControllers();

// Проста перевірка живості (детальні health checks — Лаб. 07).
app.MapGet("/health", () => Results.Ok(new { status = "Healthy" })).ExcludeFromDescription();

app.Run();
