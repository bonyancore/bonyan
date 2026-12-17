using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;

namespace Construction.Contracts.Core.Domain;

/// <summary>
/// Client certification record for a submitted <see cref="PaymentApplication"/> (Spec 09 §4.17, BR-CON-15..17).
/// </summary>
public sealed class Certificate : ITenantScopedEntity
{
    private readonly List<CertificateDifference> _differences = [];

    private Certificate() { }

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public Guid ApplicationId { get; private set; }
    public Guid ContractId { get; private set; }
    public Guid ProjectId { get; private set; }
    public string CertificateNumber { get; private set; } = string.Empty;
    public string? ExternalRef { get; private set; }
    public DateOnly CertifiedDate { get; private set; }
    public DateOnly ReceivedDate { get; private set; }
    public DateOnly DueDate { get; private set; }
    public decimal CertifiedWorkTotal { get; private set; }
    public decimal CertifiedVariationTotal { get; private set; }
    public decimal CertifiedGross { get; private set; }
    public decimal CertifiedAdvanceRecovery { get; private set; }
    public decimal CertifiedRetention { get; private set; }
    public decimal CertifiedDeductions { get; private set; }
    public decimal CertifiedNet { get; private set; }
    public decimal CertifiedVat { get; private set; }
    public decimal CertifiedPayable { get; private set; }
    public decimal DifferenceGross { get; private set; }
    public decimal DifferencePayable { get; private set; }
    public Guid? CertifiedPdfFileId { get; private set; }
    public Guid RecordedBy { get; private set; }

    public IReadOnlyCollection<CertificateDifference> Differences => _differences.AsReadOnly();

    internal static Certificate Create(
        Guid id,
        TenantId tenantId,
        Guid applicationId,
        Guid contractId,
        Guid projectId,
        string certificateNumber,
        string? externalRef,
        DateOnly certifiedDate,
        DateOnly receivedDate,
        DateOnly dueDate,
        decimal certifiedWorkTotal,
        decimal certifiedVariationTotal,
        decimal certifiedGross,
        decimal certifiedAdvanceRecovery,
        decimal certifiedRetention,
        decimal certifiedDeductions,
        decimal certifiedNet,
        decimal certifiedVat,
        decimal certifiedPayable,
        decimal differenceGross,
        decimal differencePayable,
        Guid? certifiedPdfFileId,
        Guid recordedBy)
    {
        return new Certificate
        {
            Id = id,
            TenantId = tenantId,
            ApplicationId = applicationId,
            ContractId = contractId,
            ProjectId = projectId,
            CertificateNumber = certificateNumber.Trim(),
            ExternalRef = string.IsNullOrWhiteSpace(externalRef) ? null : externalRef.Trim(),
            CertifiedDate = certifiedDate,
            ReceivedDate = receivedDate,
            DueDate = dueDate,
            CertifiedWorkTotal = Round4(certifiedWorkTotal),
            CertifiedVariationTotal = Round4(certifiedVariationTotal),
            CertifiedGross = Round4(certifiedGross),
            CertifiedAdvanceRecovery = Round4(certifiedAdvanceRecovery),
            CertifiedRetention = Round4(certifiedRetention),
            CertifiedDeductions = Round4(certifiedDeductions),
            CertifiedNet = Round4(certifiedNet),
            CertifiedVat = Round4(certifiedVat),
            CertifiedPayable = Round4(certifiedPayable),
            DifferenceGross = Round4(differenceGross),
            DifferencePayable = Round4(differencePayable),
            CertifiedPdfFileId = certifiedPdfFileId,
            RecordedBy = recordedBy
        };
    }

    internal void AddDifference(CertificateDifference difference) => _differences.Add(difference);

    private static decimal Round4(decimal value) => Math.Round(value, 4, MidpointRounding.AwayFromZero);
}
