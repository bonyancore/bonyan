namespace Construction.Cash.Contracts;

/// <summary>Stable error codes for the Cash module (Spec 10 §5).</summary>
public static class CashErrorCodes
{
    public const string ReceivableNotFound      = "cash.receivable_not_found";
    public const string ReceivableAlreadyReceived = "cash.already_received";
    public const string PayableNotFound         = "cash.payable_not_found";
    public const string PayableAlreadyPaid      = "cash.already_paid";
    public const string PayableNotOpen          = "cash.payable_not_open";
    public const string PayableDisputed         = "cash.payable_disputed";
    public const string DisputeReasonRequired   = "cash.dispute_reason_required";
    public const string PlannedDateInPast       = "cash.planned_date_in_past";
    public const string PlannedReasonRequired   = "cash.planned_reason_required";
    public const string NoProposedPlan          = "cash.no_proposed_plan";
    public const string InvalidProbability      = "cash.invalid_probability";
    public const string InvalidPriority         = "cash.invalid_priority";
    public const string InvalidOpeningBalance   = "cash.invalid_opening_balance";
    public const string InvalidOpeningBalanceCurrency = "cash.invalid_opening_balance_currency";
    public const string InvalidOpeningBalanceDate = "cash.invalid_opening_balance_date";
    public const string InvalidPagination       = "cash.invalid_pagination";
    public const string InvalidCurrency         = "cash.invalid_currency";
    public const string DuplicateSource         = "cash.duplicate_source";
    public const string InvalidReceiptAmount    = "cash.invalid_receipt_amount";
    public const string ReceiptExceedsOutstanding = "cash.receipt_exceeds_outstanding";

    // CSH-207: receivable date overrides, follow-ups and write-offs.
    public const string ReceivableOverrideReasonRequired = "cash.receivable_override_reason_required";
    public const string ReceivableOverrideDateUnchanged  = "cash.receivable_override_date_unchanged";
    public const string ReceivableFollowUpNotFound       = "cash.receivable_follow_up_not_found";
    public const string ReceivableFollowUpInvalidStatus  = "cash.receivable_follow_up_invalid_status";
    public const string ReceivableWriteOffNotFound       = "cash.receivable_write_off_not_found";
    public const string ReceivableWriteOffReasonRequired = "cash.receivable_write_off_reason_required";
    public const string ReceivableWriteOffInvalidAmount  = "cash.receivable_write_off_invalid_amount";
    public const string ReceivableWriteOffExceedsOutstanding = "cash.receivable_write_off_exceeds_outstanding";
    public const string ReceivableWriteOffNotApproved    = "cash.receivable_write_off_not_approved";
    public const string ReceivableWriteOffAlreadyExecuted = "cash.receivable_write_off_already_executed";
    public const string ReceivableWriteOffInvalidState   = "cash.receivable_write_off_invalid_state";
    public const string ReceivableWriteOffApprovalUnavailable = "cash.receivable_write_off_approval_unavailable";
    public const string ReceivableWriteOffApprovalFailed = "cash.receivable_write_off_approval_failed";
    public const string ReceivableAlreadyWrittenOff      = "cash.receivable_written_off";

    // CSH-212: bank statement import, matching, reconciliation and export.
    public const string BankAccountNotFound              = "cash.bank_account_not_found";
    public const string BankStatementNotFound            = "cash.bank_statement_not_found";
    public const string BankStatementInvalidCsv          = "cash.bank_statement_invalid_csv";
    public const string BankStatementLineNotFound        = "cash.bank_statement_line_not_found";
    public const string BankStatementInvalidMatch        = "cash.bank_statement_invalid_match";
    public const string BankStatementLineAlreadyMatched  = "cash.bank_statement_line_already_matched";
    public const string BankStatementTargetNotFound      = "cash.bank_statement_target_not_found";
    public const string BankStatementTargetAlreadyMatched = "cash.bank_statement_target_already_matched";
    public const string BankStatementTargetNotEligible   = "cash.bank_statement_target_not_eligible";
    public const string BankStatementInvalidExportFormat = "cash.bank_statement_invalid_export_format";

    public static string English(string code) => code switch
    {
        ReceivableNotFound        => "Receivable not found.",
        ReceivableAlreadyReceived => "This receivable has already been marked as received.",
        PayableNotFound           => "Payable not found.",
        PayableAlreadyPaid        => "This payable has already been marked as paid.",
        PayableNotOpen            => "This payable is not open for planning or payment.",
        PayableDisputed           => "A disputed payable cannot be planned or paid.",
        DisputeReasonRequired     => "A dispute reason is required.",
        PlannedDateInPast         => "A planned pay date cannot be in the past.",
        PlannedReasonRequired     => "A planned pay date after the due date requires a reason.",
        NoProposedPlan            => "There is no proposed pay date to reject.",
        InvalidProbability        => "Probability must be between 0 and 100.",
        InvalidPriority           => "Priority must be between 1 and 4.",
        InvalidOpeningBalance     => "Opening balance must be zero or greater.",
        InvalidOpeningBalanceCurrency => "Opening balance currency must be a 3-letter ISO code.",
        InvalidOpeningBalanceDate => "Opening balance date must be valid and not in the future.",
        InvalidPagination         => "pageSize must be 1–100 and both cursors supplied together.",
        InvalidCurrency           => "A 3-letter currency code is required.",
        DuplicateSource           => "A cash entry for this source already exists.",
        InvalidReceiptAmount      => "Receipt amount must be positive.",
        ReceiptExceedsOutstanding => "Receipt amount cannot exceed the outstanding receivable amount.",
        ReceivableOverrideReasonRequired => "A reason is required to override the expected receivable date.",
        ReceivableOverrideDateUnchanged  => "The new expected date must differ from the current expected date.",
        ReceivableFollowUpNotFound       => "Receivable follow-up was not found.",
        ReceivableFollowUpInvalidStatus  => "The follow-up status is not valid.",
        ReceivableWriteOffNotFound       => "Receivable write-off request was not found.",
        ReceivableWriteOffReasonRequired => "A reason is required for a write-off request.",
        ReceivableWriteOffInvalidAmount  => "The write-off amount must be positive.",
        ReceivableWriteOffExceedsOutstanding => "The write-off amount cannot exceed the outstanding receivable amount.",
        ReceivableWriteOffNotApproved    => "The write-off request has not been approved and cannot be executed.",
        ReceivableWriteOffAlreadyExecuted => "The write-off request has already been executed.",
        ReceivableWriteOffInvalidState   => "The write-off request is not in a valid state for this action.",
        ReceivableWriteOffApprovalUnavailable => "The approval service is not available for write-off requests.",
        ReceivableWriteOffApprovalFailed => "The write-off request could not be submitted for approval.",
        ReceivableAlreadyWrittenOff      => "This receivable has already been written off.",
        BankAccountNotFound              => "Bank account not found.",
        BankStatementNotFound            => "Bank statement not found.",
        BankStatementInvalidCsv          => "The bank statement CSV is invalid.",
        BankStatementLineNotFound        => "Bank statement line not found.",
        BankStatementInvalidMatch        => "A manual match must select exactly one executed payable or receivable.",
        BankStatementLineAlreadyMatched  => "This bank statement line is already matched.",
        BankStatementTargetNotFound      => "The match target was not found.",
        BankStatementTargetAlreadyMatched => "The match target is already matched to another statement line.",
        BankStatementTargetNotEligible   => "The match target is not an executed payable or receivable with a matching amount and currency.",
        BankStatementInvalidExportFormat => "Export format must be csv or pdf.",
        _                         => code
    };

    public static string Arabic(string code) => code switch
    {
        ReceivableNotFound        => "لم يتم العثور على الذمة المدينة.",
        ReceivableAlreadyReceived => "تم تسجيل هذه الذمة المدينة كمحصلة بالفعل.",
        PayableNotFound           => "لم يتم العثور على الذمة الدائنة.",
        PayableAlreadyPaid        => "تم سداد هذه الذمة الدائنة بالفعل.",
        PayableNotOpen            => "هذه الذمة الدائنة غير مفتوحة للتخطيط أو السداد.",
        PayableDisputed           => "لا يمكن تخطيط أو سداد ذمة دائنة متنازع عليها.",
        DisputeReasonRequired     => "سبب النزاع مطلوب.",
        PlannedDateInPast         => "لا يمكن أن يكون تاريخ السداد المخطط في الماضي.",
        PlannedReasonRequired     => "تاريخ السداد المخطط بعد تاريخ الاستحقاق يتطلب سبباً.",
        NoProposedPlan            => "لا يوجد تاريخ سداد مقترح لرفضه.",
        InvalidProbability        => "يجب أن تكون الاحتمالية بين 0 و100.",
        InvalidPriority           => "يجب أن تكون الأولوية بين 1 و4.",
        InvalidOpeningBalance     => "يجب أن يكون الرصيد الافتتاحي صفراً أو أكبر.",
        InvalidOpeningBalanceCurrency => "يجب أن تكون عملة الرصيد الافتتاحي رمز ISO من 3 أحرف.",
        InvalidOpeningBalanceDate => "يجب أن يكون تاريخ الرصيد الافتتاحي صالحاً وليس في المستقبل.",
        InvalidPagination         => "يجب أن يكون pageSize بين 1 و100 وأن يتم تقديم المؤشرين معاً.",
        InvalidCurrency           => "يجب إدخال رمز عملة من 3 أحرف.",
        DuplicateSource           => "يوجد بالفعل قيد نقدي لهذا المصدر.",
        InvalidReceiptAmount      => "يجب أن يكون مبلغ التحصيل موجباً.",
        ReceiptExceedsOutstanding => "لا يمكن أن يتجاوز مبلغ التحصيل المبلغ المتبقي من الذمة المدينة.",
        ReceivableOverrideReasonRequired => "سبب تغيير التاريخ المتوقع للذمة المدينة مطلوب.",
        ReceivableOverrideDateUnchanged  => "يجب أن يختلف التاريخ المتوقع الجديد عن التاريخ الحالي.",
        ReceivableFollowUpNotFound       => "لم يتم العثور على متابعة الذمة المدينة.",
        ReceivableFollowUpInvalidStatus  => "حالة المتابعة غير صالحة.",
        ReceivableWriteOffNotFound       => "لم يتم العثور على طلب شطب الذمة المدينة.",
        ReceivableWriteOffReasonRequired => "سبب طلب الشطب مطلوب.",
        ReceivableWriteOffInvalidAmount  => "يجب أن يكون مبلغ الشطب موجباً.",
        ReceivableWriteOffExceedsOutstanding => "لا يمكن أن يتجاوز مبلغ الشطب المبلغ المتبقي من الذمة المدينة.",
        ReceivableWriteOffNotApproved    => "طلب الشطب غير معتمد ولا يمكن تنفيذه.",
        ReceivableWriteOffAlreadyExecuted => "تم تنفيذ طلب الشطب بالفعل.",
        ReceivableWriteOffInvalidState   => "طلب الشطب ليس في حالة صالحة لهذا الإجراء.",
        ReceivableWriteOffApprovalUnavailable => "خدمة الموافقات غير متاحة لطلبات الشطب.",
        ReceivableWriteOffApprovalFailed => "تعذر إرسال طلب الشطب للموافقة.",
        ReceivableAlreadyWrittenOff      => "تم شطب هذه الذمة المدينة بالفعل.",
        BankAccountNotFound              => "لم يتم العثور على الحساب البنكي.",
        BankStatementNotFound            => "لم يتم العثور على كشف الحساب البنكي.",
        BankStatementInvalidCsv          => "ملف CSV لكشف الحساب البنكي غير صالح.",
        BankStatementLineNotFound        => "لم يتم العثور على سطر كشف الحساب البنكي.",
        BankStatementInvalidMatch        => "يجب أن يختار المطابقة اليدوية ذمة دائنة أو مدينة منفذة واحدة فقط.",
        BankStatementLineAlreadyMatched  => "سطر كشف الحساب هذا مطابق بالفعل.",
        BankStatementTargetNotFound      => "لم يتم العثور على هدف المطابقة.",
        BankStatementTargetAlreadyMatched => "هدف المطابقة مطابق بالفعل لسطر آخر في كشف الحساب.",
        BankStatementTargetNotEligible   => "هدف المطابقة ليس ذمة منفذة بمبلغ وعملة مطابقين.",
        BankStatementInvalidExportFormat => "يجب أن يكون تنسيق التصدير csv أو pdf.",
        _                         => code
    };
}
