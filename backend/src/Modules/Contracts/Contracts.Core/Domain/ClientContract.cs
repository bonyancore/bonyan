using Construction.Contracts.Contracts;
using Construction.Contracts.Contracts.Dtos;
using Construction.Contracts.Contracts.Events;
using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Contracts.Core.Domain;

/// <summary>
/// Client contract aggregate root (<c>contracts.contracts</c>, Spec 09 §4.2 &amp; §6.1).
/// </summary>
public sealed class ClientContract : ITenantScopedEntity, IAuditableEntity, IConcurrencyVersioned
{
    public const decimal BoqMismatchToleranceRatio = 0.005m; // 0.5% (BR-CON-02)

    private readonly List<ContractVersion> _versions = [];
    private readonly List<BoqItem> _boqItems = [];

    private ClientContract() { }

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public Guid ProjectId { get; private set; }
    public string ContractNumber { get; private set; } = string.Empty;
    public Guid ClientPartyId { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public ContractType ContractType { get; private set; }
    public ContractStatus Status { get; private set; }
    public Guid? CurrentVersionId { get; private set; }
    public string? ExternalRef { get; private set; }
    public string Currency { get; private set; } = string.Empty;
    public DateOnly? SignedDate { get; private set; }
    public DateOnly? ClosedDate { get; private set; }
    public decimal OriginalContractValue { get; private set; }
    public decimal CurrentContractValue { get; private set; }
    public Guid? ImportBatchId { get; private set; }
    public uint RowVersion { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }

    public IReadOnlyCollection<ContractVersion> Versions => _versions;
    public IReadOnlyCollection<BoqItem> BoqItems => _boqItems;

    public static Result<ClientContract> CreateDraft(
        TenantId tenantId,
        Guid projectId,
        string contractNumber,
        Guid clientPartyId,
        string title,
        ContractType contractType,
        string currency,
        CreateContractVersionTermsRequest terms,
        string? externalRef,
        Guid actorId,
        DateTimeOffset now,
        Guid? explicitId = null)
    {
        if (!contractType.IsSupportedInR1())
        {
            return Result.Failure<ClientContract>(ValidationError(ContractsErrorCodes.ContractTypeUnsupported));
        }

        if (string.IsNullOrWhiteSpace(title) || title.Trim().Length > 250)
        {
            return Result.Failure<ClientContract>(ValidationError(ContractsErrorCodes.HeaderInvalid));
        }

        if (string.IsNullOrWhiteSpace(currency) || currency.Trim().Length != 3)
        {
            return Result.Failure<ClientContract>(ValidationError(ContractsErrorCodes.CurrencyMismatch));
        }

        var termsValidation = ContractVersion.ValidateTerms(
            terms.ContractValue,
            terms.StartDate,
            terms.CompletionDate,
            terms.DefectsLiabilityMonths,
            terms.PaymentTermsDays,
            terms.ApplicationCycleDay,
            terms.AdvancePct,
            terms.AdvanceRecoveryPct,
            terms.RetentionPct,
            terms.RetentionCapPct,
            terms.VatRatePct,
            terms.CertificateRoundingScale,
            terms.LatePenaltyPctPerWeek,
            terms.LatePenaltyCapPct,
            terms.VoCumulativeAlertPct);

        if (termsValidation.IsFailure)
        {
            return Result.Failure<ClientContract>(termsValidation.Error);
        }

        var contractId = explicitId is { } id && id != Guid.Empty ? id : Guid.NewGuid();
        var normalizedCurrency = currency.Trim().ToUpperInvariant();
        var normalizedValue = Round4(terms.ContractValue);

        var contract = new ClientContract
        {
            Id = contractId,
            TenantId = tenantId,
            ProjectId = projectId,
            ContractNumber = contractNumber.Trim(),
            ClientPartyId = clientPartyId,
            Title = title.Trim(),
            ContractType = contractType,
            Status = ContractStatus.Draft,
            CurrentVersionId = null,
            ExternalRef = string.IsNullOrWhiteSpace(externalRef) ? null : externalRef.Trim(),
            Currency = normalizedCurrency,
            OriginalContractValue = normalizedValue,
            CurrentContractValue = normalizedValue,
            RowVersion = 1,
            CreatedAt = now.UtcDateTime,
            CreatedBy = actorId,
            UpdatedAt = now.UtcDateTime,
            UpdatedBy = actorId
        };

        var v1 = ContractVersion.CreateInitial(tenantId, contractId, terms, actorId, now);
        if (terms.RetentionReleaseRules is { Count: > 0 } rules)
        {
            var ruleRes = v1.ReplaceRetentionReleaseRules(rules, actorId, now);
            if (ruleRes.IsFailure)
            {
                return Result.Failure<ClientContract>(ruleRes.Error);
            }
        }

        contract._versions.Add(v1);
        return Result.Success(contract);
    }

    public Result UpdateHeader(string title, string? externalRef, Guid actorId, DateTimeOffset now)
    {
        if (Status != ContractStatus.Draft)
        {
            return Result.Failure(ConflictError(ContractsErrorCodes.ContractNotEditable));
        }

        if (string.IsNullOrWhiteSpace(title) || title.Trim().Length > 250)
        {
            return Result.Failure(ValidationError(ContractsErrorCodes.HeaderInvalid));
        }

        Title = title.Trim();
        ExternalRef = string.IsNullOrWhiteSpace(externalRef) ? null : externalRef.Trim();
        UpdatedAt = now.UtcDateTime;
        UpdatedBy = actorId;
        RowVersion++;
        return Result.Success();
    }

    public Result UpdateDraftVersion(
        Guid versionId,
        UpdateContractVersionRequest request,
        Guid actorId,
        DateTimeOffset now)
    {
        var version = _versions.FirstOrDefault(v => v.Id == versionId);
        if (version is null)
        {
            return Result.Failure(NotFoundError(ContractsErrorCodes.VersionNotFound));
        }

        var updateResult = version.UpdateDraft(request, actorId, now);
        if (updateResult.IsFailure)
        {
            return updateResult;
        }

        if (version.Version == 1 && Status == ContractStatus.Draft)
        {
            OriginalContractValue = version.ContractValue;
            CurrentContractValue = version.ContractValue;
        }

        UpdatedAt = now.UtcDateTime;
        UpdatedBy = actorId;
        RowVersion++;
        return Result.Success();
    }

    public Result<ContractSignedV1> Sign(
        DateOnly signedDate,
        decimal boqTotal,
        bool hasActiveBoqLineItems,
        bool boqMismatchAcknowledged,
        string? boqMismatchReason,
        Guid actorId,
        DateTimeOffset now)
    {
        if (Status != ContractStatus.Draft)
        {
            return Result.Failure<ContractSignedV1>(ConflictError(ContractsErrorCodes.InvalidTransition));
        }

        if (!hasActiveBoqLineItems)
        {
            return Result.Failure<ContractSignedV1>(ValidationError(ContractsErrorCodes.BoqMismatch));
        }

        var targetVersion = _versions
            .Where(v => v.Status == ContractVersion.DraftStatus)
            .OrderByDescending(v => v.Version)
            .FirstOrDefault();

        if (targetVersion is null)
        {
            return Result.Failure<ContractSignedV1>(ValidationError(ContractsErrorCodes.TermsIncomplete));
        }

        var rulesCheck = targetVersion.ValidateRetentionRulesForSign();
        if (rulesCheck.IsFailure)
        {
            return Result.Failure<ContractSignedV1>(rulesCheck.Error);
        }

        if (!IsBoqWithinTolerance(boqTotal, targetVersion.ContractValue))
        {
            if (!boqMismatchAcknowledged || string.IsNullOrWhiteSpace(boqMismatchReason))
            {
                return Result.Failure<ContractSignedV1>(ValidationError(ContractsErrorCodes.BoqMismatch));
            }
        }

        foreach (var v in _versions)
        {
            v.SetCurrent(v.Id == targetVersion.Id, actorId, now);
        }

        targetVersion.MarkSigned(actorId, now);

        Status = ContractStatus.Signed;
        CurrentVersionId = targetVersion.Id;
        SignedDate = signedDate;
        OriginalContractValue = targetVersion.ContractValue;
        CurrentContractValue = targetVersion.ContractValue;
        UpdatedAt = now.UtcDateTime;
        UpdatedBy = actorId;
        RowVersion++;

        var evt = new ContractSignedV1(
            Id,
            targetVersion.Id,
            ProjectId,
            ClientPartyId,
            ContractNumber,
            ContractType.ToDbString(),
            Currency,
            OriginalContractValue,
            targetVersion.StartDate,
            targetVersion.CompletionDate,
            targetVersion.RetentionPct,
            targetVersion.AdvancePct,
            targetVersion.AdvanceRecoveryPct,
            targetVersion.VatRatePct,
            targetVersion.PaymentTermsDays,
            boqTotal,
            signedDate);

        return Result.Success(evt);
    }

    public Result<ContractVersion> SignAmendment(
        Guid versionId,
        DateOnly signedDate,
        Guid actorId,
        DateTimeOffset now)
    {
        if (Status is not (ContractStatus.Signed or ContractStatus.Active or ContractStatus.Suspended))
        {
            return Result.Failure<ContractVersion>(ConflictError(ContractsErrorCodes.InvalidTransition));
        }

        var targetVersion = _versions.FirstOrDefault(v => v.Id == versionId);
        if (targetVersion is null)
        {
            return Result.Failure<ContractVersion>(NotFoundError(ContractsErrorCodes.VersionNotFound));
        }

        if (targetVersion.Version <= 1 || targetVersion.Status != ContractVersion.DraftStatus)
        {
            return Result.Failure<ContractVersion>(ConflictError(ContractsErrorCodes.VersionNotDraft));
        }

        var rulesCheck = targetVersion.ValidateRetentionRulesForSign();
        if (rulesCheck.IsFailure)
        {
            return Result.Failure<ContractVersion>(rulesCheck.Error);
        }

        foreach (var v in _versions)
        {
            v.SetCurrent(v.Id == targetVersion.Id, actorId, now);
        }

        targetVersion.MarkSigned(actorId, now);
        CurrentVersionId = targetVersion.Id;
        CurrentContractValue = targetVersion.ContractValue;
        SignedDate ??= signedDate;
        UpdatedAt = now.UtcDateTime;
        UpdatedBy = actorId;
        RowVersion++;
        return Result.Success(targetVersion);
    }

    public Result<ContractVersion> StartAmendment(
        string changeReason,
        Guid? fromVersionId,
        Guid actorId,
        DateTimeOffset now)
    {
        if (Status is not (ContractStatus.Signed or ContractStatus.Active or ContractStatus.Suspended))
        {
            return Result.Failure<ContractVersion>(ConflictError(ContractsErrorCodes.InvalidTransition));
        }

        if (string.IsNullOrWhiteSpace(changeReason))
        {
            return Result.Failure<ContractVersion>(ValidationError(ContractsErrorCodes.ChangeReasonRequired));
        }

        if (_versions.Any(v => v.Status == ContractVersion.DraftStatus))
        {
            return Result.Failure<ContractVersion>(ConflictError(ContractsErrorCodes.ProjectHasOpenDraft));
        }

        var baseVersion = fromVersionId.HasValue
            ? _versions.FirstOrDefault(v => v.Id == fromVersionId.Value)
            : _versions.FirstOrDefault(v => v.IsCurrent) ?? _versions.OrderByDescending(v => v.Version).FirstOrDefault();

        if (baseVersion is null)
        {
            return Result.Failure<ContractVersion>(NotFoundError(ContractsErrorCodes.VersionNotFound));
        }

        var nextVersionNumber = _versions.Max(v => v.Version) + 1;
        var amendment = ContractVersion.CreateAmendment(
            TenantId,
            Id,
            nextVersionNumber,
            baseVersion,
            changeReason.Trim(),
            actorId,
            now);

        _versions.Add(amendment);
        UpdatedAt = now.UtcDateTime;
        UpdatedBy = actorId;
        RowVersion++;
        return Result.Success(amendment);
    }

    public Result Start(Guid actorId, DateTimeOffset now)
    {
        if (Status != ContractStatus.Signed)
        {
            return Result.Failure(ConflictError(ContractsErrorCodes.InvalidTransition));
        }

        Status = ContractStatus.Active;
        UpdatedAt = now.UtcDateTime;
        UpdatedBy = actorId;
        RowVersion++;
        return Result.Success();
    }

    public Result Resume(Guid actorId, DateTimeOffset now)
    {
        if (Status != ContractStatus.Suspended)
        {
            return Result.Failure(ConflictError(ContractsErrorCodes.InvalidTransition));
        }

        Status = ContractStatus.Active;
        UpdatedAt = now.UtcDateTime;
        UpdatedBy = actorId;
        RowVersion++;
        return Result.Success();
    }

    public Result Activate(Guid actorId, DateTimeOffset now) =>
        Status == ContractStatus.Signed ? Start(actorId, now) : Resume(actorId, now);

    public Result Suspend(Guid actorId, DateTimeOffset now)
    {
        if (Status != ContractStatus.Active)
        {
            return Result.Failure(ConflictError(ContractsErrorCodes.InvalidTransition));
        }

        Status = ContractStatus.Suspended;
        UpdatedAt = now.UtcDateTime;
        UpdatedBy = actorId;
        RowVersion++;
        return Result.Success();
    }

    public Result Complete(Guid actorId, DateTimeOffset now)
    {
        if (Status != ContractStatus.Active)
        {
            return Result.Failure(ConflictError(ContractsErrorCodes.InvalidTransition));
        }

        Status = ContractStatus.Completed;
        UpdatedAt = now.UtcDateTime;
        UpdatedBy = actorId;
        RowVersion++;
        return Result.Success();
    }

    public Result Terminate(string? reason, Guid actorId, DateTimeOffset now)
    {
        if (Status is not (ContractStatus.Signed or ContractStatus.Active or ContractStatus.Suspended))
        {
            return Result.Failure(ConflictError(ContractsErrorCodes.InvalidTransition));
        }

        if (string.IsNullOrWhiteSpace(reason))
        {
            return Result.Failure(ValidationError(ContractsErrorCodes.ChangeReasonRequired));
        }

        Status = ContractStatus.Terminated;
        UpdatedAt = now.UtcDateTime;
        UpdatedBy = actorId;
        RowVersion++;
        return Result.Success();
    }

    public Result Close(DateOnly closedDate, Guid actorId, DateTimeOffset now)
    {
        if (Status is not (ContractStatus.Completed or ContractStatus.Terminated))
        {
            return Result.Failure(ConflictError(ContractsErrorCodes.InvalidTransition));
        }

        Status = ContractStatus.Closed;
        ClosedDate = closedDate;
        UpdatedAt = now.UtcDateTime;
        UpdatedBy = actorId;
        RowVersion++;
        return Result.Success();
    }

    public void SetImportBatch(Guid batchId, Guid actorId, DateTimeOffset now)
    {
        ImportBatchId = batchId;
        UpdatedAt = now.UtcDateTime;
        UpdatedBy = actorId;
        RowVersion++;
    }

    public static bool IsBoqWithinTolerance(decimal boqTotal, decimal contractValue)
    {
        if (contractValue == 0m)
        {
            return boqTotal == 0m;
        }

        var diff = Math.Abs(boqTotal - contractValue);
        var maxAllowed = contractValue * BoqMismatchToleranceRatio;
        return diff <= maxAllowed;
    }

    private static decimal Round4(decimal v) => Math.Round(v, 4, MidpointRounding.AwayFromZero);

    private static Error ValidationError(string code) =>
        Error.Validation(code, ContractsErrorCodes.English(code));

    private static Error ConflictError(string code) =>
        Error.Conflict(code, ContractsErrorCodes.English(code));

    private static Error NotFoundError(string code) =>
        Error.NotFound(code, ContractsErrorCodes.English(code));
}
