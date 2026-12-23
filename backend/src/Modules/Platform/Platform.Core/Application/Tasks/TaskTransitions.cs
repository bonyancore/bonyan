namespace Construction.Platform.Core.Application.Tasks;

/// <summary>
/// Platform task lifecycle constants and the single source of valid status transitions (PLT-220).
/// Kanban columns map to backend statuses: todo=open, doing=in_progress, waiting=snoozed, done=done.
/// <c>done</c> and <c>cancelled</c> are final.
/// </summary>
public static class TaskTransitions
{
    public const string Open = "open";
    public const string InProgress = "in_progress";
    public const string Done = "done";
    public const string Cancelled = "cancelled";
    public const string Snoozed = "snoozed";

    public const string ColumnTodo = "todo";
    public const string ColumnDoing = "doing";
    public const string ColumnWaiting = "waiting";
    public const string ColumnDone = "done";

    public static readonly IReadOnlySet<string> Statuses = new HashSet<string>(
        [Open, InProgress, Done, Cancelled, Snoozed],
        StringComparer.Ordinal);

    public static readonly IReadOnlySet<string> Kinds = new HashSet<string>(
        ["approval", "action", "review", "snag", "follow_up", "manual", "confirm"],
        StringComparer.Ordinal);

    public static readonly IReadOnlySet<string> Priorities = new HashSet<string>(
        ["low", "normal", "high", "urgent"],
        StringComparer.Ordinal);

    public static bool IsFinal(string status) => status is Done or Cancelled;

    public static bool CanStart(string status) => string.Equals(status, Open, StringComparison.Ordinal);

    public static bool CanSnooze(string status) => status is Open or InProgress;

    public static bool CanComplete(string status) => status is Open or InProgress or Snoozed;

    public static bool CanCancel(string status) => status is Open or InProgress or Snoozed;

    public static bool CanResume(string status) => string.Equals(status, Snoozed, StringComparison.Ordinal);

    public static bool CanReassign(string status) => status is Open or InProgress or Snoozed;

    public static string? ColumnOf(string status) => status switch
    {
        Open => ColumnTodo,
        InProgress => ColumnDoing,
        Snoozed => ColumnWaiting,
        Done => ColumnDone,
        _ => null
    };

    public static string? ModuleOfEntityType(string? entityType)
    {
        if (string.IsNullOrWhiteSpace(entityType))
        {
            return null;
        }

        var type = entityType.Trim().ToLowerInvariant();
        if (type.StartsWith("procurement.supplier_invoice", StringComparison.Ordinal)
            || type.StartsWith("procurement.payment", StringComparison.Ordinal))
        {
            return "money";
        }

        if (type.StartsWith("procurement.", StringComparison.Ordinal))
        {
            return "procurement";
        }

        if (type.StartsWith("cash.", StringComparison.Ordinal)
            || type.StartsWith("cost.", StringComparison.Ordinal)
            || type.StartsWith("contracts.", StringComparison.Ordinal))
        {
            return "money";
        }

        if (type.StartsWith("docs.", StringComparison.Ordinal)
            || type.StartsWith("quality.", StringComparison.Ordinal))
        {
            return "quality";
        }

        return "site";
    }

    /// <summary>Permission needed to read the source record summary. Null keeps project-only visibility.</summary>
    public static string? SourcePermissionOf(string? entityType)
    {
        if (string.IsNullOrWhiteSpace(entityType))
        {
            return null;
        }

        var type = entityType.Trim().ToLowerInvariant();
        if (type.StartsWith("procurement.supplier_invoice", StringComparison.Ordinal)) return "procurement.supplier_invoice.view";
        if (type.StartsWith("procurement.payment", StringComparison.Ordinal)) return "procurement.payment_batch.view";
        if (type.StartsWith("procurement.purchase_request", StringComparison.Ordinal)) return "procurement.purchase_request.view";
        if (type.StartsWith("procurement.purchase_order", StringComparison.Ordinal)) return "procurement.purchase_order.view";
        if (type.StartsWith("procurement.rfq", StringComparison.Ordinal)) return "procurement.rfq.view";
        if (type.StartsWith("procurement.goods_receipt", StringComparison.Ordinal)) return "procurement.goods_receipt.view";
        if (type.StartsWith("procurement.return_note", StringComparison.Ordinal)) return "procurement.return_note.view";
        if (type.StartsWith("planning.site_request", StringComparison.Ordinal)) return "planning.site_request.view";
        if (type.StartsWith("contracts.payment_application", StringComparison.Ordinal)) return "contracts.payment_application.view";
        if (type.StartsWith("contracts.variation", StringComparison.Ordinal)) return "contracts.variation.view";
        if (type.StartsWith("contracts.guarantee", StringComparison.Ordinal)) return "contracts.guarantee.view";
        if (type.StartsWith("contracts.", StringComparison.Ordinal)) return "contracts.contract.view";
        if (type.StartsWith("reporting.exception", StringComparison.Ordinal)) return "reporting.exception.view";
        if (type.StartsWith("cash.forecast", StringComparison.Ordinal)) return "cash.forecast.view";
        if (type.StartsWith("docs.", StringComparison.Ordinal)) return "docs.document.view";
        if (type.StartsWith("closeout.", StringComparison.Ordinal)) return "closeout.punch_item.view";
        return null;
    }

    public static IReadOnlyList<string> EntityTypePrefixesForModule(string module) => module switch
    {
        "procurement" => ["procurement.purchase_order", "procurement.purchase_request", "procurement.rfq", "procurement.goods_receipt", "procurement.return_note"],
        "money" => ["procurement.supplier_invoice", "procurement.payment", "cash.", "cost.", "contracts."],
        "quality" => ["docs.", "quality."],
        "site" => ["planning.", "core.", "site.", "quality.snag", "closeout."],
        _ => []
    };
}
