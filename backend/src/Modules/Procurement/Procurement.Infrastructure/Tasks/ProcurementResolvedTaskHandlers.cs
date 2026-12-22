using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Platform.Contracts.Tasks;
using Construction.Procurement.Contracts;
using Construction.Procurement.Contracts.Events;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Construction.Procurement.Infrastructure.Tasks;

/// <summary>A cancelled purchase request resolves the sourcing task created when it was approved.</summary>
public sealed class PurchaseRequestCancelledTaskHandler(
    IServiceScopeFactory scopeFactory,
    ITenantSetter tenantSetter,
    ILogger<PurchaseRequestCancelledTaskHandler> logger) : IEventHandler<PurchaseRequestCancelledV1>
{
    public string ModuleCode => "procurement";

    public async Task HandleAsync(
        EventEnvelope<PurchaseRequestCancelledV1> envelope,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        var payload = envelope.Payload;
        if (payload is null || envelope.TenantId == Guid.Empty || payload.RequestId == Guid.Empty)
        {
            logger.LogWarning("Skipping purchase request cancellation task sync for event {EventId}.", envelope.EventId);
            return;
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        using var tenantScope = tenantSetter.BeginScope(TenantId.From(envelope.TenantId));
        var tasks = scope.ServiceProvider.GetService<ISystemTaskGateway>();
        if (tasks is null)
        {
            return;
        }

        await tasks.ResolveSystemTaskAsync(
            envelope.TenantId,
            $"purchase_request.approved:{payload.RequestId}",
            "Purchase request cancelled.",
            envelope.ActorId,
            cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>When a disputed invoice leaves dispute status (for example after resolution), its task resolves.</summary>
public sealed class SupplierInvoiceDisputeResolvedTaskHandler(
    IServiceScopeFactory scopeFactory,
    ITenantSetter tenantSetter,
    ILogger<SupplierInvoiceDisputeResolvedTaskHandler> logger) : IEventHandler<SupplierInvoiceMatchedV1>
{
    public string ModuleCode => "procurement";

    public async Task HandleAsync(
        EventEnvelope<SupplierInvoiceMatchedV1> envelope,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        var payload = envelope.Payload;
        if (payload is null || envelope.TenantId == Guid.Empty || payload.SupplierInvoiceId == Guid.Empty)
        {
            logger.LogWarning("Skipping supplier invoice dispute task sync for event {EventId}.", envelope.EventId);
            return;
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        using var tenantScope = tenantSetter.BeginScope(TenantId.From(envelope.TenantId));
        var tasks = scope.ServiceProvider.GetService<ISystemTaskGateway>();
        if (tasks is null)
        {
            return;
        }

        await tasks.ResolveSystemTaskAsync(
            envelope.TenantId,
            $"supplier_invoice.disputed:{payload.SupplierInvoiceId}",
            $"Supplier invoice is no longer disputed ({payload.Status}).",
            envelope.ActorId,
            cancellationToken).ConfigureAwait(false);
    }
}
