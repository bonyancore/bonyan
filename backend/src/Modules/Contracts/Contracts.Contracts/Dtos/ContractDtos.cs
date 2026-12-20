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

public sealed record RetentionReleaseRuleInput(
    string Stage,
    decimal ReleasePctOfHeld,
    bool RequiresNoOpenCriticalPunch = true,
    int? DlpMonthsAfter = null);

public sealed record ContractRetentionReleaseRuleDto(
    Guid Id,
    string Stage,
    decimal ReleasePctOfHeld,
    bool RequiresNoOpenCriticalPunch,
    int? DlpMonthsAfter);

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
    uint RowVersion,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<ContractRetentionReleaseRuleDto>? RetentionReleaseRules = null);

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

public sealed record CreateContractVersionTermsRequest
{
    [JsonConstructor]
    public CreateContractVersionTermsRequest() { }

    public CreateContractVersionTermsRequest(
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
        Guid? VatTaxCodeId = null,
        decimal VatRatePct = 14m,
        int CertificateRoundingScale = 0,
        decimal? LatePenaltyPctPerWeek = null,
        decimal? LatePenaltyCapPct = null,
        decimal VoCumulativeAlertPct = 10m,
        string? TermsJson = null,
        IReadOnlyList<RetentionReleaseRuleInput>? RetentionReleaseRules = null)
    {
        this.ContractValue = ContractValue;
        this.StartDate = StartDate;
        this.CompletionDate = CompletionDate;
        this.DefectsLiabilityMonths = DefectsLiabilityMonths;
        this.PaymentTermsDays = PaymentTermsDays;
        this.ApplicationCycleDay = ApplicationCycleDay;
        this.AdvancePct = AdvancePct;
        this.AdvanceRecoveryPct = AdvanceRecoveryPct;
        this.RetentionPct = RetentionPct;
        this.RetentionCapPct = RetentionCapPct;
        this.VatTaxCodeId = VatTaxCodeId ?? Guid.Empty;
        this.VatRatePct = VatRatePct;
        this.CertificateRoundingScale = CertificateRoundingScale;
        this.LatePenaltyPctPerWeek = LatePenaltyPctPerWeek;
        this.LatePenaltyCapPct = LatePenaltyCapPct;
        this.VoCumulativeAlertPct = VoCumulativeAlertPct;
        this.TermsJson = TermsJson;
        this.RetentionReleaseRules = RetentionReleaseRules;
    }

    public decimal ContractValue { get; init; }
    public DateOnly StartDate { get; init; }
    public DateOnly CompletionDate { get; init; }
    public int DefectsLiabilityMonths { get; init; } = 12;
    public int PaymentTermsDays { get; init; } = 30;
    public int? ApplicationCycleDay { get; init; }
    public decimal AdvancePct { get; init; }
    public decimal AdvanceRecoveryPct { get; init; } = 10m;
    public decimal RetentionPct { get; init; } = 5m;
    public decimal? RetentionCapPct { get; init; }
    public Guid VatTaxCodeId { get; init; }
    public decimal VatRatePct { get; init; } = 14m;
    public int CertificateRoundingScale { get; init; }
    public decimal? LatePenaltyPctPerWeek { get; init; }
    public decimal? LatePenaltyCapPct { get; init; }
    public decimal VoCumulativeAlertPct { get; init; } = 10m;
    public string? TermsJson { get; init; }
    public IReadOnlyList<RetentionReleaseRuleInput>? RetentionReleaseRules { get; init; }
}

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
    string? TermsJson = null,
    IReadOnlyList<RetentionReleaseRuleInput>? RetentionReleaseRules = null);

public sealed record SignContractRequest(
    DateOnly SignedDate,
    bool BoqMismatchAcknowledged = false,
    string? BoqMismatchReason = null);

public sealed record StartAmendmentRequest(
    string ChangeReason,
    Guid? FromVersionId = null);

public sealed record ContractActionRequest(
    string? Reason = null);
