using Construction.Cash.Core.Application.Ports;
using Construction.Cash.Core.Domain;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Procurement.Contracts.Events;
using Microsoft.Extensions.DependencyInjection;

namespace Construction.Cash.Infrastructure.Integration.Inbound;

/// <summary>
/// CSH-201: Consumes <c>procurement.supplier_invoice.matched.v1</c> (PRC-410) and creates a
/// <see cref="Payable"/> for the outflow side of the cash forecast.
/// Spec 08 §4: the invoice is confirmed payable once matched against a goods receipt — not at
/// registration or posting. Using <c>matched</c> (not <c>posted</c>) aligns with the cost ledger
/// consumer pattern and avoids creating a payable for invoices that may still be disputed.
/// Idempotent via <c>platform.processed_events</c> + <c>uq_payables_tenant_source</c>.
/// </summary>
public sealed class SupplierInvoiceMatchedConsumer(
    IServiceScopeFactory scopeFactory,
    IProcessedEventStore eventStore,
    ITenantSetter tenantSetter,
    IClock clock)
    : IdempotentConsumer<SupplierInvoiceMatchedV1>(eventStore, tenantSetter)
{
    public override string ModuleCode => "cash";

    protected override async Task HandleInTransactionAsync(
        EventEnvelope<SupplierInvoiceMatchedV1> envelope,
        IConsumerTransactionContext context,
        CancellationToken cancellationToken)
    {
        var evt = envelope.Payload;

        await using var scope = scopeFactory.CreateAsyncScope();
        using var scopedTenant = scope.ServiceProvider
            .GetRequiredService<ITenantSetter>()
            .BeginScope(new TenantId(envelope.TenantId));

        var repository = scope.ServiceProvider.GetRequiredService<IPayableRepository>();

        // Skip if a payable already exists for this invoice (idempotency)
        var existing = await repository.FindBySourceAsync(
            envelope.TenantId, evt.SupplierInvoiceId, "supplier_invoice", cancellationToken)
            .ConfigureAwait(false);

        if (existing is not null)
        {
            return;
        }

        // The matched event carries total amount but not a due date.
        // We derive the due date from payment terms: default 30 days from today.
        // A future ticket (CSH-203) can refine this when payment-terms data is available.
        var dueDate = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime.AddDays(30));

        var payable = Payable.Create(
            tenantId: envelope.TenantId,
            projectId: evt.ProjectId,
            sourceType: "supplier_invoice",
            sourceId: evt.SupplierInvoiceId,
            sourceVersion: 1,
            dueDate: dueDate,
            amountBase: evt.TotalAmount,
            currency: evt.Currency,
            createdBy: Guid.Empty,
            clock: clock,
            notes: $"Invoice {evt.InvoiceNumber}");

        await repository.AddAsync(payable, cancellationToken).ConfigureAwait(false);
    }
}
