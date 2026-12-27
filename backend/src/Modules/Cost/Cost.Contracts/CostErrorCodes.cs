namespace Construction.Cost.Contracts;

/// <summary>
/// Cost module error codes (spec 08 §12) with bilingual (English and Arabic) messages.
/// Every code carries the <c>cost.</c> prefix.
/// </summary>
public static class CostErrorCodes
{
    // Budget lifecycle
    public const string BudgetNotFound = "cost.budget_not_found";
    public const string BudgetProjectRequired = "cost.budget_project_required";
    public const string DraftExists = "cost.draft_exists";
    public const string BudgetNotEditable = "cost.budget_not_editable";
    public const string BudgetIncomplete = "cost.budget_incomplete";
    public const string InvalidStateTransition = "cost.invalid_state_transition";
    public const string ReasonRequired = "cost.reason_required";
    public const string TooManyLines = "cost.budget_too_many_lines";
    public const string BudgetCompareDifferentProjects = "cost.budget_compare_different_projects";

    // Budget transfers (CST-208a)
    public const string TransferNotFound = "cost.budget_transfer_not_found";
    public const string TransferUnbalanced = "cost.budget_transfer_unbalanced";
    public const string TransferInvalidAmount = "cost.budget_transfer_invalid_amount";
    public const string TransferReasonRequired = "cost.budget_transfer_reason_required";
    public const string TransferDuplicateLine = "cost.budget_transfer_duplicate_line";
    public const string TransferLineNotFound = "cost.budget_transfer_line_not_found";
    public const string TransferInsufficientLine = "cost.budget_transfer_insufficient_line";
    public const string TransferBudgetNotEditable = "cost.budget_transfer_budget_not_editable";

    // Lines
    public const string LineInvalid = "cost.line_invalid";
    public const string LineDuplicate = "cost.line_duplicate";

    // References and currency
    public const string ReferenceCatalogUnavailable = "cost.reference_catalog_unavailable";
    public const string CurrencyNotSupported = "cost.currency_not_supported";

    // Periods (CST-205)
    public const string PeriodNotFound = "cost.period_not_found";
    public const string PeriodClosed = "cost.period_closed";
    public const string PeriodNotReady = "cost.period_not_ready";
    public const string PeriodSod = "cost.period_sod";
    public const string PeriodReopenOrder = "cost.period_reopen_order";
    public const string PeriodAlreadyPrepared = "cost.period_already_prepared";
    public const string PeriodProjectRequired = "cost.period_project_required";

    // Earned value (CST-204)
    public const string EarnedValueBacUnavailable = "cost.earned_value_bac_unavailable";
    public const string EarnedValueRangeInvalid = "cost.earned_value_range_invalid";
    public const string EarnedValueSnapshotNotFound = "cost.earned_value_snapshot_not_found";

    // Ledger (CST-202)
    public const string EntryNotFound = "cost.entry_not_found";
    public const string EntryAlreadyReversed = "cost.entry_already_reversed";
    public const string EntryAmountZero = "cost.entry_amount_zero";
    public const string EntrySignInvalid = "cost.entry_sign_invalid";
    public const string EntryMeasureMismatch = "cost.entry_measure_mismatch";
    public const string EntrySourceRequired = "cost.entry_source_required";
    public const string EntryCategoryInvalid = "cost.entry_category_invalid";
    public const string EntryVatInvalid = "cost.entry_vat_invalid";
    public const string PostingKeyInvalid = "cost.posting_key_invalid";
    public const string LedgerProjectRequired = "cost.ledger_project_required";
    public const string LedgerTenantRequired = "cost.ledger_tenant_required";
    public const string LedgerPageLimit = "cost.ledger_page_limit";
    public const string LedgerCursorInvalid = "cost.ledger_cursor_invalid";
    public const string LedgerOutsideTransaction = "cost.ledger_outside_transaction";
    public const string FxRateRequired = "cost.fx_rate_required";
    public const string FxRateInvalid = "cost.fx_rate_invalid";

    // Ledger operations (CST-202 / CST-205)
    public const string LedgerEntryNotFound = "cost.ledger_entry_not_found";
    public const string SuspenseNotFound = "cost.suspense_not_found";
    public const string SuspenseReplayModeInvalid = "cost.suspense_replay_mode_invalid";
    public const string NoOpenPeriodForRollForward = "cost.no_open_period_for_roll_forward";
    public const string ManualAccrualReasonRequired = "cost.manual_accrual_reason_required";
    public const string ReclassifyReasonRequired = "cost.reclassify_reason_required";
    public const string CannotReclassifyReversal = "cost.cannot_reclassify_reversal";
    public const string PeriodHasParkedSuspense = "cost.period_has_parked_suspense";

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
            [BudgetCompareDifferentProjects] = (
                "Both budgets must belong to the same project.",
                "يجب أن تنتمي الموازنتان إلى نفس المشروع."),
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
                "هذه العملة ليست العملة الأساسية للمستأجر."),
            [PeriodNotFound] = (
                "The cost period was not found.",
                "فترة التكلفة غير موجودة."),
            [PeriodClosed] = (
                "The cost period is closed and does not accept this action.",
                "فترة التكلفة مغلقة ولا تقبل هذا الإجراء."),
            [PeriodNotReady] = (
                "The cost period must be prepared before it can be closed.",
                "يجب تحضير فترة التكلفة قبل إغلاقها."),
            [PeriodSod] = (
                "The user who prepared the period cannot close it.",
                "لا يجوز لمن حضّر الفترة أن يغلقها."),
            [PeriodReopenOrder] = (
                "Only the latest closed period can be reopened.",
                "لا يمكن إعادة فتح إلا أحدث فترة مغلقة."),
            [PeriodAlreadyPrepared] = (
                "The cost period was already prepared by another user.",
                "تم تحضير فترة التكلفة مسبقاً بواسطة مستخدم آخر."),
            [PeriodProjectRequired] = (
                "A cost period must belong to a project.",
                "يجب أن تنتمي فترة التكلفة إلى مشروع."),
            [EarnedValueBacUnavailable] = (
                "The project has no current approved budget, so BAC and earned value cannot be calculated.",
                "لا توجد موازنة معتمدة سارية لهذا المشروع، لذلك لا يمكن حساب الموازنة الكلية أو القيمة المكتسبة."),
            [EarnedValueRangeInvalid] = (
                "The end date is before the start date.",
                "تاريخ النهاية قبل تاريخ البداية."),
            [EarnedValueSnapshotNotFound] = (
                "The stored earned-value calculation was not found.",
                "حساب القيمة المكتسبة المحفوظ غير موجود."),
            [EntryNotFound] = (
                "The ledger entry was not found.",
                "قيد التكلفة غير موجود."),
            [EntryAlreadyReversed] = (
                "This ledger entry has already been reversed.",
                "تم عكس قيد التكلفة هذا مسبقاً."),
            [EntryAmountZero] = (
                "A ledger entry cannot have a zero amount.",
                "لا يمكن أن يكون مبلغ قيد التكلفة صفراً."),
            [EntrySignInvalid] = (
                "The entry's sign does not match its kind.",
                "إشارة القيد لا تتوافق مع نوعه."),
            [EntryMeasureMismatch] = (
                "The entry's measure does not match its kind.",
                "مقياس القيد لا يتوافق مع نوعه."),
            [EntrySourceRequired] = (
                "Every ledger entry needs a source type and a source id.",
                "كل قيد تكلفة يحتاج نوع المصدر ومعرّفه."),
            [EntryCategoryInvalid] = (
                "The cost category is not one of the allowed ledger categories.",
                "فئة التكلفة ليست من الفئات المسموح بها في دفتر التكلفة."),
            [EntryVatInvalid] = (
                "The VAT amount cannot be negative.",
                "لا يمكن أن يكون مبلغ ضريبة القيمة المضافة سالباً."),
            [PostingKeyInvalid] = (
                "The posting key is not valid: use lower-case source:sourceId:measure:discriminator.",
                "مفتاح الترحيل غير صالح: استخدم source:sourceId:measure:discriminator بحروف صغيرة."),
            [LedgerProjectRequired] = (
                "A ledger entry must belong to a project.",
                "يجب أن ينتمي قيد التكلفة إلى مشروع."),
            [LedgerTenantRequired] = (
                "A ledger posting needs a tenant.",
                "ترحيل التكلفة يحتاج مستأجراً."),
            [LedgerPageLimit] = (
                "The page size must be between 1 and 200.",
                "يجب أن يكون حجم الصفحة بين 1 و200."),
            [LedgerCursorInvalid] = (
                "The paging cursor is not valid.",
                "مؤشر التقسيم إلى صفحات غير صالح."),
            [LedgerOutsideTransaction] = (
                "The ledger writer must run inside the caller's transaction.",
                "يجب أن يعمل كاتب دفتر التكلفة داخل معاملة المستدعي."),
            [FxRateRequired] = (
                "A foreign amount needs a positive exchange rate.",
                "المبلغ بعملة أجنبية يحتاج سعر صرف موجباً."),
            [FxRateInvalid] = (
                "The exchange rate is out of range.",
                "سعر الصرف خارج النطاق المسموح."),
            [LedgerEntryNotFound] = (
                "The cost ledger entry was not found.",
                "قيد دفتر التكلفة غير موجود."),
            [SuspenseNotFound] = (
                "The posting suspense entry was not found.",
                "قيد الترحيل المعلق غير موجود."),
            [SuspenseReplayModeInvalid] = (
                "The suspense replay mode must be roll_forward or reopened_period.",
                "وضع إعادة ترحيل القيد المعلق يجب أن يكون roll_forward أو reopened_period."),
            [NoOpenPeriodForRollForward] = (
                "There is no open period to roll the parked posting forward into.",
                "لا توجد فترة مفتوحة لترحيل القيد المعلق إليها."),
            [ManualAccrualReasonRequired] = (
                "A reason is required for a manual accrual.",
                "سبب الاستحقاق اليدوي مطلوب."),
            [ReclassifyReasonRequired] = (
                "A reason is required to reclassify a cost entry.",
                "سبب إعادة تصنيف قيد التكلفة مطلوب."),
            [CannotReclassifyReversal] = (
                "A reversal entry cannot be reclassified.",
                "لا يمكن إعادة تصنيف قيد عكسي."),
            [PeriodHasParkedSuspense] = (
                "The period cannot be closed while parked posting suspense entries exist.",
                "لا يمكن إغلاق الفترة مع وجود قيود ترحيل معلقة."),
            [TransferUnbalanced] = (
                "The transfer is not zero-sum: the line deltas must add up to exactly zero.",
                "التحويل غير متوازن: يجب أن يكون مجموع فروقات البنود صفراً بالضبط."),
            [TransferInvalidAmount] = (
                "A transfer line delta cannot be zero.",
                "لا يمكن أن يكون فرق بند التحويل صفراً."),
            [TransferReasonRequired] = (
                "A reason is required for a budget transfer.",
                "سبب تحويل الموازنة مطلوب."),
            [TransferDuplicateLine] = (
                "A budget line can appear only once in a transfer.",
                "لا يمكن أن يظهر بند الموازنة أكثر من مرة في التحويل."),
            [TransferNotFound] = (
                "The budget transfer was not found.",
                "تحويل الموازنة غير موجود."),
            [TransferLineNotFound] = (
                "A budget transfer references an unknown budget line.",
                "تحويل الموازنة يشير إلى بند موازنة غير معروف."),
            [TransferInsufficientLine] = (
                "A source line does not have enough budget to cover the transfer.",
                "البند المصدري لا يملك موازنة كافية لتغطية التحويل."),
            [TransferBudgetNotEditable] = (
                "Transfers can only be applied to a draft budget.",
                "لا يمكن تطبيق التحويل إلا على موازنة مسودة.")
        };

    public static string English(string code) =>
        Messages.TryGetValue(code, out var text) ? text.En : code;

    public static string Arabic(string code) =>
        Messages.TryGetValue(code, out var text) ? text.Ar : code;
}
