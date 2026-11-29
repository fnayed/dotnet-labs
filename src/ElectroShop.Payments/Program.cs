using ElectroShop.ServiceDefaults;
using ElectroShop.ServiceDefaults.Authorization;
using ElectroShop.ServiceDefaults.HealthChecks;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

// --- Keycloak як Identity Provider ----------------------------------------
// AddKeycloakJwtBearer знаходить Keycloak через service discovery і сам
// завантажує ключі підпису з OIDC discovery document realm'а.
builder.Services.AddAuthentication()
    .AddKeycloakJwtBearer(
        serviceName: "keycloak",
        realm: builder.Configuration["Keycloak:Realm"] ?? "DevRealmDrivers",
        options =>
        {
            options.Audience = builder.Configuration["Keycloak:Audience"] ?? "payments-api";
            // У розробці Keycloak працює по HTTP — у production обов'язково HTTPS.
            options.RequireHttpsMetadata = !builder.Environment.IsDevelopment();
        });

// Permission-based авторизація: рішення ухвалюється ЛОКАЛЬНО за claim'ами JWT.
builder.Services.AddPermissionAuthorization();

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var app = builder.Build();

app.UseServiceDefaults();
app.MapDefaultEndpoints();
app.MapHealthEndpoints();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

app.Run();
