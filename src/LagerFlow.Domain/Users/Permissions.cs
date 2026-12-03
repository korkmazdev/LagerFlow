namespace LagerFlow.Domain.Users;

/// <summary>
/// What each role is allowed to do. Single source of truth: the API builds its
/// authorization policies from this, and sends the list to the frontend at login
/// so the UI doesn't have its own copy of the role rules.
///
/// Checking permissions (not role names) in the code means adding a role later
/// is a change in one place.
/// </summary>
public static class Permissions
{
    public const string CatalogManage = "catalog.manage";         // create / edit products
    public const string StockManage = "stock.manage";             // restock, stock history
    public const string OrdersProcess = "orders.process";         // see all orders, confirm / ship / cancel any
    public const string DashboardView = "dashboard.view";
    public const string IntegrationManage = "integration.manage"; // ERP dead-letter queue
    public const string UsersManage = "users.manage";             // users, roles, security log

    public static readonly IReadOnlyList<string> All =
        [CatalogManage, StockManage, OrdersProcess, DashboardView, IntegrationManage, UsersManage];

    private static readonly Dictionary<string, string[]> ByRole = new()
    {
        [Roles.Admin] = [.. All],
        [Roles.Warehouse] = [StockManage, OrdersProcess, DashboardView],
        [Roles.User] = []
    };

    public static IReadOnlyList<string> ForRole(string role) => ByRole.GetValueOrDefault(role) ?? [];

    public static IReadOnlyList<string> RolesWith(string permission) =>
        ByRole.Where(kv => kv.Value.Contains(permission)).Select(kv => kv.Key).ToList();
}
