using System.Text.Json.Serialization;

namespace Construction.Contracts.Contracts.Dtos;

public sealed record RetentionStageSummaryDto(
    string Stage,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? Pct,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? ReleasedAmount,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? ReleasableAmount,
    bool GateMet,
    int? OpenCriticalPunch,
    bool RequiresNoOpenCriticalPunch,
    int? DlpMonthsAfter,
    DateOnly? HandoverCompletedOn,
    DateOnly? DlpEligibleOn,
    Guid? ActiveReleaseId,
    string? ActiveReleaseStatus);

public sealed record RetentionReleaseDto(
    Guid Id,
    Guid ContractId,
    Guid ProjectId,
    string ReleaseNumber,
    string Stage,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? RequestedAmount,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? ApprovedAmount,
    string Status,
    string GateSnapshotJson,
    DateOnly? ExpectedReceiptDate,
    Guid? ApprovalInstanceId,
    Guid RequestedBy,
    DateTimeOffset RequestedAt,
    Guid? DecidedBy,
    DateTimeOffset? DecidedAt,
    string? DecisionReason,
    string? Note,
    uint RowVersion,
    Guid? ReceivableId,
    bool? ReceivableReceived,
    DateOnly? ReceivedDate,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? ReceivedAmountBase,
    string? CollectionState);

public sealed record RetentionLedgerEntryDto(
    Guid Id,
    Guid ContractId,
    string EntryType,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? Amount,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? BalanceAfter,
    Guid? ApplicationId,
    Guid? ReleaseId,
    DateOnly EntryDate,
    Guid? ReversesEntryId,
    DateTimeOffset CreatedAt,
    Guid? CreatedBy);

public sealed record RetentionSummaryDto(
    Guid ContractId,
    Guid ProjectId,
    string Currency,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? TotalHeld,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? TotalReleased,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? CurrentBalance,
    IReadOnlyList<RetentionStageSummaryDto> Stages,
    IReadOnlyList<RetentionReleaseDto> Releases,
    IReadOnlyList<RetentionLedgerEntryDto> Ledger);

public sealed record RequestRetentionReleaseRequest(
    string Stage,
    decimal RequestedAmount,
    string? Note = null);

public sealed record ApproveRetentionReleaseRequest(
    decimal? ApprovedAmount = null,
    string? Reason = null);

public sealed record RetentionDecisionReasonRequest(
    string Reason);
