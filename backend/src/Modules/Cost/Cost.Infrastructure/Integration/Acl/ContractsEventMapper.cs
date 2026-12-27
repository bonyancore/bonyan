using Construction.Contracts.Contracts.Events;
using Construction.Cost.Core.Domain.Contracts;
using Construction.Kernel.Tenancy;

namespace Construction.Cost.Infrastructure.Integration.Acl;

/// <summary>
/// Anti-corruption layer between the Contracts integration events and Cost's domain (CST-208b).
/// The only place that reads the foreign event types; every field goes through a Cost domain factory
/// so validation, precision and idempotency keys have one definition.
/// </summary>
internal static class ContractsEventMapper
{
    public static CostContractValue MapContractSigned(
        Guid id,
        TenantId tenantId,
        ContractSignedV1 payload,
        Guid sourceEventId,
        DateTimeOffset createdAt)
    {
        ArgumentNullException.ThrowIfNull(payload);

        return CostContractValue.Create(
            id,
            tenantId,
            payload.ProjectId,
            payload.ContractId,
            payload.VersionId,
            payload.ClientPartyId,
            payload.ContractNumber,
            payload.ContractType,
            payload.Currency,
            payload.Value,
            payload.BoqTotal,
            payload.RetentionPct,
            payload.AdvancePct,
            payload.AdvanceRecoveryPct,
            payload.VatRatePct,
            payload.PaymentTermsDays,
            payload.StartDate,
            payload.CompletionDate,
            payload.SignedDate,
            sourceEventId,
            createdAt);
    }

    public static CostBudgetRevisionProposal MapVariationApproved(
        Guid id,
        TenantId tenantId,
        Guid budgetId,
        VariationOrderApprovedV1 payload,
        Guid sourceEventId,
        DateTimeOffset createdAt)
    {
        ArgumentNullException.ThrowIfNull(payload);

        return CostBudgetRevisionProposal.Create(
            id,
            tenantId,
            payload.ProjectId,
            budgetId,
            payload.ContractId,
            payload.VariationOrderId,
            payload.VariationNumber,
            payload.VariationType,
            payload.ApprovedAmount,
            payload.Currency,
            payload.TimeImpactDays,
            payload.BoqItemId,
            payload.ApprovedBy,
            payload.ApprovedAt,
            sourceEventId,
            createdAt);
    }

    public static CertifiedRevenueDraft MapCertifiedRevenue(PaymentApplicationCertifiedV1 payload)
    {
        ArgumentNullException.ThrowIfNull(payload);

        // The event groups by work package already; merge any repeats defensively before allocation.
        var lines = (payload.ByWorkPackage ?? [])
            .GroupBy(line => line.WorkPackageId)
            .Select(group => new RevenueLineAllocation(
                group.Key,
                group.Sum(line => line.Amount)))
            .ToList();

        return CertifiedRevenueDraft.Create(
            payload.ProjectId,
            payload.ContractId,
            payload.ApplicationId,
            payload.CertificateId,
            payload.Currency,
            payload.CertifiedGross,
            payload.CertifiedRetention,
            payload.CertifiedAdvanceRecovery,
            payload.CertifiedNet,
            payload.CertifiedVat,
            payload.CertifiedPayable,
            payload.CertifiedDate,
            payload.DueDate,
            lines);
    }
}
