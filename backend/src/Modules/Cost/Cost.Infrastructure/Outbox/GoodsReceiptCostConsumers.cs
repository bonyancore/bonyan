using Construction.Cost.Contracts.Ledger;
using Construction.Cost.Core.Application.Ledger;
using Construction.Cost.Infrastructure.Persistence;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Procurement.Contracts.Events;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Construction.Cost.Infrastructure.Outbox;

internal sealed class GoodsReceiptPostedCostConsumer(
    IProcessedEventStore eventStore,
    ITenantSetter tenantSetter,
    IServiceScopeFactory scopeFactory,
    IServiceProvider rootProvider)
    : CostLedgerConsumerBase<GoodsReceiptPostedV1>(eventStore, tenantSetter, scopeFactory)
{
    public override string ConsumerName => "cost.grn_posted_ledger";

    protected override async Task HandleLedgerAsync(
        EventEnvelope<GoodsReceiptPostedV1> envelope,
        CostDbContext db,
        ILedgerWriter writer,
        CancellationToken cancellationToken)
    {
        var p = envelope.Payload;
        var poInfo = await FindSourceDefaultsAsync(db, "purchase_order", p.PurchaseOrderId, cancellationToken)
            .ConfigureAwait(false);

        string currency;
        decimal fxRate;
        if (poInfo is not null)
        {
            currency = poInfo.Value.Currency;
            fxRate = poInfo.Value.FxRate;
        }
        else
        {
            using var currencyScope = rootProvider.CreateScope();
            currencyScope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(new TenantId(envelope.TenantId));
            currency = await currencyScope.ServiceProvider
                .GetRequiredService<ITenantBaseCurrency>()
                .GetAsync(cancellationToken)
                .ConfigureAwait(false)
                ?? throw new InvalidOperationException("Tenant base currency is not configured.");
            fxRate = 1m;
        }

        var groupId = Guid.CreateVersion7();
        var drafts = new List<LedgerEntryDraft>(p.Lines.Count * 2);

        foreach (var line in p.Lines.Where(l => l.AcceptedAmount > 0m))
        {
            drafts.Add(new LedgerEntryDraft(
                p.ProjectId,
                poInfo?.WorkPackageId,
                poInfo?.CostCodeId,
                CostCategory: null,
                CostMeasure.Accrued,
                EntryKind.Accrual,
                line.AcceptedAmount,
                currency,
                fxRate,
                VatAmountBase: 0m,
                p.ReceiptDate,
                SourceType: "goods_receipt",
                SourceId: p.GoodsReceiptId,
                SourceLineId: line.PurchaseOrderLineId,
                SourceVersion: 1,
                PostingKey: $"goods_receipt:{p.GoodsReceiptId:N}:line{line.LineNo}:accrual",
                GroupId: groupId));

            drafts.Add(new LedgerEntryDraft(
                p.ProjectId,
                poInfo?.WorkPackageId,
                poInfo?.CostCodeId,
                CostCategory: null,
                CostMeasure.Committed,
                EntryKind.CommitmentConsumed,
                -line.AcceptedAmount,
                currency,
                fxRate,
                VatAmountBase: 0m,
                p.ReceiptDate,
                SourceType: "goods_receipt",
                SourceId: p.GoodsReceiptId,
                SourceLineId: line.PurchaseOrderLineId,
                SourceVersion: 1,
                PostingKey: $"goods_receipt:{p.GoodsReceiptId:N}:line{line.LineNo}:commitment_consumed",
                GroupId: groupId));
        }

        if (drafts.Count > 0)
        {
            await writer.PostAsync(drafts, cancellationToken).ConfigureAwait(false);
        }
    }
}

internal sealed class GoodsReceiptReversedCostConsumer(
    IProcessedEventStore eventStore,
    ITenantSetter tenantSetter,
    IServiceScopeFactory scopeFactory)
    : CostLedgerConsumerBase<GoodsReceiptReversedV1>(eventStore, tenantSetter, scopeFactory)
{
    public override string ConsumerName => "cost.grn_reversed_ledger";

    protected override async Task HandleLedgerAsync(
        EventEnvelope<GoodsReceiptReversedV1> envelope,
        CostDbContext db,
        ILedgerWriter writer,
        CancellationToken cancellationToken)
    {
        var p = envelope.Payload;
        var originals = await db.Entries
            .AsNoTracking()
            .Where(e => e.SourceType == "goods_receipt" && e.SourceId == p.GoodsReceiptId && e.ReversesEntryId == null)
            .Select(e => e.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        PaymentExecutedCostConsumer.EnsureOriginalsExist(originals, "goods_receipt", p.GoodsReceiptId);

        foreach (var entryId in originals)
        {
            var alreadyReversed = await db.Entries
                .AsNoTracking()
                .AnyAsync(e => e.ReversesEntryId == entryId, cancellationToken)
                .ConfigureAwait(false);

            if (!alreadyReversed)
            {
                await writer.ReverseAsync(
                    entryId,
                    p.Reason,
                    $"goods_receipt:{p.GoodsReceiptId:N}:reversal:{entryId:N}",
                    cancellationToken).ConfigureAwait(false);
            }
        }
    }
}
