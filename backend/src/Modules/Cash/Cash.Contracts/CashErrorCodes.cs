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
    public const string DuplicateSource         = "cash.duplicate_source";
    public const string InvalidReceiptAmount    = "cash.invalid_receipt_amount";
    public const string ReceiptExceedsOutstanding = "cash.receipt_exceeds_outstanding";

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
        DuplicateSource           => "A cash entry for this source already exists.",
        InvalidReceiptAmount      => "Receipt amount must be positive.",
        ReceiptExceedsOutstanding => "Receipt amount cannot exceed the outstanding receivable amount.",
        _                         => code
    };
}
