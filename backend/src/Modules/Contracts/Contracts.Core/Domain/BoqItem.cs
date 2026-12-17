using Construction.Contracts.Contracts;
using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Contracts.Core.Domain;

/// <summary>
/// Hierarchical Bill of Quantities item (<c>contracts.boq_items</c>, Spec 09 §4.3, BR-CON-02, BR-CON-03, BR-CON-30).
/// </summary>
public sealed class BoqItem : ITenantScopedEntity, IAuditableEntity, IConcurrencyVersioned, ISoftDeletable
{
    private BoqItem() { }

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public Guid ContractId { get; private set; }
    public Guid? ParentId { get; private set; }
    public string ItemNo { get; private set; } = string.Empty;
    public BoqItemKind Kind { get; private set; }
    public string? DescriptionAr { get; private set; }
    public string? DescriptionEn { get; private set; }
    public string? UnitCode { get; private set; }
    public decimal OriginalQty { get; private set; }
    public decimal CurrentQty { get; private set; }
    public decimal OriginalRate { get; private set; }
    public decimal CurrentRate { get; private set; }
    public decimal OriginalAmount { get; private set; }
    public decimal CurrentAmount { get; private set; }
    public Guid? WorkPackageId { get; private set; }
    public Guid? CostCodeId { get; private set; }
    public int SortOrder { get; private set; }
    public Guid? OriginVariationId { get; private set; }
    public Guid? ImportBatchId { get; private set; }
    public uint RowVersion { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }
    public bool IsDeleted { get; set; }
    public DateTimeOffset? DeletedAt { get; private set; }
    public Guid? DeletedBy { get; private set; }

    public static decimal ComputeAmount(decimal qty, decimal rate) =>
        Math.Round(qty * rate, 4, MidpointRounding.AwayFromZero);

    public static Result<BoqItem> Create(
        TenantId tenantId,
        Guid contractId,
        Guid? parentId,
        string itemNo,
        BoqItemKind kind,
        string? descriptionAr,
        string? descriptionEn,
        string? unitCode,
        decimal originalQty,
        decimal originalRate,
        Guid? workPackageId,
        Guid? costCodeId,
        int sortOrder,
        Guid? importBatchId,
        Guid actorId,
        DateTimeOffset now)
    {
        var validation = ValidateFields(kind, itemNo, descriptionAr, descriptionEn, unitCode, originalQty, originalRate);
        if (validation.IsFailure)
        {
            return Result.Failure<BoqItem>(validation.Error);
        }

        var isPricedLeaf = kind.IsPricedLeaf();
        var normalizedQty = isPricedLeaf ? Math.Round(originalQty, 4, MidpointRounding.AwayFromZero) : 0m;
        var normalizedRate = isPricedLeaf ? Math.Round(originalRate, 4, MidpointRounding.AwayFromZero) : 0m;
        var amount = isPricedLeaf ? ComputeAmount(normalizedQty, normalizedRate) : 0m;

        return Result.Success(new BoqItem
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            ContractId = contractId,
            ParentId = parentId,
            ItemNo = itemNo.Trim(),
            Kind = kind,
            DescriptionAr = string.IsNullOrWhiteSpace(descriptionAr) ? null : descriptionAr.Trim(),
            DescriptionEn = string.IsNullOrWhiteSpace(descriptionEn) ? null : descriptionEn.Trim(),
            UnitCode = isPricedLeaf ? unitCode!.Trim() : null,
            OriginalQty = normalizedQty,
            CurrentQty = normalizedQty,
            OriginalRate = normalizedRate,
            CurrentRate = normalizedRate,
            OriginalAmount = amount,
            CurrentAmount = amount,
            WorkPackageId = isPricedLeaf ? workPackageId : null,
            CostCodeId = isPricedLeaf ? costCodeId : null,
            SortOrder = sortOrder,
            ImportBatchId = importBatchId,
            RowVersion = 1,
            CreatedAt = now.UtcDateTime,
            CreatedBy = actorId,
            UpdatedAt = now.UtcDateTime,
            UpdatedBy = actorId,
            IsDeleted = false
        });
    }

    public Result Update(
        ContractStatus contractStatus,
        Guid? parentId,
        string? descriptionAr,
        string? descriptionEn,
        string? unitCode,
        decimal originalQty,
        decimal originalRate,
        Guid? workPackageId,
        Guid? costCodeId,
        int sortOrder,
        Guid actorId,
        DateTimeOffset now)
    {
        if (contractStatus != ContractStatus.Draft)
        {
            return Result.Failure(Error.Conflict(
                ContractsErrorCodes.BoqLocked,
                ContractsErrorCodes.English(ContractsErrorCodes.BoqLocked)));
        }

        if (parentId == Id)
        {
            return Result.Failure(Error.Validation(
                ContractsErrorCodes.BoqInvalidHierarchy,
                ContractsErrorCodes.English(ContractsErrorCodes.BoqInvalidHierarchy)));
        }

        var validation = ValidateFields(Kind, ItemNo, descriptionAr, descriptionEn, unitCode, originalQty, originalRate);
        if (validation.IsFailure)
        {
            return validation;
        }

        var isPricedLeaf = Kind.IsPricedLeaf();
        var normalizedQty = isPricedLeaf ? Math.Round(originalQty, 4, MidpointRounding.AwayFromZero) : 0m;
        var normalizedRate = isPricedLeaf ? Math.Round(originalRate, 4, MidpointRounding.AwayFromZero) : 0m;
        var amount = isPricedLeaf ? ComputeAmount(normalizedQty, normalizedRate) : 0m;

        ParentId = parentId;
        DescriptionAr = string.IsNullOrWhiteSpace(descriptionAr) ? null : descriptionAr.Trim();
        DescriptionEn = string.IsNullOrWhiteSpace(descriptionEn) ? null : descriptionEn.Trim();
        UnitCode = isPricedLeaf ? unitCode!.Trim() : null;
        OriginalQty = normalizedQty;
        CurrentQty = normalizedQty;
        OriginalRate = normalizedRate;
        CurrentRate = normalizedRate;
        OriginalAmount = amount;
        CurrentAmount = amount;
        WorkPackageId = isPricedLeaf ? workPackageId : null;
        CostCodeId = isPricedLeaf ? costCodeId : null;
        SortOrder = sortOrder;
        UpdatedAt = now.UtcDateTime;
        UpdatedBy = actorId;
        RowVersion++;

        return Result.Success();
    }

    public void AssignWorkPackage(Guid? workPackageId, Guid actorId, DateTimeOffset now)
    {
        if (!Kind.IsPricedLeaf())
        {
            return;
        }

        WorkPackageId = workPackageId;
        UpdatedAt = now.UtcDateTime;
        UpdatedBy = actorId;
        RowVersion++;
    }

    public Result SoftDelete(ContractStatus contractStatus, Guid actorId, DateTimeOffset now)
    {
        if (contractStatus != ContractStatus.Draft)
        {
            return Result.Failure(Error.Conflict(
                ContractsErrorCodes.BoqLocked,
                ContractsErrorCodes.English(ContractsErrorCodes.BoqLocked)));
        }

        if (IsDeleted)
        {
            return Result.Success();
        }

        IsDeleted = true;
        DeletedAt = now;
        DeletedBy = actorId;
        UpdatedAt = now.UtcDateTime;
        UpdatedBy = actorId;
        RowVersion++;
        return Result.Success();
    }

    private static Result ValidateFields(
        BoqItemKind kind,
        string itemNo,
        string? descriptionAr,
        string? descriptionEn,
        string? unitCode,
        decimal qty,
        decimal rate)
    {
        if (!Enum.IsDefined(kind))
        {
            return Result.Failure(Error.Validation(
                ContractsErrorCodes.BoqItemInvalid,
                ContractsErrorCodes.English(ContractsErrorCodes.BoqItemInvalid)));
        }

        if (string.IsNullOrWhiteSpace(itemNo)
            || (string.IsNullOrWhiteSpace(descriptionAr) && string.IsNullOrWhiteSpace(descriptionEn)))
        {
            return Result.Failure(Error.Validation(
                ContractsErrorCodes.BoqItemInvalid,
                ContractsErrorCodes.English(ContractsErrorCodes.BoqItemInvalid)));
        }

        if (kind.IsPricedLeaf())
        {
            if (string.IsNullOrWhiteSpace(unitCode) || qty < 0m || rate < 0m)
            {
                return Result.Failure(Error.Validation(
                    ContractsErrorCodes.BoqItemInvalid,
                    ContractsErrorCodes.English(ContractsErrorCodes.BoqItemInvalid)));
            }
        }

        return Result.Success();
    }
}
