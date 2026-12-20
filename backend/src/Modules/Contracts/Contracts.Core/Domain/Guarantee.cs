using Construction.Contracts.Contracts;
using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Contracts.Core.Domain;

public sealed record GuaranteeScanOutcome(
    bool EmitExpiringAlert,
    int DaysLeft,
    bool IsExpired);

/// <summary>
/// Bank guarantee letter (<c>contracts.guarantees</c>, Spec 09 §4.25, §5.6, BR-CON-14, BR-CON-20).
/// </summary>
public sealed class Guarantee : ITenantScopedEntity, IAuditableEntity, IConcurrencyVersioned
{
    private Guarantee() { }

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public string GuaranteeNumber { get; private set; } = string.Empty;
    public Guid ContractId { get; private set; }
    public Guid ProjectId { get; private set; }
    public GuaranteeType GuaranteeType { get; private set; }
    public Guid BankPartyId { get; private set; }
    public string BankRef { get; private set; } = string.Empty;
    public decimal Amount { get; private set; }
    public string Currency { get; private set; } = string.Empty;
    public DateOnly IssueDate { get; private set; }
    public DateOnly ExpiryDate { get; private set; }
    public GuaranteeStatus Status { get; private set; }
    public bool ReducesWithAdvance { get; private set; }
    public decimal CurrentAmount { get; private set; }
    public Guid? RenewedFromId { get; private set; }
    public DateOnly? ReleaseDate { get; private set; }
    public bool AlertSent30 { get; private set; }
    public bool AlertSent7 { get; private set; }
    public Guid? FileId { get; private set; }
    public string? ActionReason { get; private set; }
    public uint RowVersion { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }

    public static Result<Guarantee> Create(
        TenantId tenantId,
        Guid contractId,
        Guid projectId,
        string guaranteeNumber,
        GuaranteeType guaranteeType,
        Guid bankPartyId,
        string bankRef,
        decimal amount,
        string currency,
        DateOnly issueDate,
        DateOnly expiryDate,
        bool reducesWithAdvance,
        Guid? fileId,
        Guid actorId,
        DateTimeOffset now,
        Guid? explicitId = null,
        Guid? renewedFromId = null)
    {
        if (string.IsNullOrWhiteSpace(guaranteeNumber))
        {
            return Result.Failure<Guarantee>(Error.Validation(
                ContractsErrorCodes.HeaderInvalid,
                "Guarantee number is required."));
        }

        if (bankPartyId == Guid.Empty || string.IsNullOrWhiteSpace(bankRef) || bankRef.Trim().Length > 128)
        {
            return Result.Failure<Guarantee>(Error.Validation(
                ContractsErrorCodes.HeaderInvalid,
                "Bank party and bank reference are required."));
        }

        var normalizedAmount = Round4(amount);
        if (normalizedAmount <= 0m)
        {
            return Result.Failure<Guarantee>(Error.Validation(
                ContractsErrorCodes.CalcInvalidInput,
                "Guarantee amount must be greater than zero."));
        }

        if (expiryDate <= issueDate)
        {
            return Result.Failure<Guarantee>(Error.Validation(
                ContractsErrorCodes.GuaranteeDatesInvalid,
                ContractsErrorCodes.English(ContractsErrorCodes.GuaranteeDatesInvalid)));
        }

        if (string.IsNullOrWhiteSpace(currency) || currency.Trim().Length != 3)
        {
            return Result.Failure<Guarantee>(Error.Validation(
                ContractsErrorCodes.CurrencyMismatch,
                ContractsErrorCodes.English(ContractsErrorCodes.CurrencyMismatch)));
        }

        return Result.Success(new Guarantee
        {
            Id = explicitId is { } id && id != Guid.Empty ? id : Guid.NewGuid(),
            TenantId = tenantId,
            GuaranteeNumber = guaranteeNumber.Trim(),
            ContractId = contractId,
            ProjectId = projectId,
            GuaranteeType = guaranteeType,
            BankPartyId = bankPartyId,
            BankRef = bankRef.Trim(),
            Amount = normalizedAmount,
            Currency = currency.Trim().ToUpperInvariant(),
            IssueDate = issueDate,
            ExpiryDate = expiryDate,
            Status = GuaranteeStatus.Active,
            ReducesWithAdvance = reducesWithAdvance,
            CurrentAmount = normalizedAmount,
            RenewedFromId = renewedFromId,
            ReleaseDate = null,
            AlertSent30 = false,
            AlertSent7 = false,
            FileId = fileId,
            RowVersion = 1,
            CreatedAt = now.UtcDateTime,
            CreatedBy = actorId,
            UpdatedAt = now.UtcDateTime,
            UpdatedBy = actorId
        });
    }

    public Result UpdateDetails(
        Guid? bankPartyId,
        string? bankRef,
        decimal? amount,
        DateOnly? issueDate,
        DateOnly? expiryDate,
        bool? reducesWithAdvance,
        Guid? fileId,
        Guid actorId,
        DateTimeOffset now)
    {
        if (Status is not (GuaranteeStatus.Active or GuaranteeStatus.Expiring))
        {
            return Result.Failure(Error.Conflict(
                ContractsErrorCodes.InvalidTransition,
                ContractsErrorCodes.English(ContractsErrorCodes.InvalidTransition)));
        }

        var nextBankParty = bankPartyId ?? BankPartyId;
        var nextBankRef = bankRef is null ? BankRef : bankRef.Trim();
        var nextAmount = amount.HasValue ? Round4(amount.Value) : Amount;
        var nextIssue = issueDate ?? IssueDate;
        var nextExpiry = expiryDate ?? ExpiryDate;
        var nextReduces = reducesWithAdvance ?? ReducesWithAdvance;

        if (nextBankParty == Guid.Empty || string.IsNullOrWhiteSpace(nextBankRef) || nextBankRef.Length > 128)
        {
            return Result.Failure(Error.Validation(
                ContractsErrorCodes.HeaderInvalid,
                "Bank party and bank reference are required."));
        }

        if (nextAmount <= 0m)
        {
            return Result.Failure(Error.Validation(
                ContractsErrorCodes.CalcInvalidInput,
                "Guarantee amount must be greater than zero."));
        }

        if (nextExpiry <= nextIssue)
        {
            return Result.Failure(Error.Validation(
                ContractsErrorCodes.GuaranteeDatesInvalid,
                ContractsErrorCodes.English(ContractsErrorCodes.GuaranteeDatesInvalid)));
        }

        BankPartyId = nextBankParty;
        BankRef = nextBankRef;
        Amount = nextAmount;
        IssueDate = nextIssue;
        ExpiryDate = nextExpiry;
        ReducesWithAdvance = nextReduces;
        CurrentAmount = nextReduces ? Math.Min(CurrentAmount, nextAmount) : nextAmount;
        if (fileId.HasValue)
        {
            FileId = fileId;
        }

        UpdatedAt = now.UtcDateTime;
        UpdatedBy = actorId;
        RowVersion++;
        return Result.Success();
    }

    public Result<Guarantee> Renew(
        string newGuaranteeNumber,
        DateOnly newExpiryDate,
        decimal? newAmount,
        string? newBankRef,
        Guid? fileId,
        string? note,
        Guid actorId,
        DateTimeOffset now,
        Guid? newGuaranteeId = null)
    {
        if (Status is not (GuaranteeStatus.Active or GuaranteeStatus.Expiring))
        {
            return Result.Failure<Guarantee>(Error.Conflict(
                ContractsErrorCodes.InvalidTransition,
                ContractsErrorCodes.English(ContractsErrorCodes.InvalidTransition)));
        }

        if (newExpiryDate <= ExpiryDate)
        {
            return Result.Failure<Guarantee>(Error.Validation(
                ContractsErrorCodes.RenewalMustExtend,
                ContractsErrorCodes.English(ContractsErrorCodes.RenewalMustExtend)));
        }

        var nextIssueDate = IssueDate > ExpiryDate ? IssueDate : ExpiryDate;
        var renewalResult = Create(
            TenantId,
            ContractId,
            ProjectId,
            newGuaranteeNumber,
            GuaranteeType,
            BankPartyId,
            string.IsNullOrWhiteSpace(newBankRef) ? BankRef : newBankRef,
            newAmount ?? Amount,
            Currency,
            nextIssueDate,
            newExpiryDate,
            ReducesWithAdvance,
            fileId ?? FileId,
            actorId,
            now,
            newGuaranteeId,
            renewedFromId: Id);

        if (renewalResult.IsFailure)
        {
            return renewalResult;
        }

        Status = GuaranteeStatus.Renewed;
        ActionReason = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        UpdatedAt = now.UtcDateTime;
        UpdatedBy = actorId;
        RowVersion++;
        return renewalResult;
    }

    public Result Release(
        DateOnly releaseDate,
        Guid releaseLetterFileId,
        string? reason,
        Guid actorId,
        DateTimeOffset now)
    {
        if (Status is not (GuaranteeStatus.Active or GuaranteeStatus.Expiring))
        {
            return Result.Failure(Error.Conflict(
                ContractsErrorCodes.InvalidTransition,
                ContractsErrorCodes.English(ContractsErrorCodes.InvalidTransition)));
        }

        if (releaseLetterFileId == Guid.Empty)
        {
            return Result.Failure(Error.Validation(
                ContractsErrorCodes.GuaranteeReleaseFileRequired,
                ContractsErrorCodes.English(ContractsErrorCodes.GuaranteeReleaseFileRequired)));
        }

        if (CreatedBy is { } creator && actorId == creator)
        {
            return Result.Failure(Error.Forbidden(
                ContractsErrorCodes.SelfApprovalNotAllowed,
                ContractsErrorCodes.English(ContractsErrorCodes.SelfApprovalNotAllowed)));
        }

        Status = GuaranteeStatus.Released;
        ReleaseDate = releaseDate;
        FileId = releaseLetterFileId;
        ActionReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        UpdatedAt = now.UtcDateTime;
        UpdatedBy = actorId;
        RowVersion++;
        return Result.Success();
    }

    public Result Call(
        string reason,
        Guid? noticeFileId,
        Guid actorId,
        DateTimeOffset now)
    {
        if (Status != GuaranteeStatus.Active)
        {
            return Result.Failure(Error.Conflict(
                ContractsErrorCodes.InvalidTransition,
                ContractsErrorCodes.English(ContractsErrorCodes.InvalidTransition)));
        }

        if (string.IsNullOrWhiteSpace(reason))
        {
            return Result.Failure(Error.Validation(
                ContractsErrorCodes.ChangeReasonRequired,
                "A reason describing the bank notice is required to call a guarantee."));
        }

        Status = GuaranteeStatus.Called;
        if (noticeFileId.HasValue && noticeFileId.Value != Guid.Empty)
        {
            FileId = noticeFileId;
        }

        ActionReason = reason.Trim();
        UpdatedAt = now.UtcDateTime;
        UpdatedBy = actorId;
        RowVersion++;
        return Result.Success();
    }

    public bool ApplyAdvanceReduction(
        decimal advanceOutstanding,
        decimal advanceReceived,
        Guid actorId,
        DateTimeOffset now)
    {
        if (!ReducesWithAdvance ||
            Status is not (GuaranteeStatus.Active or GuaranteeStatus.Expiring) ||
            advanceReceived <= 0m)
        {
            return false;
        }

        var reduced = Round4(Amount * advanceOutstanding / advanceReceived);
        var clamped = Math.Clamp(reduced, 0m, Amount);
        if (clamped == CurrentAmount)
        {
            return false;
        }

        CurrentAmount = clamped;
        UpdatedAt = now.UtcDateTime;
        UpdatedBy = actorId;
        RowVersion++;
        return true;
    }

    public GuaranteeScanOutcome EvaluateExpiryScan(DateOnly today, DateTimeOffset now)
    {
        if (Status == GuaranteeStatus.Expired)
        {
            return new GuaranteeScanOutcome(false, 0, true);
        }

        if (Status is not (GuaranteeStatus.Active or GuaranteeStatus.Expiring))
        {
            return new GuaranteeScanOutcome(false, 0, false);
        }

        if (ExpiryDate < today)
        {
            Status = GuaranteeStatus.Expired;
            UpdatedAt = now.UtcDateTime;
            RowVersion++;
            return new GuaranteeScanOutcome(false, 0, true);
        }

        var daysLeft = ExpiryDate.DayNumber - today.DayNumber;
        var emitAlert = false;

        if (daysLeft <= 30)
        {
            if (Status != GuaranteeStatus.Expiring)
            {
                Status = GuaranteeStatus.Expiring;
                UpdatedAt = now.UtcDateTime;
                RowVersion++;
            }

            if (daysLeft <= 7 && !AlertSent7)
            {
                AlertSent30 = true;
                AlertSent7 = true;
                UpdatedAt = now.UtcDateTime;
                RowVersion++;
                emitAlert = true;
            }
            else if (!AlertSent30)
            {
                AlertSent30 = true;
                UpdatedAt = now.UtcDateTime;
                RowVersion++;
                emitAlert = true;
            }
        }

        return new GuaranteeScanOutcome(emitAlert, daysLeft, false);
    }

    private static decimal Round4(decimal value) => Math.Round(value, 4, MidpointRounding.AwayFromZero);
}

