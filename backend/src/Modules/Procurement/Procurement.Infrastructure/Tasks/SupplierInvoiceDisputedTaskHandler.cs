using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Platform.Contracts.Tasks;
using Construction.Procurement.Contracts.Events;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Construction.Procurement.Infrastructure.Tasks;

/// <summary>
/// A disputed supplier invoice needs review. The task goes to the active procurement officer
/// on the project, then to finance, or to the project manager when no specialist is assigned.
/// </summary>
public sealed class SupplierInvoiceDisputedTaskHandler(
    IServiceScopeFactory scopeFactory,
    ITenantSetter tenantSetter,
    ILogger<SupplierInvoiceDisputedTaskHandler> logger) : IEventHandler<SupplierInvoiceDisputedV1>
{
    public string ModuleCode => "procurement";

    public async Task HandleAsync(
        EventEnvelope<SupplierInvoiceDisputedV1> envelope,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        var payload = envelope.Payload;
        if (payload is null || envelope.TenantId == Guid.Empty || payload.ProjectId == Guid.Empty)
        {
            logger.LogWarning("Skipping supplier invoice dispute task without tenant or project for event {EventId}.", envelope.EventId);
            return;
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        using var tenantScope = tenantSetter.BeginScope(TenantId.From(envelope.TenantId));
        var tasks = scope.ServiceProvider.GetService<ISystemTaskGateway>();
        if (tasks is null)
        {
            return;
        }

        await tasks.EnsureSystemTaskAsync(new SystemTaskRequest(
            envelope.TenantId,
            payload.ProjectId,
            $"supplier_invoice.disputed:{payload.SupplierInvoiceId}",
            "review",
            $"Resolve disputed supplier invoice {payload.SupplierInvoiceNumber}",
            "procurement.supplier_invoice",
            payload.SupplierInvoiceId,
            ["procurement_officer", "finance_controller", "project_manager"],
            envelope.ActorId ?? Guid.Empty,
            SourceNumber: payload.InvoiceNumber ?? payload.SupplierInvoiceNumber,
            SourceTitle: $"Disputed supplier invoice {payload.SupplierInvoiceNumber}",
            Link: $"/procurement/supplier-invoices/{payload.SupplierInvoiceId}",
            Priority: "high",
            Description: payload.Reason), cancellationToken)
            .ConfigureAwait(false);
    }
}