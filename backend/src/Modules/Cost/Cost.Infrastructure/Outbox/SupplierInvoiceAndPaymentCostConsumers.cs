using Construction.Cost.Contracts.Ledger;
using Construction.Cost.Infrastructure.Persistence;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Procurement.Contracts.Events;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Construction.Cost.Infrastructure.Outbox;

internal sealed class SupplierInvoiceMatchedCostConsumer(
    IProcessedEventStore eventStore,
    ITenantSetter tenantSetter,
    IServiceScopeFactory scopeFactory)
    : CostLedgerConsumerBase<SupplierInvoiceMatchedV1>(eventStore, tenantSetter, scopeFactory)
{
    public override string ConsumerName => "cost.supplier_invoice_matched_ledger";

    protected override async Task HandleLedgerAsync(
        EventEnvelope<SupplierInvoiceMatchedV1> envelope,
        CostDbContext db,
        ILedgerWriter writer,
        CancellationToken cancellationToken)
    {
        var p = envelope.Payload;
        var poInfo = await FindSourceDefaultsAsync(db, "purchase_order", p.PurchaseOrderId, cancellationToken)
            .ConfigureAwait(false);
        var fxRate = poInfo?.FxRate ?? 1m;
        var postingDate = DateOnly.FromDateTime(envelope.OccurredAt.UtcDateTime);
        var drafts = new List<LedgerEntryDraft>(p.Lines.Count * 2);

        foreach (var line in p.Lines)
        {
            var invoicedExVat = line.AccruedAmountMatched + line.AmountVariance;
            if (invoicedExVat > 0m)
            {
                drafts.Add(new LedgerEntryDraft(
                    p.ProjectId,
                    WorkPackageId: null,
                    CostCodeId: null,
                    CostCategory: null,
                    CostMeasure.Invoiced,
                    EntryKind.Invoice,
                    invoicedExVat,
                    p.Currency,
                    fxRate,
                    VatAmountBase: 0m,
                    postingDate,
                    SourceType: "supplier_invoice",
                    SourceId: p.SupplierInvoiceId,
                    SourceLineId: line.PurchaseOrderLineId,
                    SourceVersion: 1,
                    PostingKey: $"supplier_invoice:{p.SupplierInvoiceId:N}:line{line.PurchaseOrderLineId:N}:invoice"));
            }

            if (line.AmountVariance != 0m)
            {
                drafts.Add(new LedgerEntryDraft(
                    p.ProjectId,
                    WorkPackageId: null,
                    CostCodeId: null,
                    CostCategory: null,
                    CostMeasure.Accrued,
                    EntryKind.AccrualTrueUp,
                    line.AmountVariance,
                    p.Currency,
                    fxRate,
                    VatAmountBase: 0m,
                    postingDate,
                    SourceType: "supplier_invoice",
                    SourceId: p.SupplierInvoiceId,
                    SourceLineId: line.PurchaseOrderLineId,
                    SourceVersion: 1,
                    PostingKey: $"supplier_invoice:{p.SupplierInvoiceId:N}:line{line.PurchaseOrderLineId:N}:accrual_trueup"));
            }
        }

        if (drafts.Count > 0)
        {
            await writer.PostAsync(drafts, cancellationToken).ConfigureAwait(false);
        }
    }
}

internal sealed class PaymentExecutedCostConsumer(
    IProcessedEventStore eventStore,
    ITenantSetter tenantSetter,
    IServiceScopeFactory scopeFactory)
    : CostLedgerConsumerBase<PaymentExecutedV1>(eventStore, tenantSetter, scopeFactory)
{
    public override string ConsumerName => "cost.payment_executed_ledger";

    protected override async Task HandleLedgerAsync(
        EventEnvelope<PaymentExecutedV1> envelope,
        CostDbContext db,
        ILedgerWriter writer,
        CancellationToken cancellationToken)
    {
        var p = envelope.Payload;
        if (p.Reversal)
        {
            var originals = await db.Entries
                .AsNoTracking()
                .Where(e => e.SourceType == "payment" && e.SourceId == p.PaymentId && e.ReversesEntryId == null)
                .Select(e => e.Id)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);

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
                        $"Payment reversal {p.PaymentNumber}",
                        $"payment:{p.PaymentId:N}:reversal:{entryId:N}",
                        cancellationToken).ConfigureAwait(false);
                }
            }
            return;
        }

        var drafts = p.Allocations
            .Where(a => a.PaidExVatAmount > 0m)
            .Select(a => new LedgerEntryDraft(
                a.ProjectId,
                a.WorkPackageId,
                CostCodeId: null,
                CostCategory: null,
                CostMeasure.Paid,
                EntryKind.Payment,
                a.PaidExVatAmount,
                p.Currency,
                FxRate: null,
                VatAmountBase: 0m,
                p.ExecutedDate,
                SourceType: "payment",
                SourceId: p.PaymentId,
                SourceLineId: a.InvoiceId,
                SourceVersion: 1,
                PostingKey: $"payment:{p.PaymentId:N}:inv{a.InvoiceId:N}:payment"))
            .ToList();

        if (drafts.Count > 0)
        {
            await writer.PostAsync(drafts, cancellationToken).ConfigureAwait(false);
        }
    }
}
