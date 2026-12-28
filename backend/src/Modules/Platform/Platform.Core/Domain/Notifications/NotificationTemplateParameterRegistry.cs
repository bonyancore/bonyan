namespace Construction.Platform.Core.Domain.Notifications;

/// <summary>
/// Authoritative registry mapping every notification template code to the parameter names
/// supplied by its producer. Template creation, edits, and activation validate placeholders
/// against this contract instead of trusting the previous template text.
/// </summary>
public static class NotificationTemplateParameterRegistry
{
    private static readonly IReadOnlyDictionary<string, string[]> Contracts =
        new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            // Core
            ["COR_BANK_REJECTED"] = ["party"],
            ["COR_BANK_VERIFY_REQUESTED"] = ["party"],
            ["COR_DUPLICATE_SUGGESTIONS"] = ["count"],
            ["COR_FISCAL_YEAR_MISSING"] = ["year"],
            ["COR_FX_STALE"] = ["currency", "days"],
            ["COR_MATERIAL_PENDING_REVIEW"] = ["material"],
            ["COR_PARTY_BLOCKED"] = ["party"],
            ["COR_PARTY_BLOCK_REQUESTED"] = ["party"],
            ["COR_PARTY_PENDING_REVIEW"] = ["party"],
            ["COR_PROJECT_ACTIVATED"] = ["project"],
            ["COR_PROJECT_ON_HOLD"] = ["project", "reason"],
            ["COR_PROJECT_OVERRIDE"] = ["checks", "project"],
            ["COR_PROJECT_RESUMED"] = ["project"],
            ["COR_QUALIFICATION_EXPIRING"] = ["date", "party"],

            // Platform security, identity, files, digest, tasks
            ["PLT.SECURITY.SENSITIVE_GRANT"] = ["permission", "roleName"],
            ["digest.daily"] = ["count", "date"],
            ["file.available"] = ["fileName"],
            ["file.quarantined"] = ["fileName", "reason"],
            ["platform.entitlement_changed"] = ["moduleCode", "newStatus", "previousStatus"],
            ["platform.tenant_plan_changed"] = ["newPlan", "previousPlan"],
            ["platform.user_invited"] = ["roles"],
            ["task.comment.created"] = ["taskNumber"],

            // Approvals
            ["approval.approved"] = ["amount", "currency", "recordNumber", "recordType"],
            ["approval.rejected"] = ["amount", "currency", "recordNumber", "recordType"],
            ["approval.requested"] = ["amount", "currency", "recordNumber", "recordType"],

            // Cash & Cost
            ["cash.forecast_refreshed"] = ["lowestBalance", "startWeek"],
            ["cash.shortfall_detected"] = ["firstShortfallWeek", "lowestBalance", "shortfallWeekCount"],
            ["cost.budget_approved"] = ["amount", "currency", "version"],
            ["cost.budget_revised"] = ["amount", "currency", "previousVersion", "version"],

            // Contracts
            ["con.guarantee.expired"] = ["expiryDate", "no"],
            ["con.guarantee.expiring"] = ["days", "no"],

            // Planning / Site requests
            ["plan.site_request.cancelled"] = ["number"],
            ["plan.site_request.completed"] = ["number"],
            ["plan.site_request.confirmed"] = ["date", "number"],

            // Procurement
            ["prc.goods_receipt.posted"] = ["amount", "date", "number"],
            ["prc.payment_scheduled"] = ["amount", "currency", "date", "paymentNumber"],
            ["prc.purchase_order.changed"] = ["kind", "version"],
            ["prc.purchase_order.issued"] = ["amount", "currency", "number"],
            ["prc.purchase_request.approved"] = ["number"],
            ["prc.purchase_request.cancelled"] = ["number"],
            ["prc.supplier_invoice.disputed"] = ["number", "reason"],
            ["prc.supplier_invoice.posted"] = ["amount", "currency", "dueDate", "number"],
        };

    public static IReadOnlyCollection<string> RegisteredCodes => [.. Contracts.Keys];

    public static bool TryGetAllowedParameters(string? templateCode, out IReadOnlyCollection<string> allowedParameters)
    {
        if (!string.IsNullOrWhiteSpace(templateCode) &&
            Contracts.TryGetValue(templateCode.Trim(), out var parameters))
        {
            allowedParameters = parameters;
            return true;
        }

        allowedParameters = [];
        return false;
    }
}
