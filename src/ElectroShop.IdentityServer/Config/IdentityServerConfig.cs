using Duende.IdentityServer.Models;

namespace ElectroShop.IdentityServer.Config;

/// <summary>
/// Конфігурація OAuth 2.0 / OpenID Connect: ресурси, scopes і clients.
///
/// Scopes дають fine-grained доступ — окремий дозвіл на кожну дію, а не
/// «все або нічого».
/// </summary>
public static class IdentityServerConfig
{
    /// <summary>OpenID Connect поверх OAuth 2.0: identity-ресурси про користувача.</summary>
    public static IEnumerable<IdentityResource> IdentityResources =>
    [
        new IdentityResources.OpenId(),
        new IdentityResources.Profile(),
        new IdentityResources.Email()
    ];

    /// <summary>Гранульовані дозволи на дії.</summary>
    public static IEnumerable<ApiScope> ApiScopes =>
    [
        new("orders.read", "Читання замовлень"),
        new("orders.write", "Створення та зміна замовлень"),
        new("products.read", "Читання каталогу"),
        new("products.write", "Зміна каталогу"),
        new("payments.read", "Читання платежів"),
        new("payments.write", "Проведення платежів")
    ];

    /// <summary>Один ApiResource на мікросервіс — він стає audience токена.</summary>
    public static IEnumerable<ApiResource> ApiResources =>
    [
        new("orders_api", "Orders Service")
        {
            Scopes = { "orders.read", "orders.write" }
        },
        new("products_api", "Catalog Service")
        {
            Scopes = { "products.read", "products.write" }
        },
        new("payments_api", "Payments Service")
        {
            Scopes = { "payments.read", "payments.write" }
        }
    ];

    public static IEnumerable<Client> Clients =>
    [
        // --- Machine-to-machine: Aggregator ---------------------------------
        // Client Credentials НЕ містить user context — лише ідентичність сервісу
        // (у токені немає claim sub з ідентифікатором користувача).
        new Client
        {
            ClientId = "aggregator",
            ClientName = "ElectroShop Aggregator (M2M)",
            AllowedGrantTypes = GrantTypes.ClientCredentials,
            ClientSecrets = { new Secret("aggregator-secret".Sha256()) },
            AllowedScopes = { "orders.read", "products.read" },
            AccessTokenLifetime = 3600
        },

        // --- Authorization Code Flow: Postman (confidential client) ---------
        new Client
        {
            ClientId = "postman",
            ClientName = "Postman (Authorization Code)",
            AllowedGrantTypes = GrantTypes.Code,
            ClientSecrets = { new Secret("postman-secret".Sha256()) },
            RequirePkce = true,
            RedirectUris = { "https://oauth.pstmn.io/v1/callback" },
            PostLogoutRedirectUris = { "https://oauth.pstmn.io/v1/callback" },
            AllowedScopes = { "openid", "profile", "email", "orders.read", "orders.write", "products.read" },
            AllowOfflineAccess = true,          // refresh token
            AccessTokenLifetime = 900           // 15 хвилин
        },

        // --- Authorization Code Flow + PKCE: Swagger (public client) --------
        // PKCE ОБОВ'ЯЗКОВИЙ для public client: секрет у браузері чи мобільному
        // застосунку зберегти неможливо, тому код обміну захищається
        // code_verifier/code_challenge.
        new Client
        {
            ClientId = "swagger",
            ClientName = "Swagger UI (public + PKCE)",
            AllowedGrantTypes = GrantTypes.Code,
            RequireClientSecret = false,        // public client
            RequirePkce = true,
            RedirectUris = { "http://localhost:5000/swagger/oauth2-redirect.html" },
            AllowedCorsOrigins = { "http://localhost:5000" },
            AllowedScopes = { "openid", "profile", "orders.read", "products.read" },
            AccessTokenLifetime = 900
        }
    ];
}
