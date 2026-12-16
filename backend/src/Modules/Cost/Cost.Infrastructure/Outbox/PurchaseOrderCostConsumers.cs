using Construction.Cost.Contracts.Ledger;
using Construction.Cost.Core.Application.Ledger;
using Construction.Cost.Infrastructure.Persistence;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Procurement.Contracts.Events;
using Microsoft.Extensions.DependencyInjection;

namespace Construction.Cost.Infrastructure.Outbox;

internal sealed class PurchaseOrderIssuedCostConsumer(
    IProcessedEventStore eventStore,
    ITenantSetter tenantSetter,
    IServiceScopeFactory scopeFactory)
    : CostLedgerConsumerBase<PurchaseOrderIssuedV1>(eventStore, tenantSetter, scopeFactory)
{
    public override string ConsumerName => "cost.po_issued_ledger";

    protected override async Task HandleLedgerAsync(
        EventEnvelope<PurchaseOrderIssuedV1> envelope,
        CostDbContext db,
        ILedgerWriter writer,
        CancellationToken cancellationToken)
    {
        var p = envelope.Payload;
        var drafts = p.Lines
            .Where(line => line.LineAmount != 0m)
            .Select(line => new LedgerEntryDraft(
                p.ProjectId,
                line.WorkPackageId,
                line.CostCodeId,
                CostCategory: null,
                CostMeasure.Committed,
                EntryKind.Commitment,
                line.LineAmount,
                p.Currency,
                p.FxRate,
                VatAmountBase: 0m,
                p.OrderDate,
                SourceType: "purchase_order",
                SourceId: p.PoId,
                SourceLineId: null,
                SourceVersion: p.VersionNo,
                PostingKey: $"purchase_order:{p.PoId:N}:v{p.VersionNo}:line{line.LineNo}:commitment"))
            .ToList();

        if (drafts.Count > 0)
        {
            await writer.PostAsync(drafts, cancellationToken).ConfigureAwait(false);
        }
    }
}

internal sealed class PurchaseOrderChangedCostConsumer(
    IProcessedEventStore eventStore,
    ITenantSetter tenantSetter,
    IServiceScopeFactory scopeFactory,
    IServiceProvider rootProvider)
    : CostLedgerConsumerBase<PurchaseOrderChangedV1>(eventStore, tenantSetter, scopeFactory)
{
    public override string ConsumerName => "cost.po_changed_ledger";

    protected override async Task HandleLedgerAsync(
        EventEnvelope<PurchaseOrderChangedV1> envelope,
        CostDbContext db,
        ILedgerWriter writer,
        CancellationToken cancellationToken)
    {
        var p = envelope.Payload;
        var source = await FindSourceDefaultsAsync(db, "purchase_order", p.PoId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException($"PO '{p.PoId}' has no prior commitment entry for change v{p.VersionNo}.");

        using var currencyScope = rootProvider.CreateScope();
        currencyScope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(new TenantId(envelope.TenantId));
        var baseCurrency = await currencyScope.ServiceProvider
            .GetRequiredService<ITenantBaseCurrency>()
            .GetAsync(cancellationToken)
            .ConfigureAwait(false)
            ?? throw new InvalidOperationException("Tenant base currency is not configured.");

        var postingDate = DateOnly.FromDateTime(envelope.OccurredAt.UtcDateTime);
        var drafts = p.Lines
            .Where(line => line.LineDeltaBaseAmount != 0m)
            .Select(line => new LedgerEntryDraft(
                source.ProjectId,
                line.WorkPackageId,
                line.CostCodeId,
                CostCategory: null,
                CostMeasure.Committed,
                EntryKind.CommitmentChange,
                line.LineDeltaBaseAmount,
                baseCurrency,
                FxRate: 1m,
                VatAmountBase: 0m,
                postingDate,
                SourceType: "purchase_order",
                SourceId: p.PoId,
                SourceLineId: null,
                SourceVersion: p.VersionNo,
                PostingKey: $"purchase_order:{p.PoId:N}:v{p.VersionNo}:line{line.LineNo}:commitment_change",
                Reason: p.ChangeReason))
            .ToList();

        if (drafts.Count > 0)
        {
            await writer.PostAsync(drafts, cancellationToken).ConfigureAwait(false);
        }
    }
}

internal sealed class PurchaseOrderCancelledCostConsumer(
    IProcessedEventStore eventStore,
    ITenantSetter tenantSetter,
    IServiceScopeFactory scopeFactory,
    IServiceProvider rootProvider)
    : CostLedgerConsumerBase<PurchaseOrderCancelledV1>(eventStore, tenantSetter, scopeFactory)
{
    public override string ConsumerName => "cost.po_cancelled_ledger";

    protected override async Task HandleLedgerAsync(
        EventEnvelope<PurchaseOrderCancelledV1> envelope,
        CostDbContext db,
        ILedgerWriter writer,
        CancellationToken cancellationToken)
    {
        var p = envelope.Payload;
        var source = await FindSourceDefaultsAsync(db, "purchase_order", p.PoId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException($"PO '{p.PoId}' has no prior commitment entry for cancellation.");

        using var currencyScope = rootProvider.CreateScope();
        currencyScope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(new TenantId(envelope.TenantId));
        var baseCurrency = await currencyScope.ServiceProvider
            .GetRequiredService<ITenantBaseCurrency>()
            .GetAsync(cancellationToken)
            .ConfigureAwait(false)
            ?? throw new InvalidOperationException("Tenant base currency is not configured.");

        var postingDate = DateOnly.FromDateTime(envelope.OccurredAt.UtcDateTime);
        var drafts = p.Lines
            .Where(line => line.ReleasedBaseAmount != 0m)
            .Select(line => new LedgerEntryDraft(
                source.ProjectId,
                line.WorkPackageId,
                line.CostCodeId,
                CostCategory: null,
                CostMeasure.Committed,
                EntryKind.CommitmentRelease,
                -Math.Abs(line.ReleasedBaseAmount),
                baseCurrency,
                FxRate: 1m,
                VatAmountBase: 0m,
                postingDate,
                SourceType: "purchase_order",
                SourceId: p.PoId,
                SourceLineId: null,
                SourceVersion: p.VersionNo,
                PostingKey: $"purchase_order:{p.PoId:N}:v{p.VersionNo}:line{line.LineNo}:commitment_release",
                Reason: p.Reason))
            .ToList();

        if (drafts.Count > 0)
        {
            await writer.PostAsync(drafts, cancellationToken).ConfigureAwait(false);
        }
    }
}
