using Construction.Contracts.Contracts;
using Construction.Contracts.Contracts.Dtos;
using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Contracts.Core.Domain;

/// <summary>
/// Versioned contract terms (<c>contracts.contract_versions</c>, Spec 09 §4.2, BR-CON-01).
/// </summary>
public sealed class ContractVersion : ITenantScopedEntity, IAuditableEntity, IConcurrencyVersioned
{
    public const string DraftStatus = "draft";
    public const string SignedStatus = "signed";

    private readonly List<ContractRetentionReleaseRule> _retentionReleaseRules = [];

    private ContractVersion() { }

    public IReadOnlyCollection<ContractRetentionReleaseRule> RetentionReleaseRules => _retentionReleaseRules.AsReadOnly();

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public Guid ContractId { get; private set; }
    public int Version { get; private set; }
    public Guid? SupersedesId { get; private set; }
    public bool IsCurrent { get; private set; }
    public string? ChangeReason { get; private set; }
    public string Status { get; private set; } = DraftStatus;
    public decimal ContractValue { get; private set; }
    public DateOnly StartDate { get; private set; }
    public DateOnly CompletionDate { get; private set; }
    public int DefectsLiabilityMonths { get; private set; }
    public int PaymentTermsDays { get; private set; }
    public int? ApplicationCycleDay { get; private set; }
    public decimal AdvancePct { get; private set; }
    public decimal AdvanceRecoveryPct { get; private set; }
    public decimal RetentionPct { get; private set; }
    public decimal? RetentionCapPct { get; private set; }
    public Guid VatTaxCodeId { get; private set; }
    public decimal VatRatePct { get; private set; }
    public int CertificateRoundingScale { get; private set; }
    public decimal? LatePenaltyPctPerWeek { get; private set; }
    public decimal? LatePenaltyCapPct { get; private set; }
    public decimal VoCumulativeAlertPct { get; private set; }
    public DateTimeOffset? SignedAt { get; private set; }
    public Guid? SignedBy { get; private set; }
    public string? TermsJson { get; private set; }
    public uint RowVersion { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }

    public static ContractVersion CreateInitial(
        TenantId tenantId,
        Guid contractId,
        CreateContractVersionTermsRequest terms,
        Guid actorId,
        DateTimeOffset now)
    {
        var version = new ContractVersion
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            ContractId = contractId,
            Version = 1,
            SupersedesId = null,
            IsCurrent = false,
            ChangeReason = null,
            Status = DraftStatus,
            ContractValue = Round4(terms.ContractValue),
            StartDate = terms.StartDate,
            CompletionDate = terms.CompletionDate,
            DefectsLiabilityMonths = terms.DefectsLiabilityMonths,
            PaymentTermsDays = terms.PaymentTermsDays,
            ApplicationCycleDay = terms.ApplicationCycleDay,
            AdvancePct = Round2(terms.AdvancePct),
            AdvanceRecoveryPct = Round2(terms.AdvanceRecoveryPct),
            RetentionPct = Round2(terms.RetentionPct),
            RetentionCapPct = terms.RetentionCapPct.HasValue ? Round2(terms.RetentionCapPct.Value) : null,
            VatTaxCodeId = terms.VatTaxCodeId,
            VatRatePct = Round2(terms.VatRatePct),
            CertificateRoundingScale = terms.CertificateRoundingScale,
            LatePenaltyPctPerWeek = terms.LatePenaltyPctPerWeek.HasValue ? Round2(terms.LatePenaltyPctPerWeek.Value) : null,
            LatePenaltyCapPct = terms.LatePenaltyCapPct.HasValue ? Round2(terms.LatePenaltyCapPct.Value) : null,
            VoCumulativeAlertPct = Round2(terms.VoCumulativeAlertPct),
            TermsJson = string.IsNullOrWhiteSpace(terms.TermsJson) ? null : terms.TermsJson.Trim(),
            RowVersion = 1,
            CreatedAt = now.UtcDateTime,
            CreatedBy = actorId,
            UpdatedAt = now.UtcDateTime,
            UpdatedBy = actorId
        };

        return version;
    }

    public static ContractVersion CreateAmendment(
        TenantId tenantId,
        Guid contractId,
        int versionNumber,
        ContractVersion baseVersion,
        string changeReason,
        Guid actorId,
        DateTimeOffset now)
    {
        var amendment = new ContractVersion
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            ContractId = contractId,
            Version = versionNumber,
            SupersedesId = baseVersion.Id,
            IsCurrent = false,
            ChangeReason = changeReason,
            Status = DraftStatus,
            ContractValue = baseVersion.ContractValue,
            StartDate = baseVersion.StartDate,
            CompletionDate = baseVersion.CompletionDate,
            DefectsLiabilityMonths = baseVersion.DefectsLiabilityMonths,
            PaymentTermsDays = baseVersion.PaymentTermsDays,
            ApplicationCycleDay = baseVersion.ApplicationCycleDay,
            AdvancePct = baseVersion.AdvancePct,
            AdvanceRecoveryPct = baseVersion.AdvanceRecoveryPct,
            RetentionPct = baseVersion.RetentionPct,
            RetentionCapPct = baseVersion.RetentionCapPct,
            VatTaxCodeId = baseVersion.VatTaxCodeId,
            VatRatePct = baseVersion.VatRatePct,
            CertificateRoundingScale = baseVersion.CertificateRoundingScale,
            LatePenaltyPctPerWeek = baseVersion.LatePenaltyPctPerWeek,
            LatePenaltyCapPct = baseVersion.LatePenaltyCapPct,
            VoCumulativeAlertPct = baseVersion.VoCumulativeAlertPct,
            TermsJson = baseVersion.TermsJson,
            RowVersion = 1,
            CreatedAt = now.UtcDateTime,
            CreatedBy = actorId,
            UpdatedAt = now.UtcDateTime,
            UpdatedBy = actorId
        };

        foreach (var rule in baseVersion._retentionReleaseRules)
        {
            amendment._retentionReleaseRules.Add(rule.CloneForVersion(amendment.Id, actorId, now));
        }

        return amendment;
    }

    public Result UpdateDraft(UpdateContractVersionRequest request, Guid actorId, DateTimeOffset now)
    {
        if (Status != DraftStatus)
        {
            return Result.Failure(Error.Conflict(
                ContractsErrorCodes.VersionNotDraft,
                ContractsErrorCodes.English(ContractsErrorCodes.VersionNotDraft)));
        }

        var check = ValidateTerms(
            request.ContractValue,
            request.StartDate,
            request.CompletionDate,
            request.DefectsLiabilityMonths,
            request.PaymentTermsDays,
            request.ApplicationCycleDay,
            request.AdvancePct,
            request.AdvanceRecoveryPct,
            request.RetentionPct,
            request.RetentionCapPct,
            request.VatRatePct,
            request.CertificateRoundingScale,
            request.LatePenaltyPctPerWeek,
            request.LatePenaltyCapPct,
            request.VoCumulativeAlertPct);

        if (check.IsFailure)
        {
            return check;
        }

        ContractValue = Round4(request.ContractValue);
        StartDate = request.StartDate;
        CompletionDate = request.CompletionDate;
        DefectsLiabilityMonths = request.DefectsLiabilityMonths;
        PaymentTermsDays = request.PaymentTermsDays;
        ApplicationCycleDay = request.ApplicationCycleDay;
        AdvancePct = Round2(request.AdvancePct);
        AdvanceRecoveryPct = Round2(request.AdvanceRecoveryPct);
        RetentionPct = Round2(request.RetentionPct);
        RetentionCapPct = request.RetentionCapPct.HasValue ? Round2(request.RetentionCapPct.Value) : null;
        VatTaxCodeId = request.VatTaxCodeId;
        VatRatePct = Round2(request.VatRatePct);
        CertificateRoundingScale = request.CertificateRoundingScale;
        LatePenaltyPctPerWeek = request.LatePenaltyPctPerWeek.HasValue ? Round2(request.LatePenaltyPctPerWeek.Value) : null;
        LatePenaltyCapPct = request.LatePenaltyCapPct.HasValue ? Round2(request.LatePenaltyCapPct.Value) : null;
        VoCumulativeAlertPct = Round2(request.VoCumulativeAlertPct);
        TermsJson = string.IsNullOrWhiteSpace(request.TermsJson) ? null : request.TermsJson.Trim();

        if (request.RetentionReleaseRules is not null)
        {
            var ruleRes = ReplaceRetentionReleaseRules(request.RetentionReleaseRules, actorId, now);
            if (ruleRes.IsFailure)
            {
                return ruleRes;
            }
        }

        UpdatedAt = now.UtcDateTime;
        UpdatedBy = actorId;
        RowVersion++;
        return Result.Success();
    }

    public Result ReplaceRetentionReleaseRules(
        IReadOnlyList<RetentionReleaseRuleInput> inputs,
        Guid actorId,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(inputs);

        if (Status != DraftStatus)
        {
            return Result.Failure(Error.Conflict(
                ContractsErrorCodes.VersionNotDraft,
                ContractsErrorCodes.English(ContractsErrorCodes.VersionNotDraft)));
        }

        var parsedRules = new List<ContractRetentionReleaseRule>(inputs.Count);
        var seenStages = new HashSet<RetentionReleaseStage>();

        foreach (var input in inputs)
        {
            if (!ContractEnumExtensions.TryParseRetentionReleaseStage(input.Stage, out var stage) ||
                !seenStages.Add(stage))
            {
                return Result.Failure(Error.Validation(
                    ContractsErrorCodes.RetentionRuleInvalid,
                    ContractsErrorCodes.English(ContractsErrorCodes.RetentionRuleInvalid)));
            }

            var created = ContractRetentionReleaseRule.Create(
                TenantId,
                Id,
                stage,
                input.ReleasePctOfHeld,
                input.RequiresNoOpenCriticalPunch,
                input.DlpMonthsAfter,
                actorId,
                now);

            if (created.IsFailure)
            {
                return Result.Failure(created.Error);
            }

            parsedRules.Add(created.Value);
        }

        _retentionReleaseRules.Clear();
        _retentionReleaseRules.AddRange(parsedRules);
        return Result.Success();
    }

    public Result ValidateRetentionRulesForSign()
    {
        if (_retentionReleaseRules.Count == 0)
        {
            return Result.Success();
        }

        var sum = _retentionReleaseRules.Sum(r => r.ReleasePctOfHeld);
        return sum == 100m
            ? Result.Success()
            : Result.Failure(Error.Validation(
                ContractsErrorCodes.RetentionRulesNot100,
                ContractsErrorCodes.English(ContractsErrorCodes.RetentionRulesNot100)));
    }

    public static Result ValidateTerms(
        decimal contractValue,
        DateOnly startDate,
        DateOnly completionDate,
        int defectsLiabilityMonths,
        int paymentTermsDays,
        int? applicationCycleDay,
        decimal advancePct,
        decimal advanceRecoveryPct,
        decimal retentionPct,
        decimal? retentionCapPct,
        decimal vatRatePct,
        int certificateRoundingScale,
        decimal? latePenaltyPctPerWeek,
        decimal? latePenaltyCapPct,
        decimal voCumulativeAlertPct)
    {
        if (contractValue < 0m
            || completionDate < startDate
            || defectsLiabilityMonths < 0
            || paymentTermsDays < 0
            || (applicationCycleDay.HasValue && applicationCycleDay.Value is < 1 or > 28)
            || advancePct is < 0m or > 100m
            || advanceRecoveryPct is < 0m or > 100m
            || retentionPct is < 0m or > 100m
            || (retentionCapPct.HasValue && retentionCapPct.Value is < 0m or > 100m)
            || vatRatePct is < 0m or > 100m
            || certificateRoundingScale is < 0 or > 4
            || (latePenaltyPctPerWeek.HasValue && latePenaltyPctPerWeek.Value < 0m)
            || (latePenaltyCapPct.HasValue && latePenaltyCapPct.Value is < 0m or > 100m)
            || voCumulativeAlertPct < 0m)
        {
            return Result.Failure(Error.Validation(
                ContractsErrorCodes.TermsIncomplete,
                ContractsErrorCodes.English(ContractsErrorCodes.TermsIncomplete)));
        }

        return Result.Success();
    }

    internal void SetCurrent(bool isCurrent, Guid actorId, DateTimeOffset now)
    {
        if (IsCurrent == isCurrent)
        {
            return;
        }

        IsCurrent = isCurrent;
        UpdatedAt = now.UtcDateTime;
        UpdatedBy = actorId;
        RowVersion++;
    }

    internal void MarkSigned(Guid actorId, DateTimeOffset now)
    {
        Status = SignedStatus;
        SignedAt = now;
        SignedBy = actorId;
        IsCurrent = true;
        UpdatedAt = now.UtcDateTime;
        UpdatedBy = actorId;
        RowVersion++;
    }

    private static decimal Round4(decimal v) => Math.Round(v, 4, MidpointRounding.AwayFromZero);
    private static decimal Round2(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);
}
