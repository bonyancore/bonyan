namespace Construction.Contracts.Contracts;

/// <summary>
/// Contracts module error codes (Spec 09 §12) with bilingual (English and Arabic) messages.
/// Every code carries the <c>contracts.</c> prefix.
/// </summary>
public static class ContractsErrorCodes
{
    public const string ContractNotFound = "contracts.contract_not_found";
    public const string VersionNotFound = "contracts.version_not_found";
    public const string BoqItemNotFound = "contracts.boq_item_not_found";
    public const string ProjectNotFound = "contracts.project_not_found";
    public const string ClientPartyNotFound = "contracts.client_party_not_found";
    public const string BoqParentNotFound = "contracts.boq_parent_not_found";

    public const string ContractTypeUnsupported = "contracts.contract_type_unsupported";
    public const string ProjectHasOpenDraft = "contracts.project_has_open_draft";
    public const string TermsIncomplete = "contracts.terms_incomplete";
    public const string BoqMismatch = "contracts.boq_mismatch";
    public const string RetentionRulesNot100 = "contracts.retention_rules_not_100";
    public const string ContractNotEditable = "contracts.contract_not_editable";
    public const string VersionNotDraft = "contracts.version_not_draft";
    public const string ChangeReasonRequired = "contracts.change_reason_required";
    public const string InvalidTransition = "contracts.invalid_transition";
    public const string CurrencyMismatch = "contracts.currency_mismatch";
    public const string HeaderInvalid = "contracts.header_invalid";

    public const string BoqLocked = "contracts.boq_locked";
    public const string DuplicateItemNo = "contracts.duplicate_item_no";
    public const string WpOtherProject = "contracts.wp_other_project";
    public const string BoqImportErrors = "contracts.boq_import_errors";
    public const string BoqInvalidHierarchy = "contracts.boq_invalid_hierarchy";
    public const string BoqItemInvalid = "contracts.boq_item_invalid";
    public const string BoqUnmappedWorkPackage = "contracts.boq_unmapped_work_package";
    public const string ProjectAccessDenied = "contracts.project_access_denied";
    public const string CalcInvalidInput = "contracts.calc_invalid_input";
    public const string CalcFormulaUnsupported = "contracts.calc_formula_unsupported";
    public const string CalcSnapshotInvalid = "contracts.calc_snapshot_invalid";

    public static readonly IReadOnlyDictionary<string, (string En, string Ar)> Messages =
        new Dictionary<string, (string En, string Ar)>(StringComparer.Ordinal)
        {
            [ContractNotFound] = ("Client contract was not found.", "عقد العميل غير موجود."),
            [VersionNotFound] = ("Contract version was not found.", "إصدار العقد غير موجود."),
            [BoqItemNotFound] = ("BOQ item was not found.", "بند المقايسة غير موجود."),
            [ProjectNotFound] = ("Project was not found.", "المشروع غير موجود."),
            [ClientPartyNotFound] = ("Client party was not found or is not an active client.", "جهة العميل غير موجودة أو غير مفعلة كعميل."),
            [BoqParentNotFound] = ("Parent BOQ group item was not found.", "بند المجموعة الأب غير موجود في المقايسة."),
            [ContractTypeUnsupported] = ("Contract type is not supported yet.", "نوع العقد غير مدعوم حالياً."),
            [ProjectHasOpenDraft] = ("A draft contract already exists for this project.", "يوجد عقد مسودة لهذا المشروع بالفعل."),
            [TermsIncomplete] = ("Contract terms are incomplete.", "شروط العقد غير مكتملة."),
            [BoqMismatch] = ("BOQ total does not match contract value.", "مجموع المقايسة لا يطابق قيمة العقد."),
            [RetentionRulesNot100] = ("Release stages must total 100%.", "نسب الإفراج لا تساوي 100%."),
            [ContractNotEditable] = ("Signed contract cannot be edited directly.", "لا يمكن تعديل عقد موقع مباشرة."),
            [VersionNotDraft] = ("Signed terms cannot be edited; create an amendment.", "لا يمكن تعديل شروط موقعة؛ أنشئ تعديلاً."),
            [ChangeReasonRequired] = ("Change reason is required.", "سبب التعديل مطلوب."),
            [InvalidTransition] = ("Action not allowed in this status.", "الإجراء غير متاح في هذه الحالة."),
            [CurrencyMismatch] = ("Currency does not match the contract currency.", "العملة لا تطابق عملة العقد."),
            [HeaderInvalid] = ("Contract details are invalid.", "بيانات العقد غير صالحة."),
            [BoqLocked] = ("BOQ is locked after contract signing.", "المقايسة مقفلة بعد توقيع العقد."),
            [DuplicateItemNo] = ("BOQ item number already exists in this contract.", "رقم بند المقايسة مكرر في هذا العقد."),
            [WpOtherProject] = ("Work package does not belong to the contract's project.", "حزمة العمل لا تنتمي لمشروع العقد."),
            [BoqImportErrors] = ("BOQ import has validation errors that must be resolved before commit.", "استيراد المقايسة يحتوي على أخطاء يجب حلها قبل الاعتماد."),
            [BoqInvalidHierarchy] = ("BOQ item parent hierarchy is invalid.", "تسلسل بند المقايسة الأب غير صالح."),
            [BoqItemInvalid] = ("BOQ item fields are invalid.", "بيانات بند المقايسة غير صالحة."),
            [BoqUnmappedWorkPackage] = ("BOQ item has no work package mapping.", "بند المقايسة غير مربوط بحزمة عمل."),
            [ProjectAccessDenied] = ("You do not have access to this project.", "لا تملك صلاحية الوصول إلى هذا المشروع."),
            [CalcInvalidInput] = ("Payment application calculation inputs are invalid.", "مدخلات احتساب المستخلص غير صالحة."),
            [CalcFormulaUnsupported] = ("Certificate calculation formula version is not supported.", "إصدار معادلة احتساب المستخلص غير مدعوم."),
            [CalcSnapshotInvalid] = ("Stored calculation input snapshot is invalid.", "لقطة مدخلات الاحتساب المخزنة غير صالحة.")
        };

    public static string English(string code) =>
        Messages.TryGetValue(code, out var msg) ? msg.En : code;

    public static string Arabic(string code) =>
        Messages.TryGetValue(code, out var msg) ? msg.Ar : code;
}
