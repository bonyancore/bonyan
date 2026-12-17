using Construction.Kernel.Tenancy;

namespace Construction.Contracts.Core.Domain;

/// <summary>
/// Itemized variance between submitted application and client certificate (Spec 09 §4.18, BR-CON-17).
/// </summary>
public sealed class CertificateDifference
{
    private CertificateDifference() { }

    public Guid Id { get; private set; }
    public TenantId TenantId { get; private set; }
    public Guid CertificateId { get; private set; }
    public DifferenceScope Scope { get; private set; }
    public Guid? ApplicationLineId { get; private set; }
    public decimal SubmittedAmount { get; private set; }
    public decimal CertifiedAmount { get; private set; }
    public decimal DifferenceAmount { get; private set; }
    public DifferenceReason ReasonCode { get; private set; }
    public string? Explanation { get; private set; }
    public DisputeStatus DisputeStatus { get; private set; }
    public Guid? ResolvedInApplicationId { get; private set; }

    internal static CertificateDifference Create(
        TenantId tenantId,
        Guid certificateId,
        DifferenceScope scope,
        Guid? applicationLineId,
        decimal submittedAmount,
        decimal certifiedAmount,
        DifferenceReason reasonCode,
        string? explanation,
        DisputeStatus disputeStatus)
    {
        var sub = Round4(submittedAmount);
        var cert = Round4(certifiedAmount);
        return new CertificateDifference
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            CertificateId = certificateId,
            Scope = scope,
            ApplicationLineId = applicationLineId,
            SubmittedAmount = sub,
            CertifiedAmount = cert,
            DifferenceAmount = Round4(sub - cert),
            ReasonCode = reasonCode,
            Explanation = string.IsNullOrWhiteSpace(explanation) ? null : explanation.Trim(),
            DisputeStatus = disputeStatus,
            ResolvedInApplicationId = null
        };
    }

    public bool IsGrossRelated =>
        Scope is DifferenceScope.Line or DifferenceScope.Variation or DifferenceScope.Other;

    private static decimal Round4(decimal value) => Math.Round(value, 4, MidpointRounding.AwayFromZero);
}
