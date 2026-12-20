using Construction.Cost.Contracts.Ledger;
using Construction.Cost.Core.Application.Ledger;
using Construction.Cost.Infrastructure.Persistence;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Procurement.Contracts.Events;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Construction.Cost.Infrastructure.Outbox;

/// <summary>
/// Consumes <c>procurement.return_note.posted.v1</c> and reduces the accrued cost of the returned
/// goods while restoring the consumed commitment (PRC-409).
/// </summary>
internal sealed class ReturnNotePostedCostConsumer(
    IProcessedEventStore eventStore,
    ITenantSetter tenantSetter,
    IServiceScopeFactory scopeFactory,
    IServiceProvider rootProvider)
    : CostLedgerConsumerBase<ReturnNotePostedV1>(eventStore, tenantSetter, scopeFactory)
{
    public override string ConsumerName => "cost.return_note_posted_ledger";

    protected override async Task HandleLedgerAsync(
        EventEnvelope<ReturnNotePostedV1> envelope,
        CostDbContext db,
        ILedgerWriter writer,
        CancellationToken cancellationToken)
    {
        var p = envelope.Payload;
        var poInfo = await FindSourceDefaultsAsync(db, "purchase_order", p.PurchaseOrderId, cancellationToken)
            .ConfigureAwait(false);
        var receiptInfo = await FindSourceDefaultsAsync(db, "goods_receipt", p.GoodsReceiptId, cancellationToken)
            .ConfigureAwait(false);
        var source = poInfo ?? receiptInfo;

        string currency;
        decimal fxRate;
        if (source is not null)
        {
            currency = source.Value.Currency;
            fxRate = source.Value.FxRate;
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
        foreach (var line in p.Lines.Where(item => item.Amount > 0m))
        {
            drafts.Add(new LedgerEntryDraft(
                p.ProjectId,
                source?.WorkPackageId,
                source?.CostCodeId,
                CostCategory: null,
                CostMeasure.Accrued,
                EntryKind.BackCharge,
                -line.Amount,
                currency,
                fxRate,
                VatAmountBase: 0m,
                p.ReturnDate,
                SourceType: "return_note",
                SourceId: p.ReturnNoteId,
                SourceLineId: line.PurchaseOrderLineId,
                SourceVersion: 1,
                PostingKey: $"return_note:{p.ReturnNoteId:N}:line{line.LineNo}:accrual_recovery",
                GroupId: groupId));

            drafts.Add(new LedgerEntryDraft(
                p.ProjectId,
                source?.WorkPackageId,
                source?.CostCodeId,
                CostCategory: null,
                CostMeasure.Committed,
                EntryKind.CommitmentChange,
                line.Amount,
                currency,
                fxRate,
                VatAmountBase: 0m,
                p.ReturnDate,
                SourceType: "return_note",
                SourceId: p.ReturnNoteId,
                SourceLineId: line.PurchaseOrderLineId,
                SourceVersion: 1,
                PostingKey: $"return_note:{p.ReturnNoteId:N}:line{line.LineNo}:commitment_restore",
                GroupId: groupId));
        }

        if (drafts.Count > 0)
        {
            await writer.PostAsync(drafts, cancellationToken).ConfigureAwait(false);
        }
    }
}

/// <summary>Consumes <c>procurement.return_note.cancelled.v1</c> and reverses the return's ledger entries.</summary>
internal sealed class ReturnNoteCancelledCostConsumer(
    IProcessedEventStore eventStore,
    ITenantSetter tenantSetter,
    IServiceScopeFactory scopeFactory)
    : CostLedgerConsumerBase<ReturnNoteCancelledV1>(eventStore, tenantSetter, scopeFactory)
{
    public override string ConsumerName => "cost.return_note_cancelled_ledger";

    protected override async Task HandleLedgerAsync(
        EventEnvelope<ReturnNoteCancelledV1> envelope,
        CostDbContext db,
        ILedgerWriter writer,
        CancellationToken cancellationToken)
    {
        var p = envelope.Payload;
        var originals = await db.Entries
            .AsNoTracking()
            .Where(entry => entry.SourceType == "return_note" && entry.SourceId == p.ReturnNoteId && entry.ReversesEntryId == null)
            .Select(entry => entry.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        if (originals.Count == 0)
            return;

        foreach (var entryId in originals)
        {
            var alreadyReversed = await db.Entries
                .AsNoTracking()
                .AnyAsync(entry => entry.ReversesEntryId == entryId, cancellationToken)
                .ConfigureAwait(false);
            if (!alreadyReversed)
            {
                await writer.ReverseAsync(
                    entryId,
                    p.Reason,
                    $"return_note:{p.ReturnNoteId:N}:reversal:{entryId:N}",
                    cancellationToken).ConfigureAwait(false);
            }
        }
    }
}
