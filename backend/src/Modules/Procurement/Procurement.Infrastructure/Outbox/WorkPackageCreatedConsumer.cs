using Construction.Core.Contracts.Events;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Procurement.Infrastructure.Persistence;
using Construction.Procurement.Infrastructure.ReadModels;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Construction.Procurement.Infrastructure.Outbox;

internal sealed class WorkPackageCreatedConsumer(
    IProcessedEventStore eventStore,
    ITenantSetter tenantSetter,
    IServiceScopeFactory scopeFactory)
    : IdempotentConsumer<WorkPackageCreatedV1>(eventStore, tenantSetter)
{
    public override string ModuleCode => "procurement";

    public override string ConsumerName => "procurement.core_work_package_created";

    protected override async Task HandleInTransactionAsync(
        EventEnvelope<WorkPackageCreatedV1> envelope,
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
        {
            db.WorkPackages.Add(WorkPackageReadModel.FromCreatedEvent(
                new TenantId(envelope.TenantId), envelope.Payload));
        }
        else
        {
            workPackage.Apply(envelope.Payload);
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
