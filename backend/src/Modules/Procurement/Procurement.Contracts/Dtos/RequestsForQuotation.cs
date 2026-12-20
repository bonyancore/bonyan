namespace Construction.Procurement.Contracts.Dtos;

public sealed record CreateRfqRequest(
    Guid ProjectId,
    Guid PurchaseRequestId,
    string Title,
    DateTimeOffset DeadlineAt,
    DateOnly? NeedByDate,
    string? Instructions,
    IReadOnlyList<CreateRfqLineRequest> Lines,
    IReadOnlyList<CreateRfqInvitationRequest> Invitations);

public sealed record CreateRfqLineRequest(Guid PurchaseRequestLineId, decimal Quantity, string UnitCode);
public sealed record CreateRfqInvitationRequest(Guid SupplierId, string Channel);
public sealed record ExtendRfqDeadlineRequest(DateTimeOffset DeadlineAt);
public sealed record ReopenRfqRequest(DateTimeOffset DeadlineAt);
public sealed record AwardRfqRequest(Guid QuoteId, string Reason, string? OverrideReason);
public sealed record CancelRfqRequest(string Reason);

public sealed record CaptureQuoteRequest(
    string? SupplierQuoteReference,
    string Channel,
    string Currency,
    decimal FxRate,
    DateOnly ReceivedOn,
    DateOnly? ValidUntil,
    int CreditDays,
    decimal AdvancePct,
    decimal TransportAmount,
    decimal OtherChargesAmount,
    decimal DiscountAmount,
    decimal MinimumOrderAmount,
    bool VatIncluded,
    string? Detail,
    Guid? FileId,
    IReadOnlyList<CaptureQuoteLineRequest> Lines);

public sealed record CaptureQuoteLineRequest(
    Guid RfqLineId,
    decimal Quantity,
    decimal UnitPrice,
    decimal DiscountPct,
    decimal VatRatePct,
    string SpecMatch,
    int LeadTimeDays);

public sealed record RfqListPage(IReadOnlyList<RfqDetails> Items, int Page, int PageSize, int TotalCount);

public sealed record RfqDetails(
    Guid Id,
    string RfqNumber,
    Guid ProjectId,
    string Title,
    string Status,
    DateTimeOffset DeadlineAt,
    DateOnly? NeedByDate,
    string? Instructions,
    DateTimeOffset? SentAt,
    DateTimeOffset? ClosedAt,
    DateTimeOffset? AwardedAt,
    Guid? AwardedBy,
    string? AwardReason,
    string? AwardOverrideReason,
    uint RowVersion,
    IReadOnlyList<RfqLineDetails> Lines,
    IReadOnlyList<RfqInvitationDetails> Invitations,
    IReadOnlyList<QuoteDetails> Quotes,
    IReadOnlyList<QuoteComparisonSnapshotLineDetails> Comparison,
    Guid? PurchaseOrderId = null,
    Guid? SourcePurchaseRequestId = null,
    IReadOnlyList<RfqActivity> Activity = null!);

public sealed record RfqLineDetails(
    Guid Id,
    Guid PurchaseRequestLineId,
    Guid WorkPackageId,
    Guid CostCodeId,
    Guid? MaterialId,
    string Description,
    decimal Quantity,
    string UnitCode);

public sealed record RfqInvitationDetails(Guid SupplierId, string Channel, string Status, DateTimeOffset? ViewedAt,
    DateTimeOffset? RespondedAt);

public sealed record RfqActivity(
    Guid Id,
    string Action,
    DateTimeOffset At,
    Guid? ActorId,
    string? Note);

public sealed record QuoteDetails(
    Guid Id,
    Guid SupplierId,
    string QuoteNumber,
    string? SupplierQuoteReference,
    int RevisionNo,
    Guid? SupersedesId,
    bool IsCurrent,
    string Status,
    string Channel,
    string Currency,
    decimal FxRate,
    DateOnly ReceivedOn,
    DateOnly? ValidUntil,
    int CreditDays,
    decimal AdvancePct,
    bool IsLate,
    IReadOnlyList<QuoteLineDetails> Lines);

public sealed record QuoteLineDetails(
    Guid Id,
    Guid RfqLineId,
    decimal Quantity,
    decimal UnitPrice,
    decimal DiscountPct,
    decimal VatRatePct,
    string SpecMatch,
    int LeadTimeDays);

public sealed record QuoteComparisonSnapshotLineDetails(
    Guid QuoteId,
    int RowNo,
    decimal LandedAmount,
    decimal CreditValueAmount,
    decimal AdvanceCostAmount,
    decimal EffectiveAmount,
    int LeadTimeDays,
    decimal ReliabilityScore,
    decimal? CostScore,
    decimal? LeadTimeScore,
    decimal? TotalScore,
    int? Rank,
    string? ExclusionReason,
    bool PriceAboveRecent);
