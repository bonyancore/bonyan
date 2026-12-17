using Construction.Kernel.Tenancy;

namespace Construction.Contracts.Core.Domain;

/// <summary>
/// Fixed deduction row on a <see cref="PaymentApplication"/> (Spec 09 §4.15).
/// </summary>
public sealed class PaymentApplicationDeduction
{
    private PaymentApplicationDeduction() { }

    public Guid Id { get; private set; }
    public TenantId TenantId { get; private set; }
    public Guid ApplicationId { get; private set; }
    public DeductionType DeductionType { get; private set; }
    public string Description { get; private set; } = string.Empty;
    public decimal Amount { get; private set; }
    public Guid? ReferenceDocumentId { get; private set; }
    public Guid? TaxCodeId { get; private set; }

    internal static PaymentApplicationDeduction Create(
        TenantId tenantId,
        Guid applicationId,
        DeductionType deductionType,
        string description,
        decimal amount,
        Guid? referenceDocumentId,
        Guid? taxCodeId)
    {
        return new PaymentApplicationDeduction
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            ApplicationId = applicationId,
            DeductionType = deductionType,
            Description = description.Trim(),
            Amount = Math.Round(amount, 4, MidpointRounding.AwayFromZero),
            ReferenceDocumentId = referenceDocumentId,
            TaxCodeId = taxCodeId
        };
    }
}
