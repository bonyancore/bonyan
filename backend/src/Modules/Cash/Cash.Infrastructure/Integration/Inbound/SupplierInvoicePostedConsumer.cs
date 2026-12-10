using Construction.Cash.Contracts;
using Construction.Cash.Core.Application.Ports;
using Construction.Cash.Core.Domain;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Procurement.Contracts.Events;

namespace Construction.Cash.Infrastructure.Integration.Inbound;

/// <summary>
/// CSH-201: Consumes <c>procurement.supplier_invoice.posted.v1</c> (PRC-410) and creates a
/// <see cref="Payable"/> for the outflow side of the cash forecast.
/// Idempotent via <c>platform.processed_events</c> (uq_receivables_tenant_source guards duplicates).
/// </summary>
public sealed class SupplierInvoicePostedConsumer(
    IPayableRepository repository,
    IProcessedEventStore eventStore,
    ITenantSetter tenantSetter,
    IClock clock)
    : IdempotentConsumer<SupplierInvoicePostedV1>(eventStore, tenantSetter)
{
    public override string ModuleCode => "cash";

    protected override async Task HandleInTransactionAsync(
        EventEnvelope<SupplierInvoicePostedV1> envelope,
        IConsumerTransactionContext context,
        CancellationToken cancellationToken)
    {
        var evt = envelope.Payload;

        // Idempotency guard: skip if we already created a payable for this invoice
        var existing = await repository.FindBySourceAsync(
            envelope.TenantId, evt.SupplierInvoiceId, "supplier_invoice", cancellationToken);

        if (existing is not null)
        {
            return; // already processed — ON CONFLICT handled by uq_payables_tenant_source
        }

        var payable = Payable.Create(
            tenantId: envelope.TenantId,
            projectId: evt.ProjectId,
            sourceType: "supplier_invoice",
            sourceId: evt.SupplierInvoiceId,
            sourceVersion: 1,
            dueDate: evt.DueDate,
            amountBase: evt.TotalAmount,
            currency: evt.Currency,
            createdBy: Guid.Empty, // system-created from event
            clock: clock,
            paymentTerms: null,
            notes: $"Invoice {evt.InvoiceNumber}");

        await repository.AddAsync(payable, cancellationToken);
    }
}
