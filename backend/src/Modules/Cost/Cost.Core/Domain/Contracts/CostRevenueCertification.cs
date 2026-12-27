using Construction.Cost.Contracts;
using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Cost.Core.Domain.Contracts;

/// <summary>
/// Certified client revenue from <c>contracts.payment_application.certified.v1</c>. Gross certified
/// work value is revenue; retention, advance recovery, VAT and payable are kept as the certificate's
/// own breakdown so nothing is summed into a single figure (BR-X-02). Gross is allocated to work
/// packages in <see cref="CostRevenueCertificationLine"/> so later margin views have a real revenue
/// side. A closed month follows the same late-posting policy as the cost ledger: roll forward or
/// park in suspense.
/// </summary>
public sealed class CostRevenueCertification : ITenantScopedEntity
{
    private readonly List<CostRevenueCertificationLine> _lines = [];

    private CostRevenueCertification() { } // For EF Core

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public Guid ProjectId { get; private set; }
    public Guid ContractId { get; private set; }
    public Guid ApplicationId { get; private set; }
    public Guid CertificateId { get; private set; }
    public string Currency { get; private set; } = "SAR";
    public decimal CertifiedGross { get; private set; }
    public decimal CertifiedRetention { get; private set; }
    public decimal CertifiedAdvanceRecovery { get; private set; }
    public decimal CertifiedNet { get; private set; }
    public decimal CertifiedVat { get; private set; }
    public decimal CertifiedPayable { get; private set; }
    public DateOnly CertifiedDate { get; private set; }
    public DateOnly DueDate { get; private set; }
    public Guid? PeriodId { get; private set; }
    public DateOnly? OriginalPostingDate { get; private set; }
    public bool IsLatePosting { get; private set; }
    public bool IsSuspended { get; private set; }
    public Guid SourceEventId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public IReadOnlyList<CostRevenueCertificationLine> Lines => _lines;

    public static CostRevenueCertification Create(
        Guid id,
        TenantId tenantId,
        CertifiedRevenueDraft draft,
        RevenuePostingPlacement placement,
        Guid sourceEventId,
        DateTimeOffset createdAt)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(placement);

        if (id == Guid.Empty)
        {
            throw new ArgumentException("Revenue certification id cannot be empty.", nameof(id));
        }

        tenantId.EnsureValid();

        if (sourceEventId == Guid.Empty)
        {
            throw new DomainRuleViolation(CostErrorCodes.LineInvalid);
        }

        if (!placement.IsSuspended && (placement.PeriodId is null || placement.PeriodId == Guid.Empty))
        {
            throw new DomainRuleViolation(CostErrorCodes.PeriodClosed);
        }

        var lineSum = draft.Lines.Sum(line => ContractsCostRules.Round4(line.Amount));

        if (lineSum != draft.Amounts.Gross)
        {
            throw new DomainRuleViolation(CostErrorCodes.LineInvalid);
        }

        if (draft.Lines.Any(line => line.Amount <= 0m)
            || draft.Lines.Where(line => line.WorkPackageId is not null)
                .GroupBy(line => line.WorkPackageId)
                .Any(group => group.Count() > 1))
        {
            throw new DomainRuleViolation(CostErrorCodes.LineInvalid);
        }

        var certification = new CostRevenueCertification
        {
            Id = id,
            TenantId = tenantId,
            ProjectId = draft.ProjectId,
            ContractId = draft.ContractId,
            ApplicationId = draft.ApplicationId,
            CertificateId = draft.CertificateId,
            Currency = draft.Currency,
            CertifiedGross = draft.Amounts.Gross,
            CertifiedRetention = draft.Amounts.Retention,
            CertifiedAdvanceRecovery = draft.Amounts.AdvanceRecovery,
            CertifiedNet = draft.Amounts.Net,
            CertifiedVat = draft.Amounts.Vat,
            CertifiedPayable = draft.Amounts.Payable,
            CertifiedDate = draft.CertifiedDate,
            DueDate = draft.DueDate,
            PeriodId = placement.PeriodId,
            OriginalPostingDate = placement.OriginalPostingDate,
            IsLatePosting = placement.IsLatePosting,
            IsSuspended = placement.IsSuspended,
            SourceEventId = sourceEventId,
            CreatedAt = createdAt
        };

        foreach (var line in draft.Lines)
        {
            certification._lines.Add(CostRevenueCertificationLine.Create(
                Guid.CreateVersion7(),
                tenantId,
                id,
                line.WorkPackageId,
                line.Amount));
        }

        return certification;
    }
}

/// <summary>One work package's share of a certified revenue amount; null work package is unallocated.</summary>
public sealed class CostRevenueCertificationLine : ITenantScopedEntity
{
    private CostRevenueCertificationLine() { } // For EF Core

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public Guid CertificationId { get; private set; }
    public Guid? WorkPackageId { get; private set; }
    public decimal GrossAmount { get; private set; }

    public static CostRevenueCertificationLine Create(
        Guid id,
        TenantId tenantId,
        Guid certificationId,
        Guid? workPackageId,
        decimal grossAmount)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Revenue certification line id cannot be empty.", nameof(id));
        }

        tenantId.EnsureValid();

        if (certificationId == Guid.Empty)
        {
            throw new DomainRuleViolation(CostErrorCodes.LineInvalid);
        }

        if (workPackageId == Guid.Empty)
        {
            throw new DomainRuleViolation(CostErrorCodes.LineInvalid);
        }

        var amount = ContractsCostRules.Round4(grossAmount);

        if (amount <= 0m)
        {
            throw new DomainRuleViolation(CostErrorCodes.LineInvalid);
        }

        return new CostRevenueCertificationLine
        {
            Id = id,
            TenantId = tenantId,
            CertificationId = certificationId,
            WorkPackageId = workPackageId,
            GrossAmount = amount
        };
    }
}
