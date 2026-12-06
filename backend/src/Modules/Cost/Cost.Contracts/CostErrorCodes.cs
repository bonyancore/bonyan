namespace Construction.Cost.Contracts;

/// <summary>
/// Cost module error codes (spec 08 §12) with bilingual (English and Arabic) messages.
/// Every code carries the <c>cost.</c> prefix.
/// </summary>
public static class CostErrorCodes
{
    // Budget lifecycle
    public const string BudgetNotFound = "cost.budget_not_found";
    public const string DraftExists = "cost.draft_exists";
    public const string BudgetNotEditable = "cost.budget_not_editable";
    public const string BudgetIncomplete = "cost.budget_incomplete";
    public const string InvalidStateTransition = "cost.invalid_state_transition";
    public const string ReasonRequired = "cost.reason_required";
    public const string TooManyLines = "cost.budget_too_many_lines";

    // Lines
    public const string LineInvalid = "cost.line_invalid";
    public const string LineDuplicate = "cost.line_duplicate";

    // References and currency
    public const string ReferenceCatalogUnavailable = "cost.reference_catalog_unavailable";
    public const string CurrencyNotSupported = "cost.currency_not_supported";

    public static readonly IReadOnlyDictionary<string, (string En, string Ar)> Messages =
        new Dictionary<string, (string En, string Ar)>
        {
            [BudgetNotFound] = (
                "The budget was not found.",
                "الموازنة غير موجودة."),
            [DraftExists] = (
                "A draft budget already exists for this project.",
                "توجد مسودة موازنة لهذا المشروع مسبقاً."),
            [BudgetNotEditable] = (
                "Only a draft budget can be edited.",
                "لا يمكن تعديل الموازنة إلا وهي مسودة."),
            [BudgetIncomplete] = (
                "The budget is incomplete: every line needs a work package, a cost code and an amount.",
                "الموازنة غير مكتملة: كل بند يحتاج حزمة عمل ورمز تكلفة ومبلغاً."),
            [InvalidStateTransition] = (
                "The budget is not in a state that allows this action.",
                "الموازنة ليست في حالة تسمح بهذا الإجراء."),
            [ReasonRequired] = (
                "A change reason is required from version 2 onward.",
                "سبب التغيير مطلوب بدءاً من الإصدار الثاني."),
            [TooManyLines] = (
                "The budget exceeds the maximum number of lines.",
                "الموازنة تتجاوز الحد الأقصى لعدد البنود."),
            [LineInvalid] = (
                "The budget line is invalid.",
                "بند الموازنة غير صالح."),
            [LineDuplicate] = (
                "The same work package and cost code appear more than once in the budget.",
                "تتكرر حزمة العمل ورمز التكلفة أكثر من مرة في الموازنة."),
            [ReferenceCatalogUnavailable] = (
                "The budget references work packages or cost codes that have not been verified; submission is blocked.",
                "تشير الموازنة إلى حزم عمل أو رموز تكلفة لم يتم التحقق منها؛ تم منع الإرسال."),
            [CurrencyNotSupported] = (
                "This currency is not the tenant base currency.",
                "هذه العملة ليست العملة الأساسية للمستأجر.")
        };

    public static string English(string code) =>
        Messages.TryGetValue(code, out var text) ? text.En : code;

    public static string Arabic(string code) =>
        Messages.TryGetValue(code, out var text) ? text.Ar : code;
}
