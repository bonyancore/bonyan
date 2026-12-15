namespace Construction.Cash.Contracts.Dtos;

/// <summary>Read model for a cash payable (Spec 10 §2 / §6.3).</summary>
public sealed record PayableDto(
    Guid Id,
    Guid ProjectId,
    string SourceType,
    Guid SourceId,
    int SourceVersion,
    DateOnly DueDate,
    decimal AmountBase,
    string Currency,
    int Priority,
    string? PaymentTerms,
    string Status,
    string? PreviousStatus,
    string? DisputedReason,
    DateOnly? PlannedPayDate,
    DateOnly? ProposedPayDate,
    string? ProposedPayReason,
    string? PlannedPayReason,
    bool Paid,
    DateOnly? PaidDate,
    decimal? PaidAmountBase,
    string? Notes,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    long RowVersion);

/// <summary>Request to create a payable manually.</summary>
public sealed record CreatePayableRequest(
    Guid ProjectId,
    string SourceType,
    Guid SourceId,
    int SourceVersion,
    DateOnly DueDate,
    decimal AmountBase,
    string Currency,
    int Priority,
    string? PaymentTerms,
    string? Notes);

/// <summary>Request to mark a payable as paid.</summary>
public sealed record MarkPaidRequest(
    DateOnly PaidDate,
    decimal PaidAmountBase);

/// <summary>
/// Request to plan or propose a payable payment date (Spec 10 §7.3, BR-CSH-18/19).
/// Finance uses plannedPayDate/confirm; procurement uses proposedPayDate.
/// </summary>
public sealed record PlanPayableRequest(
    int? Priority = null,
    DateOnly? PlannedPayDate = null,
    string? PlannedPayReason = null,
    DateOnly? ProposedPayDate = null,
    bool Confirm = false,
    bool Reject = false);

/// <summary>CSH-201: one payable payment-date audit entry.</summary>
public sealed record PayablePlanAuditDto(
    Guid Id,
    Guid PayableId,
    string Action,
    int? Priority,
    DateOnly? ProposedPayDate,
    DateOnly? PlannedPayDate,
    string? Reason,
    Guid ActorId,
    DateTimeOffset OccurredAt);
