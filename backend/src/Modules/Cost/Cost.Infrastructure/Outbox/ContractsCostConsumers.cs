using Construction.Contracts.Contracts.Events;
using Construction.Cost.Contracts;
using Construction.Cost.Contracts.Periods;
using Construction.Cost.Core.Domain.Budgets;
using Construction.Cost.Core.Domain.Contracts;
using Construction.Cost.Infrastructure.Integration.Acl;
using Construction.Cost.Infrastructure.Persistence;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Construction.Cost.Infrastructure.Outbox;

/// <summary>
/// Consumes <c>contracts.contract.signed.v1</c> and stores the signed contract value that Cost's
/// margin and variance figures start from. Idempotent by event id (processed_events) and by contract
/// (unique tenant + contract).
/// </summary>
internal sealed class ContractSignedCostConsumer(
    IProcessedEventStore eventStore,
    ITenantSetter tenantSetter,
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider)
    : CostContractsConsumerBase<ContractSignedV1>(eventStore, tenantSetter, scopeFactory)
{
    public override string ConsumerName => "cost.contracts_contract_signed";

    protected override async Task HandleContractsEventAsync(
        EventEnvelope<ContractSignedV1> envelope,
        CostDbContext db,
        IServiceProvider services,
        CancellationToken cancellationToken)
    {
        var payload = envelope.Payload;

        var existing = await db.ContractValues.AsNoTracking()
            .AnyAsync(x => x.ContractId == payload.ContractId, cancellationToken)
            .ConfigureAwait(false);

        if (existing)
        {
            return;
        }

        var entity = ContractsEventMapper.MapContractSigned(
            Guid.CreateVersion7(),
            new TenantId(envelope.TenantId),
            payload,
            envelope.EventId,
            timeProvider.GetUtcNow());

        db.ContractValues.Add(entity);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>
/// Consumes <c>contracts.variation.approved.v1</c> and records it as a pending budget revision
/// proposal for the project's current approved budget. It never changes the frozen budget and never
/// posts to the cost ledger. A missing project mapping or current budget fails the delivery with the
/// existing Cost error codes so the outbox retries instead of dropping the variation.
/// </summary>
internal sealed class VariationApprovedCostConsumer(
    IProcessedEventStore eventStore,
    ITenantSetter tenantSetter,
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider)
    : CostContractsConsumerBase<VariationOrderApprovedV1>(eventStore, tenantSetter, scopeFactory)
{
    public override string ConsumerName => "cost.contracts_variation_approved";

    protected override async Task HandleContractsEventAsync(
        EventEnvelope<VariationOrderApprovedV1> envelope,
        CostDbContext db,
        IServiceProvider services,
        CancellationToken cancellationToken)
    {
        var payload = envelope.Payload;

        if (payload.ProjectId == Guid.Empty)
        {
            throw new DomainRuleViolation(CostErrorCodes.BudgetProjectRequired);
        }

        var existing = await db.BudgetRevisionProposals.AsNoTracking()
            .AnyAsync(x => x.VariationOrderId == payload.VariationOrderId, cancellationToken)
            .ConfigureAwait(false);

        if (existing)
        {
            return;
        }

        var budgetId = await db.Budgets.AsNoTracking()
            .Where(b => b.ProjectId == payload.ProjectId
                        && b.IsCurrent
                        && b.Status == BudgetStatus.Approved)
            .Select(b => (Guid?)b.Id)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false)
            ?? throw new DomainRuleViolation(CostErrorCodes.BudgetNotFound);

        var proposal = ContractsEventMapper.MapVariationApproved(
            Guid.CreateVersion7(),
            new TenantId(envelope.TenantId),
            budgetId,
            payload,
            envelope.EventId,
            timeProvider.GetUtcNow());

        db.BudgetRevisionProposals.Add(proposal);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>
/// Consumes <c>contracts.payment_application.certified.v1</c> and records certified gross revenue
/// (with its work-package allocation and the certificate's retention/advance/VAT/net/payable
/// breakdown). Idempotent by event id and by application. A closed period follows the tenant's
/// late-posting policy: roll forward or park the certification as suspended.
/// </summary>
internal sealed class PaymentApplicationCertifiedCostConsumer(
    IProcessedEventStore eventStore,
    ITenantSetter tenantSetter,
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider)
    : CostContractsConsumerBase<PaymentApplicationCertifiedV1>(eventStore, tenantSetter, scopeFactory)
{
    public override string ConsumerName => "cost.contracts_payment_application_certified";

    protected override async Task HandleContractsEventAsync(
        EventEnvelope<PaymentApplicationCertifiedV1> envelope,
        CostDbContext db,
        IServiceProvider services,
        CancellationToken cancellationToken)
    {
        var payload = envelope.Payload;

        var existing = await db.RevenueCertifications.AsNoTracking()
            .AnyAsync(x => x.ApplicationId == payload.ApplicationId, cancellationToken)
            .ConfigureAwait(false);

        if (existing)
        {
            return;
        }

        var draft = ContractsEventMapper.MapCertifiedRevenue(payload);
        var guard = services.GetRequiredService<ICostPeriodGuard>();

        var placement = await RevenuePeriodPlacement.PlaceAsync(
            db,
            guard,
            envelope.TenantId,
            draft.ProjectId,
            draft.CertifiedDate,
            cancellationToken).ConfigureAwait(false);

        var certification = CostRevenueCertification.Create(
            Guid.CreateVersion7(),
            new TenantId(envelope.TenantId),
            draft,
            placement,
            envelope.EventId,
            timeProvider.GetUtcNow());

        db.RevenueCertifications.Add(certification);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
