namespace Construction.Reporting.Contracts;

public static class ReportingErrorCodes
{
    public const string ProjectNotProjected = "reporting.project_not_projected";
    public const string ExceptionNotFound = "reporting.exception_not_found";
    public const string ExceptionInvalidState = "reporting.exception_invalid_state";
    public const string ExceptionReasonRequired = "reporting.exception_reason_required";
    public const string SnoozeDateInvalid = "reporting.snooze_date_invalid";
    public const string SnoozeTooLong = "reporting.snooze_too_long";
    public const string RuleNotFound = "reporting.rule_not_found";
    public const string ThresholdInvalid = "reporting.threshold_invalid";
    public const string GroupByInvalid = "reporting.group_by_invalid";
    public const string PortfolioFilterInvalid = "reporting.portfolio_filter_invalid";

    private static readonly Dictionary<string, (string En, string Ar)> Messages = new(StringComparer.Ordinal)
    {
        [ProjectNotProjected] = ("No report data exists for this project yet.", "لا توجد بيانات تقرير لهذا المشروع بعد."),
        [ExceptionNotFound] = ("The exception was not found.", "الاستثناء غير موجود."),
        [ExceptionInvalidState] = ("The exception cannot change from its current state.", "لا يمكن تغيير الاستثناء من حالته الحالية."),
        [ExceptionReasonRequired] = ("A reason is required.", "السبب مطلوب."),
        [SnoozeDateInvalid] = ("The snooze date must be in the future.", "تاريخ التأجيل يجب أن يكون في المستقبل."),
        [SnoozeTooLong] = ("Snooze period too long.", "مدة التأجيل أطول من المسموح."),
        [RuleNotFound] = ("The rule was not found.", "القاعدة غير موجودة."),
        [ThresholdInvalid] = ("Invalid threshold value.", "قيمة الحد غير صحيحة."),
        [GroupByInvalid] = ("Group-by must be approver, recordType or project.", "يجب التجميع حسب المعتمد أو نوع السجل أو المشروع."),
        [PortfolioFilterInvalid] = ("One or more portfolio filters are invalid.", "أحد عوامل تصفية المحفظة غير صالح.")
    };

    public static string English(string code) => Messages.TryGetValue(code, out var message) ? message.En : code;

    public static string Arabic(string code) => Messages.TryGetValue(code, out var message) ? message.Ar : code;
}
