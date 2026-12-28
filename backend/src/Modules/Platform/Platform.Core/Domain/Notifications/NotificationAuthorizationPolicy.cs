namespace Construction.Platform.Core.Domain.Notifications;

/// <summary>
/// Central policy mapping notification template codes to the resource permission required to read,
/// count, or mutate the notification at inbox read time. Direct-recipient and platform-level
/// notifications (e.g. approvals, file scans, invitations, daily digests) return <c>null</c> and
/// remain visible to their addressed recipient subject to tenant and project-membership checks.
/// </summary>
public static class NotificationAuthorizationPolicy
{
    private static readonly Dictionary<string, string> RequiredPermissions =
        new(StringComparer.Ordinal)
        {
            // Cash
            ["cash.forecast_refreshed"] = "cash.forecast.view",
            ["cash.shortfall_detected"] = "cash.forecast.view",

            // Cost
            ["cost.budget_approved"] = "cost.budget.view",
            ["cost.budget_revised"] = "cost.budget.view",

            // Contracts
            ["con.guarantee.expiring"] = "contracts.guarantee.view",
            ["con.guarantee.expired"] = "contracts.guarantee.manage",

            // Core
            ["COR_FISCAL_YEAR_MISSING"] = "core.fiscal_calendar.manage",
            ["COR_FX_STALE"] = "core.exchange_rate.manage",
            ["COR_QUALIFICATION_EXPIRING"] = "core.party.manage",

            // Planning / Site requests
            ["plan.site_request.confirmed"] = "planning.site_request.view",
            ["plan.site_request.completed"] = "planning.site_request.view",
            ["plan.site_request.cancelled"] = "planning.site_request.view",

            // Procurement
            ["prc.purchase_order.issued"] = "procurement.purchase_order.view",
            ["prc.purchase_order.changed"] = "procurement.purchase_order.view",
            ["prc.purchase_request.approved"] = "procurement.purchase_request.view",
            ["prc.purchase_request.cancelled"] = "procurement.purchase_request.view",
            ["prc.supplier_invoice.disputed"] = "procurement.supplier_invoice.view",
            ["prc.supplier_invoice.posted"] = "procurement.supplier_invoice.view",
            ["prc.payment_scheduled"] = "procurement.payment_batch.view",
            ["prc.goods_receipt.posted"] = "procurement.goods_receipt.view",
        };

    public static IReadOnlyDictionary<string, string> TemplatePermissions => RequiredPermissions;

    /// <summary>
    /// Returns the required permission code for <paramref name="templateCode"/>, or <c>null</c>
    /// when the notification is authorized for its addressed recipient without an extra resource permission.
    /// </summary>
    public static string? RequiredPermissionFor(string? templateCode)
    {
        if (string.IsNullOrWhiteSpace(templateCode))
        {
            return null;
        }

        return RequiredPermissions.TryGetValue(templateCode.Trim(), out var permission)
            ? permission
            : null;
    }

    /// <summary>
    /// True when <paramref name="userPermissions"/> satisfies the read-time policy for
    /// <paramref name="templateCode"/>.
    /// </summary>
    public static bool IsAuthorized(string? templateCode, IReadOnlySet<string> userPermissions)
    {
        ArgumentNullException.ThrowIfNull(userPermissions);
        var required = RequiredPermissionFor(templateCode);
        return required is null || userPermissions.Contains(required);
    }

    /// <summary>
    /// Returns all resource-scoped template codes whose required permission is NOT held by the user,
    /// enabling single-query SQL filtering with no N+1 permission lookups and accurate pagination.
    /// </summary>
    public static string[] GetBlockedTemplateCodes(IReadOnlySet<string> userPermissions)
    {
        ArgumentNullException.ThrowIfNull(userPermissions);
        var blocked = new List<string>();
        foreach (var (templateCode, permission) in RequiredPermissions)
        {
            if (!userPermissions.Contains(permission))
            {
                blocked.Add(templateCode);
            }
        }
        return [.. blocked];
    }
}
