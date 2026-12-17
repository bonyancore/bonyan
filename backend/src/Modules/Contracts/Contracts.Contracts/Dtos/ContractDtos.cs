using System.Text.Json.Serialization;

namespace Construction.Contracts.Contracts.Dtos;

public sealed record ContractSummaryDto(
    Guid Id,
    string ContractNumber,
    Guid ProjectId,
    Guid ClientPartyId,
    string Title,
    string ContractType,
    string Status,
    string Currency,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? OriginalContractValue,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? CurrentContractValue,
    DateOnly? SignedDate,
    DateTimeOffset CreatedAt,
    uint RowVersion);

public sealed record ContractVersionDto(
    Guid Id,
    Guid ContractId,
    int Version,
    Guid? SupersedesId,
    bool IsCurrent,
    string? ChangeReason,
    string Status,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? ContractValue,
    DateOnly StartDate,
    DateOnly CompletionDate,
    int DefectsLiabilityMonths,
    int PaymentTermsDays,
    int? ApplicationCycleDay,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? AdvancePct,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? AdvanceRecoveryPct,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? RetentionPct,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? RetentionCapPct,
    Guid VatTaxCodeId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? VatRatePct,
    int CertificateRoundingScale,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? LatePenaltyPctPerWeek,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? LatePenaltyCapPct,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? VoCumulativeAlertPct,
    DateTimeOffset? SignedAt,
    Guid? SignedBy,
    string? TermsJson,
    uint RowVersion);

public sealed record ContractDetailDto(
    Guid Id,
    string ContractNumber,
    Guid ProjectId,
    Guid ClientPartyId,
    string Title,
    string ContractType,
    string Status,
    Guid? CurrentVersionId,
    string? ExternalRef,
    string Currency,
    DateOnly? SignedDate,
    DateOnly? ClosedDate,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? OriginalContractValue,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? CurrentContractValue,
    Guid? ImportBatchId,
    ContractVersionDto? CurrentVersion,
    IReadOnlyList<ContractVersionDto>? Versions,
    uint RowVersion);

public sealed record CreateContractVersionTermsRequest(
    decimal ContractValue,
    DateOnly StartDate,
    DateOnly CompletionDate,
    int DefectsLiabilityMonths = 12,
    int PaymentTermsDays = 30,
    int? ApplicationCycleDay = null,
    decimal AdvancePct = 0m,
    decimal AdvanceRecoveryPct = 10m,
    decimal RetentionPct = 5m,
    decimal? RetentionCapPct = null,
    Guid VatTaxCodeId = default,
    decimal VatRatePct = 14m,
    int CertificateRoundingScale = 0,
    decimal? LatePenaltyPctPerWeek = null,
    decimal? LatePenaltyCapPct = null,
    decimal VoCumulativeAlertPct = 10m,
    string? TermsJson = null);

public sealed record CreateContractRequest(
    Guid ProjectId,
    Guid ClientPartyId,
    string Title,
    string ContractType,
    string Currency,
    CreateContractVersionTermsRequest Version,
    string? ExternalRef = null);

public sealed record UpdateContractHeaderRequest(
    string Title,
    string? ExternalRef = null);

public sealed record UpdateContractVersionRequest(
    decimal ContractValue,
    DateOnly StartDate,
    DateOnly CompletionDate,
    int DefectsLiabilityMonths,
    int PaymentTermsDays,
    int? ApplicationCycleDay,
    decimal AdvancePct,
    decimal AdvanceRecoveryPct,
    decimal RetentionPct,
    decimal? RetentionCapPct,
    Guid VatTaxCodeId,
    decimal VatRatePct,
    int CertificateRoundingScale,
    decimal? LatePenaltyPctPerWeek,
    decimal? LatePenaltyCapPct,
    decimal VoCumulativeAlertPct,
    string? TermsJson = null);

public sealed record SignContractRequest(
    DateOnly SignedDate,
    bool BoqMismatchAcknowledged = false,
    string? BoqMismatchReason = null);

public sealed record StartAmendmentRequest(
    string ChangeReason,
    Guid? FromVersionId = null);

public sealed record ContractActionRequest(
    string? Reason = null);
