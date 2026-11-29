using Pulumi;
using Pulumi.Keycloak;
using Pulumi.Keycloak.Inputs;
using Pulumi.Keycloak.OpenId;

namespace ElectroShop.Infrastructure;

/// <summary>
/// Infrastructure as Code: realm, resource servers, ролі, clients і тестові
/// користувачі Keycloak описані кодом, який рев'юється і версіюється.
///
///   pulumi preview   — показує, що саме буде створено
///   pulumi up        — створює інфраструктуру
///   pulumi destroy   — прибирає після демонстрації
/// </summary>
public sealed class KeycloakStack : Stack
{
    private const string RealmName = "DevRealmDrivers";

    public KeycloakStack()
    {
        // --- Realm -----------------------------------------------------------
        var realm = new Realm(RealmName, new RealmArgs
        {
            RealmName = RealmName,
            Enabled = true,
            DisplayName = "ElectroShop Dev Realm",
            RegistrationAllowed = true,
            ResetPasswordAllowed = true,
            VerifyEmail = false,
            LoginWithEmailAllowed = true,
            AccessTokenLifespan = "15m",
            SsoSessionIdleTimeout = "30m"
        });

        // --- Realm-ролі ------------------------------------------------------
        var adminRole = new Role("admin-role", new RoleArgs
        {
            RealmId = realm.Id,
            Name = "admin",
            Description = "Повний доступ до всіх ресурсів, включно з платежами"
        });

        var managerRole = new Role("manager-role", new RoleArgs
        {
            RealmId = realm.Id,
            Name = "manager",
            Description = "Керування замовленнями й каталогом без видалення"
        });

        var userRole = new Role("user-role", new RoleArgs
        {
            RealmId = realm.Id,
            Name = "user",
            Description = "Базовий доступ: читання та створення власних замовлень"
        });

        var guestRole = new Role("guest-role", new RoleArgs
        {
            RealmId = realm.Id,
            Name = "guest",
            Description = "Лише публічний перегляд каталогу"
        });

        // --- Resource Servers (по одному на мікросервіс) ---------------------
        // Resource Server — це client із увімкненою Authorization, на якому
        // визначено scopes; звичайний client лише отримує токени.
        var ordersApi = CreateResourceServer(realm, "orders-api",
            ["orders:read", "orders:create", "orders:update", "orders:delete", "orders:approve"]);

        var productsApi = CreateResourceServer(realm, "products-api",
            ["products:read", "products:create", "products:update", "products:delete", "products:publish"]);

        // payments-api СВІДОМО не видає permissions нікому, крім admin:
        // платежі — найчутливіший ресурс системи.
        var paymentsApi = CreateResourceServer(realm, "payments-api",
            ["payments:read", "payments:create", "payments:refund"]);

        // --- Clients ---------------------------------------------------------
        // Authorization Code Flow: людина за браузером.
        var postman = CreateAuthorizationCodeClient(realm, "orders.postman",
            ["https://oauth.pstmn.io/v1/callback"]);

        var swagger = CreateAuthorizationCodeClient(realm, "orders.swagger",
            ["http://localhost:5000/swagger/oauth2-redirect.html"]);

        // Client Credentials Flow: сервіс-до-сервісу (Aggregator).
        var aggregator = new Pulumi.Keycloak.OpenId.Client("orders.bff", new ClientArgs
        {
            RealmId = realm.Id,
            ClientId = "orders.bff",
            Name = "ElectroShop Aggregator (M2M)",
            AccessType = "CONFIDENTIAL",
            ServiceAccountsEnabled = true,
            StandardFlowEnabled = false,
            DirectAccessGrantsEnabled = false
        });

        // --- Тестові користувачі --------------------------------------------
        CreateUser(realm, "alice", "alice@electroshop.local", adminRole.Name);
        CreateUser(realm, "john.manager", "john@electroshop.local", managerRole.Name);
        CreateUser(realm, "bob", "bob@electroshop.local", userRole.Name);
        CreateUser(realm, "guest.user", "guest@electroshop.local", guestRole.Name);

        // --- Outputs ---------------------------------------------------------
        RealmUrl = Output.Format($"http://localhost:8080/realms/{realm.RealmName}");
        AdminConsoleUrl = Output.Create("http://localhost:8080/admin");
        PostmanClientId = postman.ClientId;
        SwaggerClientId = swagger.ClientId;
        AggregatorClientId = aggregator.ClientId;
        AggregatorClientSecret = Output.CreateSecret(aggregator.ClientSecret);
    }

    [Output] public Output<string> RealmUrl { get; private set; }
    [Output] public Output<string> AdminConsoleUrl { get; private set; }
    [Output] public Output<string> PostmanClientId { get; private set; }
    [Output] public Output<string> SwaggerClientId { get; private set; }
    [Output] public Output<string> AggregatorClientId { get; private set; }
    [Output] public Output<string> AggregatorClientSecret { get; private set; }

    /// <summary>Resource Server = client з Authorization Services і набором scopes.</summary>
    private static Pulumi.Keycloak.OpenId.Client CreateResourceServer(
        Realm realm, string clientId, string[] scopes)
    {
        var client = new Pulumi.Keycloak.OpenId.Client(clientId, new ClientArgs
        {
            RealmId = realm.Id,
            ClientId = clientId,
            Name = clientId,
            AccessType = "CONFIDENTIAL",
            ServiceAccountsEnabled = true,
            StandardFlowEnabled = false,
            Authorization = new ClientAuthorizationArgs
            {
                PolicyEnforcementMode = "ENFORCING",
                DecisionStrategy = "UNANIMOUS"
            }
        });

        foreach (var scope in scopes)
        {
            _ = new Pulumi.Keycloak.OpenId.ClientScope($"{clientId}-{scope.Replace(':', '-')}",
                new ClientScopeArgs
                {
                    RealmId = realm.Id,
                    Name = scope,
                    Description = $"Дозвіл {scope} на {clientId}"
                });
        }

        return client;
    }

    private static Pulumi.Keycloak.OpenId.Client CreateAuthorizationCodeClient(
        Realm realm, string clientId, string[] redirectUris)
        => new(clientId, new ClientArgs
        {
            RealmId = realm.Id,
            ClientId = clientId,
            Name = clientId,
            AccessType = "PUBLIC",                 // SPA / Postman
            StandardFlowEnabled = true,
            ValidRedirectUris = redirectUris,
            PkceCodeChallengeMethod = "S256"       // PKCE обов'язковий для public client
        });

    private static void CreateUser(Realm realm, string username, string email, Output<string> roleName)
    {
        var user = new User(username, new UserArgs
        {
            RealmId = realm.Id,
            Username = username,
            Email = email,
            EmailVerified = true,
            Enabled = true,
            InitialPassword = new UserInitialPasswordArgs
            {
                Value = "Temp123!",
                Temporary = true               // користувач змінить пароль при першому вході
            }
        });

        _ = new UserRoles($"{username}-roles", new UserRolesArgs
        {
            RealmId = realm.Id,
            UserId = user.Id,
            RoleIds = { roleName.Apply(n => n) }
        });
    }
}
