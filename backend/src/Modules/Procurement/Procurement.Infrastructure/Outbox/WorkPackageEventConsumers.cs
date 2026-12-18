using Construction.Core.Contracts.Events;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Procurement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Construction.Procurement.Infrastructure.Outbox;

/// <summary>
/// PRC-404: keeps the local work-package read table in step with Core after creation.
/// Updates and archive events are ignored when the local row is missing, because the create
/// event remains the only source that can build a complete row.
/// </summary>
internal sealed class WorkPackageUpdatedConsumer(
    IProcessedEventStore eventStore,
    ITenantSetter tenantSetter,
    IServiceScopeFactory scopeFactory)
    : IdempotentConsumer<WorkPackageUpdatedV1>(eventStore, tenantSetter)
{
    public override string ModuleCode => "procurement";

    public override string ConsumerName => "procurement.core_work_package_updated";

    protected override async Task HandleInTransactionAsync(
        EventEnvelope<WorkPackageUpdatedV1> envelope,
        IConsumerTransactionContext context,
        CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ProcurementDbContext>();
        await ProcurementConsumerDbContext.AttachToTransactionAsync(
            db, context, envelope.TenantId, cancellationToken).ConfigureAwait(false);

        var workPackage = await db.WorkPackages.SingleOrDefaultAsync(
            item => item.WorkPackageId == envelope.Payload.WorkPackageId,
            cancellationToken).ConfigureAwait(false);

        if (workPackage is null)
            return;

        workPackage.Apply(envelope.Payload);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}

internal sealed class WorkPackageArchivedConsumer(
    IProcessedEventStore eventStore,
    ITenantSetter tenantSetter,
    IServiceScopeFactory scopeFactory)
    : IdempotentConsumer<WorkPackageArchivedV1>(eventStore, tenantSetter)
{
    public override string ModuleCode => "procurement";

    public override string ConsumerName => "procurement.core_work_package_archived";

    protected override async Task HandleInTransactionAsync(
        EventEnvelope<WorkPackageArchivedV1> envelope,
        IConsumerTransactionContext context,
        CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ProcurementDbContext>();
        await ProcurementConsumerDbContext.AttachToTransactionAsync(
            db, context, envelope.TenantId, cancellationToken).ConfigureAwait(false);

        var workPackage = await db.WorkPackages.SingleOrDefaultAsync(
            item => item.WorkPackageId == envelope.Payload.WorkPackageId,
            cancellationToken).ConfigureAwait(false);

        if (workPackage is null)
            return;

        workPackage.Apply(envelope.Payload);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
