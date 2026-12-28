namespace Construction.Platform.Core.Domain.Notifications;

/// <summary>
/// Explicit authorization classification for a notification template.
/// </summary>
public enum NotificationTemplateClassification
{
    /// <summary>Requires the template's mapped resource permission at read/mutation time.</summary>
    ResourceScoped,

    /// <summary>Intentionally requires no additional resource permission; addressed to its recipient only.</summary>
    DirectRecipient
}

/// <summary>
/// Central fail-closed policy classifying every registered notification template. Resource-scoped
/// templates require their mapped permission; direct-recipient/platform templates are explicitly
/// declared as such. Unknown or unregistered template codes are denied by default.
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

    private static readonly HashSet<string> DirectRecipientTemplates =
        new(StringComparer.Ordinal)
        {
            // Approvals
            "approval.requested",
            "approval.approved",
            "approval.rejected",

            // Platform security, identity, files, digest, tasks
            "PLT.SECURITY.SENSITIVE_GRANT",
            "file.available",
            "file.quarantined",
            "platform.user_invited",
            "platform.tenant_plan_changed",
            "platform.entitlement_changed",
            "digest.daily",
            "task.comment.created",

            // Core background and project notifications
            "COR_BANK_REJECTED",
            "COR_BANK_VERIFY_REQUESTED",
            "COR_DUPLICATE_SUGGESTIONS",
            "COR_MATERIAL_PENDING_REVIEW",
            "COR_PARTY_BLOCKED",
            "COR_PARTY_BLOCK_REQUESTED",
            "COR_PARTY_PENDING_REVIEW",
            "COR_PROJECT_ACTIVATED",
            "COR_PROJECT_ON_HOLD",
            "COR_PROJECT_OVERRIDE",
            "COR_PROJECT_RESUMED",
        };

    private static readonly Dictionary<string, NotificationTemplateClassification> Classifications = BuildClassifications();

    public static IReadOnlyDictionary<string, string> TemplatePermissions => RequiredPermissions;

    public static IReadOnlySet<string> DirectRecipientTemplateCodes => DirectRecipientTemplates;

    /// <summary>
    /// Returns true and the explicit classification for a registered template code.
    /// Unknown or blank codes return false and must be denied.
    /// </summary>
    public static bool TryGetClassification(
        string? templateCode,
        out NotificationTemplateClassification classification)
    {
        if (!string.IsNullOrWhiteSpace(templateCode) &&
            Classifications.TryGetValue(templateCode.Trim(), out classification))
        {
            return true;
        }

        classification = default;
        return false;
    }

    /// <summary>
    /// Returns the required permission code for a resource-scoped template, or <c>null</c> for
    /// direct-recipient templates and unknown codes. Use <see cref="IsAuthorized"/> or
    /// <see cref="TryGetClassification"/> for authorization decisions.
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
    /// True only when <paramref name="templateCode"/> is explicitly classified and
    /// <paramref name="userPermissions"/> satisfies the read-time policy. Unknown template codes
    /// are always denied.
    /// </summary>
    public static bool IsAuthorized(string? templateCode, IReadOnlySet<string> userPermissions)
    {
        ArgumentNullException.ThrowIfNull(userPermissions);
        if (!TryGetClassification(templateCode, out var classification))
        {
            return false;
        }

        return classification switch
        {
            NotificationTemplateClassification.DirectRecipient => true,
            NotificationTemplateClassification.ResourceScoped =>
                RequiredPermissions.TryGetValue(templateCode!.Trim(), out var permission) &&
                userPermissions.Contains(permission),
            _ => false
        };
    }

    /// <summary>
    /// Returns every template code the user is authorized to read or mutate: all explicitly
    /// classified direct-recipient templates plus resource-scoped templates whose permission the
    /// user holds. Unknown/unregistered codes are never included, enabling fail-closed SQL
    /// allow-list filtering in a single query with no N+1 permission lookups.
    /// </summary>
    public static string[] GetAllowedTemplateCodes(IReadOnlySet<string> userPermissions)
    {
        ArgumentNullException.ThrowIfNull(userPermissions);
        var allowed = new List<string>(Classifications.Count);
        foreach (var (templateCode, classification) in Classifications)
        {
            if (classification == NotificationTemplateClassification.DirectRecipient ||
                (RequiredPermissions.TryGetValue(templateCode, out var permission) &&
                 userPermissions.Contains(permission)))
            {
                allowed.Add(templateCode);
            }
        }

        return [.. allowed];
    }

    /// <summary>
    /// Returns all classified template codes whose required permission is NOT held by the user.
    /// Unknown/unregistered codes are not classified and are denied by the allow-list; use
    /// <see cref="GetAllowedTemplateCodes"/> for SQL filtering.
    /// </summary>
    public static string[] GetBlockedTemplateCodes(IReadOnlySet<string> userPermissions)
    {
        ArgumentNullException.ThrowIfNull(userPermissions);
        var allowed = new HashSet<string>(GetAllowedTemplateCodes(userPermissions), StringComparer.Ordinal);
        return Classifications.Keys
            .Where(templateCode => !allowed.Contains(templateCode))
            .ToArray();
    }

    private static Dictionary<string, NotificationTemplateClassification> BuildClassifications()
    {
        var classifications = new Dictionary<string, NotificationTemplateClassification>(StringComparer.Ordinal);
        foreach (var templateCode in RequiredPermissions.Keys)
        {
            classifications[templateCode] = NotificationTemplateClassification.ResourceScoped;
        }

        foreach (var templateCode in DirectRecipientTemplates)
        {
            if (!classifications.TryAdd(templateCode, NotificationTemplateClassification.DirectRecipient))
            {
                throw new InvalidOperationException(
                    $"Notification template '{templateCode}' has multiple authorization classifications.");
            }
        }

        return classifications;
    }
}
