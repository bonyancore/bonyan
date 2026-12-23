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

    public const string BoqItemUnmapped = "contracts.boq_item_unmapped";
    public const string PreviousSheetNotLocked = "contracts.previous_sheet_not_locked";
    public const string PeriodOverlap = "contracts.period_overlap";
    public const string SheetNotEditable = "contracts.sheet_not_editable";
    public const string SheetNotFound = "contracts.sheet_not_found";
    public const string SheetLineNotFound = "contracts.sheet_line_not_found";
    public const string NegativeQuantity = "contracts.negative_quantity";
    public const string CorrectionReasonRequired = "contracts.correction_reason_required";
    public const string MeasurementNotVerified = "contracts.measurement_not_verified";
    public const string NoExecutedFact = "contracts.no_executed_fact";

    public const string ContractNotActive = "contracts.contract_not_active";
    public const string SheetNotVerified = "contracts.sheet_not_verified";
    public const string PeriodSequenceBroken = "contracts.period_sequence_broken";
    public const string ApplicationOpenExists = "contracts.application_open_exists";
    public const string ApplicationNotFound = "contracts.application_not_found";
    public const string ApplicationFrozen = "contracts.application_frozen";
    public const string ProgressNotVerified = "contracts.progress_not_verified";
    public const string OverBoqNotAcknowledged = "contracts.over_boq_not_acknowledged";
    public const string ApplicationChangedSinceReview = "contracts.application_changed_since_review";
    public const string SelfApprovalNotAllowed = "contracts.self_approval_not_allowed";
    public const string NotReturned = "contracts.not_returned";
    public const string AlreadyCertified = "contracts.already_certified";
    public const string CertificateNotFound = "contracts.certificate_not_found";
    public const string CertificateDifferenceMissing = "contracts.certificate_difference_missing";
    public const string DifferenceSumMismatch = "contracts.difference_sum_mismatch";

    public const string ReleaseGateNotMet = "contracts.release_gate_not_met";
    public const string ReleaseExceedsBalance = "contracts.release_exceeds_balance";
    public const string ReleaseStageTaken = "contracts.release_stage_taken";
    public const string ReleaseNotApproved = "contracts.release_not_approved";
    public const string RetentionReleaseNotFound = "contracts.retention_release_not_found";
    public const string RetentionRuleInvalid = "contracts.retention_rule_invalid";

    public const string GuaranteeNotFound = "contracts.guarantee_not_found";
    public const string GuaranteeDatesInvalid = "contracts.guarantee_dates_invalid";
    public const string RenewalMustExtend = "contracts.renewal_must_extend";
    public const string GuaranteeReleaseFileRequired = "contracts.guarantee_release_file_required";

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
            [CalcSnapshotInvalid] = ("Stored calculation input snapshot is invalid.", "لقطة مدخلات الاحتساب المخزنة غير صالحة."),
            [BoqItemUnmapped] = ("BOQ item is not mapped to a work package.", "بند المقايسة غير مربوط بحزمة عمل."),
            [PreviousSheetNotLocked] = ("Previous period measurement sheet is not locked.", "حصر الفترة السابقة غير مقفل."),
            [PeriodOverlap] = ("Measurement period overlaps an existing sheet or is not contiguous.", "فترة الحصر تتداخل مع حصر سابق أو غير متصلة."),
            [SheetNotEditable] = ("Measurement sheet is not editable.", "الحصر غير قابل للتعديل."),
            [SheetNotFound] = ("Measurement sheet was not found.", "كشف الحصر غير موجود."),
            [SheetLineNotFound] = ("Measurement line was not found.", "بند الحصر غير موجود."),
            [NegativeQuantity] = ("Current quantity cannot be negative without an authorized correction.", "الكمية الحالية لا يمكن أن تكون سالبة بدون تصحيح معتمد."),
            [CorrectionReasonRequired] = ("Correction reason is required for negative quantity adjustments.", "سبب التصحيح مطلوب لتعديلات الكميات السالبة."),
            [MeasurementNotVerified] = ("Every positive measurement line must be site-verified before sheet verification.", "يجب اعتماد جميع بنود الحصر الموجبة ميدانياً قبل اعتماد الكشف."),
            [NoExecutedFact] = ("Measurement line has no verified executed-quantity fact to verify against.", "بند الحصر لا يحتوي على كمية منفذة معتمدة للتحقق منها."),
            [ContractNotActive] = ("Contract must be active to create a payment application.", "يجب أن يكون العقد نشطاً لإنشاء مستخلص."),
            [SheetNotVerified] = ("Measurement sheet must be verified before creating a payment application.", "يجب اعتماد كشف الحصر قبل إنشاء المستخلص."),
            [PeriodSequenceBroken] = ("Previous period application must be submitted before starting the next period.", "يجب تقديم مستخلص الفترة السابقة قبل بدء الفترة التالية."),
            [ApplicationOpenExists] = ("An open payment application already exists for this period.", "يوجد مستخلص مفتوح بالفعل لهذه الفترة."),
            [ApplicationNotFound] = ("Payment application was not found.", "المستخلص غير موجود."),
            [ApplicationFrozen] = ("Submitted or certified payment applications cannot be modified.", "لا يمكن تعديل المستخلص بعد تقديمه أو اعتماده."),
            [ProgressNotVerified] = ("All lines with positive quantities must have verified progress.", "يجب أن تكون جميع البنود ذات الكميات الموجبة معتمدة التقدم."),
            [OverBoqNotAcknowledged] = ("Over-BOQ lines must be acknowledged by the project manager before review.", "يجب إقرار البنود المتجاوزة لكميات المقايسة قبل المراجعة."),
            [ApplicationChangedSinceReview] = ("Payment application changed after review and must be re-reviewed.", "تم تعديل المستخلص بعد المراجعة ويجب إعادة مراجعته."),
            [SelfApprovalNotAllowed] = ("You cannot approve your own payment application.", "لا يمكنك اعتماد مستخلص قمت بإعداده."),
            [NotReturned] = ("Only returned payment applications can be revised.", "يمكن تعديل المستخلصات المعادة فقط."),
            [AlreadyCertified] = ("Certification has already been recorded for this application.", "تم تسجيل الاعتماد لهذا المستخلص مسبقاً."),
            [CertificateNotFound] = ("Certificate was not found.", "شهادة الاعتماد غير موجودة."),
            [CertificateDifferenceMissing] = ("Certification differences must be explained when certified figures differ from submitted figures.", "يجب شرح فروق الاعتماد عند اختلاف مبالغ العميل عن المقدم."),
            [DifferenceSumMismatch] = ("Sum of gross-related certification differences must equal differenceGross.", "مجموع فروق الاعتماد المتعلقة بالإجمالي يجب أن يساوي فرق الإجمالي."),
            [ReleaseGateNotMet] = ("Retention release gate conditions are not met.", "شروط الإفراج عن المحتجز غير مستوفاة."),
            [ReleaseExceedsBalance] = ("Requested retention release exceeds the releasable balance.", "الإفراج يتجاوز المتاح."),
            [ReleaseStageTaken] = ("An active or completed retention release already exists for this stage.", "يوجد طلب إفراج عن المحتجز لهذه المرحلة بالفعل."),
            [ReleaseNotApproved] = ("Retention release is not approved.", "الإفراج غير معتمد."),
            [RetentionReleaseNotFound] = ("Retention release was not found.", "طلب الإفراج عن المحتجز غير موجود."),
            [RetentionRuleInvalid] = ("Retention release rule configuration is invalid.", "إعدادات قاعدة الإفراج عن المحتجز غير صالحة."),
            [GuaranteeNotFound] = ("Contract guarantee was not found.", "خطاب الضمان غير موجود."),
            [GuaranteeDatesInvalid] = ("Guarantee expiry date must be later than issue date.", "تاريخ انتهاء خطاب الضمان يجب أن يكون بعد تاريخ الإصدار."),
            [RenewalMustExtend] = ("Renewal expiry date must be later than the current guarantee expiry date.", "تاريخ انتهاء التجديد يجب أن يكون بعد تاريخ الانتهاء الحالي."),
            [GuaranteeReleaseFileRequired] = ("Client release letter file is required to release a guarantee.", "ملف خطاب الإفراج من العميل مطلوب للإفراج عن خطاب الضمان.")
        };

    public static string English(string code) =>
        Messages.TryGetValue(code, out var msg) ? msg.En : code;

    public static string Arabic(string code) =>
        Messages.TryGetValue(code, out var msg) ? msg.Ar : code;
}
