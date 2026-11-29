using ElectroShop.IdentityServer.Config;
using ElectroShop.ServiceDefaults;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

var connectionString = builder.Configuration.GetConnectionString("IdentityServerDb")
    ?? throw new InvalidOperationException("Не задано рядок підключення IdentityServerDb.");

var migrationsAssembly = typeof(Program).Assembly.GetName().Name;

// IdentityServer живе в ОКРЕМІЙ базі від бізнес-сервісів — ізоляція безпеки.
builder.Services.AddIdentityServer(options =>
    {
        options.IssuerUri = builder.Configuration["IdentityServer:IssuerUri"];
        options.Events.RaiseErrorEvents = true;
        options.Events.RaiseFailureEvents = true;
        options.Events.RaiseSuccessEvents = true;
    })
    // Конфігурація in-memory: простіше для навчального стенду. Для EF-сховищ
    // замість цих трьох рядків використовують AddConfigurationStore /
    // AddOperationalStore і міграції ConfigurationDbContext / PersistedGrantDbContext.
    .AddInMemoryIdentityResources(IdentityServerConfig.IdentityResources)
    .AddInMemoryApiScopes(IdentityServerConfig.ApiScopes)
    .AddInMemoryApiResources(IdentityServerConfig.ApiResources)
    .AddInMemoryClients(IdentityServerConfig.Clients)
    .AddDeveloperSigningCredential();   // лише для розробки

builder.Services.AddRazorPages();       // сторінки логіну/consent (Quickstart UI)

var app = builder.Build();

app.UseServiceDefaults();
app.MapDefaultEndpoints();

app.UseStaticFiles();
app.UseRouting();

app.UseIdentityServer();                // /connect/authorize, /connect/token, discovery
app.UseAuthorization();

app.MapRazorPages().RequireAuthorization();

app.MapGet("/", () => Results.Ok(new
{
    service = "ElectroShop IdentityServer",
    discovery = "/.well-known/openid-configuration",
    flows = new[]
    {
        "authorization_code + PKCE (postman, swagger)",
        "client_credentials (aggregator)"
    }
}));

app.Run();
