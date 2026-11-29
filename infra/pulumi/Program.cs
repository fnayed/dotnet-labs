using System.Threading.Tasks;
using Pulumi;

namespace ElectroShop.Infrastructure;

internal static class Program
{
    /// <summary>
    /// Точка входу Pulumi:
    ///   pulumi preview  — що буде створено
    ///   pulumi up       — створити realm, clients, ролі, користувачів
    ///   pulumi destroy  — прибрати після демонстрації
    /// </summary>
    public static Task<int> Main() => Deployment.RunAsync<KeycloakStack>();
}
