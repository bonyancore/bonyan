namespace Construction.Procurement.Contracts;

/// <summary>Request body for a payment-batch draft (PRC-411).</summary>
public sealed record CreatePaymentBatchRequest(
    Guid ProjectId,
    string Currency,
    IReadOnlyList<CreatePaymentRequest> Payments);

public sealed record CreatePaymentRequest(
    Guid SupplierId,
    DateOnly ScheduledDate,
    string Method,
    IReadOnlyList<PaymentAllocationRequest> Allocations);

/// <summary>How much cash settles one posted supplier invoice.</summary>
public sealed record PaymentAllocationRequest(Guid InvoiceId, decimal CashAmount);

public sealed record RecordPaymentExecutionRequest(DateOnly ExecutedDate, string? BankReference);

public sealed record RecordPaymentFailureRequest(string Reason);

public sealed record ReversePaymentRequest(string Reason);

public sealed record CancelPaymentBatchRequest(string Reason);

public sealed record PaymentBatchBankFile(string FileName, string Content);

public sealed record PaymentAllocationDetails(
    Guid InvoiceId,
    Guid? PurchaseOrderId,
    decimal CashAmount,
    decimal PaidExVatAmount,
    decimal SettledFraction,
    Guid? WorkPackageId);

public sealed record PaymentDetails(
    Guid Id,
    string? PaymentNumber,
    Guid SupplierId,
    Guid ProjectId,
    DateOnly ScheduledDate,
    decimal Amount,
    string Currency,
    string Method,
    string Status,
    Guid? BankAccountId,
    string? BankName,
    string? AccountName,
    string? MaskedIban,
    string? BankReference,
    DateOnly? ExecutedDate,
    string? FailureReason,
    string? ReversalReason,
    IReadOnlyList<PaymentAllocationDetails> Allocations);

public sealed record PaymentBatchDetails(
    Guid Id,
    string BatchNumber,
    Guid ProjectId,
    string Currency,
    string Status,
    decimal TotalAmount,
    Guid? ApprovalInstanceId,
    DateTimeOffset? SubmittedAt,
    DateTimeOffset? ApprovedAt,
    DateTimeOffset? ReleasedAt,
    string? CancelReason,
    uint RowVersion,
    IReadOnlyList<PaymentDetails> Payments);

public sealed record PaymentBatchListPage(
    IReadOnlyList<PaymentBatchDetails> Items,
    int Page,
    int PageSize,
    int TotalCount);
