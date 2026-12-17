using Construction.Contracts.Core.Domain.Calculation;
using Construction.Kernel.Tenancy;

namespace Construction.Contracts.Core.Domain;

/// <summary>
/// Frozen/valued BOQ line inside a <see cref="PaymentApplication"/> (Spec 09 §4.13).
/// </summary>
public sealed class PaymentApplicationLine
{
    private PaymentApplicationLine() { }

    public Guid Id { get; private set; }
    public TenantId TenantId { get; private set; }
    public Guid ApplicationId { get; private set; }
    public Guid BoqItemId { get; private set; }
    public Guid WorkPackageId { get; private set; }
    public decimal Rate { get; private set; }
    public string UnitCode { get; private set; } = string.Empty;
    public decimal PreviousQty { get; private set; }
    public decimal CurrentQty { get; private set; }
    public decimal CumulativeQty { get; private set; }
    public decimal PreviousAmount { get; private set; }
    public decimal CurrentAmount { get; private set; }
    public decimal CumulativeAmount { get; private set; }
    public decimal BoqQty { get; private set; }
    public bool OverBoq { get; private set; }
    public bool ProgressVerified { get; private set; }

    internal static PaymentApplicationLine Create(
        TenantId tenantId,
        Guid applicationId,
        Guid workPackageId,
        CertificateLineValuation valuation,
        bool progressVerified)
    {
        return new PaymentApplicationLine
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            ApplicationId = applicationId,
            BoqItemId = valuation.BoqItemId,
            WorkPackageId = workPackageId,
            Rate = valuation.Rate,
            UnitCode = valuation.UnitCode,
            PreviousQty = valuation.PreviousQty,
            CurrentQty = valuation.CurrentQty,
            CumulativeQty = valuation.CumulativeQty,
            PreviousAmount = valuation.PreviousAmount,
            CurrentAmount = valuation.CurrentAmount,
            CumulativeAmount = valuation.CumulativeAmount,
            BoqQty = valuation.BoqQty,
            OverBoq = valuation.OverBoq,
            ProgressVerified = progressVerified
        };
    }
}
