using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ElectroShop.ServiceDefaults.Authorization;

/// <summary>
/// Вимога permission для конкретного endpoint.
///
/// РОЛІ визначені централізовано в Keycloak, але РІШЕННЯ «пропустити чи
/// відхилити» ухвалює кожен мікросервіс ЛОКАЛЬНО — читаючи permissions із
/// JWT, без звернення до Identity Provider на кожен запит.
/// </summary>
public sealed class PermissionRequirement : IAuthorizationRequirement
{
    public PermissionRequirement(string permission) => Permission = permission;

    public string Permission { get; }
}

/// <summary>
/// Читає claim <c>authorization.permissions</c> (Keycloak UMA) або
/// <c>permissions</c>/<c>scope</c> і перевіряє наявність потрібного дозволу.
/// Формат Keycloak: [{ "rsid": "...", "rsname": "orders-api", "scopes": ["orders:read"] }].
/// </summary>
public sealed class PermissionAuthorizationHandler : AuthorizationHandler<PermissionRequirement>
{
    private readonly ILogger<PermissionAuthorizationHandler> _logger;

    public PermissionAuthorizationHandler(ILogger<PermissionAuthorizationHandler> logger) => _logger = logger;

    protected override Task HandleRequirementAsync(
        AuthorizationHandlerContext context, PermissionRequirement requirement)
    {
        var permissions = ExtractPermissions(context).ToHashSet(StringComparer.OrdinalIgnoreCase);

        if (permissions.Contains(requirement.Permission))
        {
            context.Succeed(requirement);
        }
        else
        {
            _logger.LogWarning(
                "Доступ відхилено: потрібен permission {Required}, у токені {Granted}",
                requirement.Permission, string.Join(", ", permissions));
        }

        return Task.CompletedTask;
    }

    private static IEnumerable<string> ExtractPermissions(AuthorizationHandlerContext context)
    {
        // 1) Keycloak Authorization Services: claim authorization.permissions
        foreach (var claim in context.User.FindAll("authorization.permissions"))
        {
            IEnumerable<string>? scopes = null;
            try
            {
                scopes = JsonSerializer.Deserialize<List<KeycloakPermission>>(claim.Value)
                    ?.SelectMany(p => p.Scopes ?? []);
            }
            catch (JsonException)
            {
                // claim може бути простим рядком — обробляється нижче
            }

            if (scopes is not null)
                foreach (var scope in scopes)
                    yield return scope;
        }

        // 2) Простий список permissions (власний Auth Service).
        foreach (var claim in context.User.FindAll("permissions"))
            yield return claim.Value;

        // 3) OAuth scope (IdentityServer): "orders.read orders.write".
        foreach (var claim in context.User.FindAll("scope"))
            foreach (var scope in claim.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                yield return scope;
    }

    private sealed record KeycloakPermission(string? Rsid, string? Rsname, List<string>? Scopes);
}

/// <summary>
/// Атрибут на endpoint: [RequirePermission("orders:create")].
/// Відсутність дозволу дає 403 (а не 500) — рішення ухвалює політика
/// авторизації ASP.NET Core.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
public sealed class RequirePermissionAttribute : AuthorizeAttribute
{
    public const string PolicyPrefix = "permission:";

    public RequirePermissionAttribute(string permission) => Policy = PolicyPrefix + permission;
}

/// <summary>
/// Створює політику на кожен permission «на льоту» — не доводиться
/// перелічувати всі дозволи в Program.cs.
/// </summary>
public sealed class PermissionPolicyProvider : IAuthorizationPolicyProvider
{
    private readonly DefaultAuthorizationPolicyProvider _fallback;

    public PermissionPolicyProvider(Microsoft.Extensions.Options.IOptions<AuthorizationOptions> options)
        => _fallback = new DefaultAuthorizationPolicyProvider(options);

    public Task<AuthorizationPolicy> GetDefaultPolicyAsync() => _fallback.GetDefaultPolicyAsync();

    public Task<AuthorizationPolicy?> GetFallbackPolicyAsync() => _fallback.GetFallbackPolicyAsync();

    public Task<AuthorizationPolicy?> GetPolicyAsync(string policyName)
    {
        if (!policyName.StartsWith(RequirePermissionAttribute.PolicyPrefix, StringComparison.OrdinalIgnoreCase))
            return _fallback.GetPolicyAsync(policyName);

        var permission = policyName[RequirePermissionAttribute.PolicyPrefix.Length..];

        var policy = new AuthorizationPolicyBuilder()
            .RequireAuthenticatedUser()
            .AddRequirements(new PermissionRequirement(permission))
            .Build();

        return Task.FromResult<AuthorizationPolicy?>(policy);
    }
}

public static class PermissionAuthorizationExtensions
{
    /// <summary>Реєструє permission-based авторизацію в мікросервісі.</summary>
    public static IServiceCollection AddPermissionAuthorization(this IServiceCollection services)
    {
        services.AddSingleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>();
        services.AddSingleton<IAuthorizationHandler, PermissionAuthorizationHandler>();
        services.AddAuthorization();

        return services;
    }
}
