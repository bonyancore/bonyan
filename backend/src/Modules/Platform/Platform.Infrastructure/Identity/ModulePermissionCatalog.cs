using Construction.Platform.Core.Domain.Identity;

namespace Construction.Platform.Infrastructure.Identity;

/// <summary>Module-owned permissions that participate in the shared RBAC catalogue.</summary>
public static class ModulePermissionCatalog
{
    private static readonly IReadOnlyDictionary<string, string[]> DefaultRoleGrants =
        new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            ["procurement.purchase_request.create"] = ["tenant_admin", "procurement_officer"],
            ["procurement.purchase_request.view"] = ["tenant_admin", "procurement_officer", "project_manager", "superintendent", "foreman", "cost_qs_engineer"],
            ["procurement.price.view"] = ["tenant_admin", "procurement_officer", "project_manager", "finance_controller", "cost_qs_engineer"]
        };

    public static readonly IReadOnlyList<PermissionCatalogSeed> Catalog =
    [
        new(
            "procurement.purchase_request.create", "procurement", "purchase_request", "create",
            "إنشاء طلب شراء", "Create Purchase Request", "Create and submit manual purchase requests",
            IsProjectScoped: true),
        new(
            "procurement.purchase_request.view", "procurement", "purchase_request", "view",
            "عرض طلبات الشراء", "View Purchase Requests", "View purchase requests within accessible projects",
            IsProjectScoped: true),
        new(
            "procurement.price.view", "procurement", "price", "view",
            "عرض الأسعار", "View Procurement Prices", "View estimated purchase prices",
            IsProjectScoped: true,
            IsSensitive: true)
    ];

    public static readonly IReadOnlySet<string> All = new HashSet<string>(
        Catalog.Select(permission => permission.Code),
        StringComparer.Ordinal);

    public static IReadOnlyList<SystemRoleTemplate> ApplyDefaultRoleGrants(
        IReadOnlyList<SystemRoleTemplate> templates,
        IReadOnlySet<string> availablePermissionCodes)
    {
        return templates.Select(template =>
        {
            var moduleGrants = DefaultRoleGrants
                .Where(pair => availablePermissionCodes.Contains(pair.Key) && pair.Value.Contains(template.Code, StringComparer.Ordinal))
                .Select(pair => new RoleGrantTemplate(pair.Key, FieldScope.All));
            return template with { Grants = template.Grants.Concat(moduleGrants).ToArray() };
        }).ToArray();
    }
}
