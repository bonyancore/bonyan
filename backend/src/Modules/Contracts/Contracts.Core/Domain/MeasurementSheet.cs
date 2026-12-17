using Construction.Contracts.Contracts;
using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Contracts.Core.Domain;

/// <summary>
/// Period measurement sheet aggregate (<c>contracts.measurement_sheets</c>, Spec 09 §4.9, §5.2).
/// Lifecycle: <c>draft -&gt; verified -&gt; locked</c> (plus reopen/unlock).
/// </summary>
public sealed class MeasurementSheet : ITenantScopedEntity, IAuditableEntity
{
    private readonly List<MeasurementLine> _lines = [];

    private MeasurementSheet() { }

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public Guid ContractId { get; private set; }
    public string SheetNumber { get; private set; } = string.Empty;
    public int PeriodNo { get; private set; }
    public DateOnly PeriodStart { get; private set; }
    public DateOnly PeriodEnd { get; private set; }
    public MeasurementStatus Status { get; private set; }
    public Guid? VerifiedBy { get; private set; }
    public DateTimeOffset? VerifiedAt { get; private set; }
    public Guid? LockedByApplicationId { get; private set; }
    public uint RowVersion { get; private set; }

    public DateTime CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }

    public IReadOnlyCollection<MeasurementLine> Lines => _lines.AsReadOnly();

    public static Result<MeasurementSheet> Create(
        TenantId tenantId,
        Guid contractId,
        string sheetNumber,
        int periodNo,
        DateOnly periodStart,
        DateOnly periodEnd,
        Guid actorId,
        DateTimeOffset now,
        Guid? explicitId = null)
    {
        if (contractId == Guid.Empty
            || string.IsNullOrWhiteSpace(sheetNumber)
            || periodNo <= 0
            || periodEnd < periodStart)
        {
            return Result.Failure<MeasurementSheet>(Error.Validation(
                ContractsErrorCodes.PeriodOverlap,
                ContractsErrorCodes.English(ContractsErrorCodes.PeriodOverlap)));
        }

        return Result.Success(new MeasurementSheet
        {
            Id = explicitId ?? Guid.CreateVersion7(),
            TenantId = tenantId,
            ContractId = contractId,
            SheetNumber = sheetNumber.Trim(),
            PeriodNo = periodNo,
            PeriodStart = periodStart,
            PeriodEnd = periodEnd,
            Status = MeasurementStatus.Draft,
            RowVersion = 1,
            CreatedAt = now.UtcDateTime,
            CreatedBy = actorId,
            UpdatedAt = now.UtcDateTime,
            UpdatedBy = actorId
        });
    }

    public MeasurementLine AddLine(
        Guid boqItemId,
        string unitCode,
        decimal previousQty,
        decimal currentQty,
        decimal? suggestedQty,
        Guid[]? sourceFactIds,
        decimal boqCurrentQty)
    {
        var line = MeasurementLine.Create(
            TenantId, Id, boqItemId, unitCode, previousQty, currentQty, suggestedQty, sourceFactIds, boqCurrentQty);
        _lines.Add(line);
        return line;
    }

    public Result UpdateLineQuantity(
        Guid lineId,
        decimal currentQty,
        bool isCorrection,
        string? correctionReason,
        bool canCorrectNegative,
        string? notes,
        decimal boqCurrentQty,
        Guid actorId,
        DateTimeOffset now)
    {
        if (Status != MeasurementStatus.Draft)
        {
            return Result.Failure(Error.Conflict(
                ContractsErrorCodes.SheetNotEditable,
                ContractsErrorCodes.English(ContractsErrorCodes.SheetNotEditable)));
        }

        var line = _lines.FirstOrDefault(l => l.Id == lineId);
        if (line is null)
        {
            return Result.Failure(Error.NotFound(
                ContractsErrorCodes.SheetLineNotFound,
                ContractsErrorCodes.English(ContractsErrorCodes.SheetLineNotFound)));
        }

        var res = line.UpdateQuantity(
            currentQty, isCorrection, correctionReason, canCorrectNegative, notes, boqCurrentQty);
        if (res.IsFailure)
        {
            return res;
        }

        UpdatedAt = now.UtcDateTime;
        UpdatedBy = actorId;
        RowVersion++;
        return Result.Success();
    }

    public Result<IReadOnlyList<MeasurementLine>> ApplySuggestions(
        IReadOnlyCollection<Guid>? lineIds,
        IReadOnlyDictionary<Guid, decimal> boqCurrentQtyByItemId,
        Guid actorId,
        DateTimeOffset now)
    {
        if (Status != MeasurementStatus.Draft)
        {
            return Result.Failure<IReadOnlyList<MeasurementLine>>(Error.Conflict(
                ContractsErrorCodes.SheetNotEditable,
                ContractsErrorCodes.English(ContractsErrorCodes.SheetNotEditable)));
        }

        var filter = lineIds is { Count: > 0 } ? lineIds.ToHashSet() : null;
        var changed = new List<MeasurementLine>();

        foreach (var line in _lines)
        {
            if (filter is not null && !filter.Contains(line.Id))
            {
                continue;
            }

            var boqQty = boqCurrentQtyByItemId.GetValueOrDefault(line.BoqItemId, 0m);
            if (line.ApplySuggestion(boqQty))
            {
                changed.Add(line);
            }
        }

        if (changed.Count > 0)
        {
            UpdatedAt = now.UtcDateTime;
            UpdatedBy = actorId;
            RowVersion++;
        }

        return Result.Success<IReadOnlyList<MeasurementLine>>(changed);
    }

    public Result<MeasurementLine> VerifyLine(Guid lineId, Guid actorId, DateTimeOffset now)
    {
        if (Status != MeasurementStatus.Draft)
        {
            return Result.Failure<MeasurementLine>(Error.Conflict(
                ContractsErrorCodes.SheetNotEditable,
                ContractsErrorCodes.English(ContractsErrorCodes.SheetNotEditable)));
        }

        var line = _lines.FirstOrDefault(l => l.Id == lineId);
        if (line is null)
        {
            return Result.Failure<MeasurementLine>(Error.NotFound(
                ContractsErrorCodes.SheetLineNotFound,
                ContractsErrorCodes.English(ContractsErrorCodes.SheetLineNotFound)));
        }

        if (line.SourceFactIds is null || line.SourceFactIds.Length == 0)
        {
            return Result.Failure<MeasurementLine>(Error.Validation(
                ContractsErrorCodes.NoExecutedFact,
                ContractsErrorCodes.English(ContractsErrorCodes.NoExecutedFact)));
        }

        line.MarkVerified();
        UpdatedAt = now.UtcDateTime;
        UpdatedBy = actorId;
        RowVersion++;
        return Result.Success(line);
    }

    public Result Verify(IReadOnlyCollection<Guid>? verifiedLineIds, Guid actorId, DateTimeOffset now)
    {
        if (Status != MeasurementStatus.Draft)
        {
            return Result.Failure(Error.Conflict(
                ContractsErrorCodes.InvalidTransition,
                ContractsErrorCodes.English(ContractsErrorCodes.InvalidTransition)));
        }

        if (verifiedLineIds is { Count: > 0 })
        {
            var idSet = verifiedLineIds.ToHashSet();
            foreach (var line in _lines.Where(l => idSet.Contains(l.Id)))
            {
                line.MarkVerified();
            }
        }

        // Spec 09 §5.2: every line with current_qty > 0 must have is_verified = true
        if (_lines.Any(l => l.CurrentQty > 0m && !l.IsVerified))
        {
            return Result.Failure(Error.Validation(
                ContractsErrorCodes.MeasurementNotVerified,
                ContractsErrorCodes.English(ContractsErrorCodes.MeasurementNotVerified)));
        }

        Status = MeasurementStatus.Verified;
        VerifiedBy = actorId;
        VerifiedAt = now;
        UpdatedAt = now.UtcDateTime;
        UpdatedBy = actorId;
        RowVersion++;
        return Result.Success();
    }

    public Result Reopen(bool isReferencedByApplication, Guid actorId, DateTimeOffset now)
    {
        if (Status != MeasurementStatus.Verified || isReferencedByApplication)
        {
            return Result.Failure(Error.Conflict(
                ContractsErrorCodes.InvalidTransition,
                ContractsErrorCodes.English(ContractsErrorCodes.InvalidTransition)));
        }

        Status = MeasurementStatus.Draft;
        VerifiedBy = null;
        VerifiedAt = null;
        UpdatedAt = now.UtcDateTime;
        UpdatedBy = actorId;
        RowVersion++;
        return Result.Success();
    }

    public Result LockForApplication(Guid applicationId, Guid actorId, DateTimeOffset now)
    {
        if (Status != MeasurementStatus.Verified)
        {
            return Result.Failure(Error.Conflict(
                ContractsErrorCodes.SheetNotVerified,
                ContractsErrorCodes.English(ContractsErrorCodes.SheetNotVerified)));
        }

        Status = MeasurementStatus.Locked;
        LockedByApplicationId = applicationId;
        UpdatedAt = now.UtcDateTime;
        UpdatedBy = actorId;
        RowVersion++;
        return Result.Success();
    }

    public Result UnlockFromReturnedApplication(Guid applicationId, Guid actorId, DateTimeOffset now)
    {
        if (Status != MeasurementStatus.Locked || LockedByApplicationId != applicationId)
        {
            return Result.Failure(Error.Conflict(
                ContractsErrorCodes.InvalidTransition,
                ContractsErrorCodes.English(ContractsErrorCodes.InvalidTransition)));
        }

        Status = MeasurementStatus.Verified;
        LockedByApplicationId = null;
        UpdatedAt = now.UtcDateTime;
        UpdatedBy = actorId;
        RowVersion++;
        return Result.Success();
    }
}
