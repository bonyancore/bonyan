namespace Construction.Cash.Contracts.Dtos;

public sealed record PaymentProposalItemDto(
    Guid PayableId,
    decimal ProposedAmount,
    DateOnly ProposedPayDate,
    int Priority);

public sealed record PaymentProposalDto(
    Guid Id,
    Guid ProjectId,
    string Label,
    string Currency,
    DateOnly ProposedDate,
    decimal TotalAmount,
    string Status,
    string? Notes,
    Guid? AcceptedBy,
    DateTimeOffset? AcceptedAt,
    string? DecisionReason,
    IReadOnlyList<PaymentProposalItemDto> Items,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record CreatePaymentProposalRequest(
    Guid ProjectId,
    string Label,
    string Currency,
    DateOnly ProposedDate,
    IReadOnlyList<PaymentProposalItemDto> Items,
    string? Notes = null);

public sealed record PaymentProposalDecisionRequest(
    string? Reason = null);
