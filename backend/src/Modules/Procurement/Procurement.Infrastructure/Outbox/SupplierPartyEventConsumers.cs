using Construction.Core.Contracts.Events;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Procurement.Core.Domain.Suppliers;
using Construction.Procurement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Construction.Procurement.Infrastructure.Outbox;

internal abstract class SupplierPartyEventConsumer<TEvent>(
    IProcessedEventStore eventStore,
    ITenantSetter tenantSetter,
    IServiceScopeFactory scopeFactory)
    : IdempotentConsumer<TEvent>(eventStore, tenantSetter)
{
    public override string ModuleCode => "procurement";

    protected sealed override async Task HandleInTransactionAsync(
        EventEnvelope<TEvent> envelope,
        IConsumerTransactionContext context,
        CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ProcurementDbContext>();
        await ProcurementConsumerDbContext.AttachToTransactionAsync(
            db, context, envelope.TenantId, cancellationToken).ConfigureAwait(false);

        await ApplyAsync(db, envelope, cancellationToken).ConfigureAwait(false);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    protected abstract Task ApplyAsync(
        ProcurementDbContext db,
        EventEnvelope<TEvent> envelope,
        CancellationToken cancellationToken);

    protected static Task<SupplierProfile?> FindAsync(
        ProcurementDbContext db,
        Guid tenantId,
        Guid partyId,
        CancellationToken cancellationToken) => db.SupplierProfiles.SingleOrDefaultAsync(
            item => item.TenantId == new TenantId(tenantId) && item.PartyId == partyId,
            cancellationToken);
}

internal sealed class SupplierPartyCreatedConsumer(
    IProcessedEventStore eventStore,
    ITenantSetter tenantSetter,
    IServiceScopeFactory scopeFactory)
    : SupplierPartyEventConsumer<PartyCreatedV1>(eventStore, tenantSetter, scopeFactory)
{
    public override string ConsumerName => "procurement.core_party_created";

    protected override async Task ApplyAsync(
        ProcurementDbContext db,
        EventEnvelope<PartyCreatedV1> envelope,
        CancellationToken cancellationToken)
    {
        var party = envelope.Payload;
        if (party.Roles is null || !party.Roles.Contains("supplier", StringComparer.OrdinalIgnoreCase))
            return;

        var profile = await FindAsync(db, envelope.TenantId, party.PartyId, cancellationToken).ConfigureAwait(false);
        if (profile is null)
        {
            db.SupplierProfiles.Add(SupplierProfile.CreateFromCoreParty(
                new TenantId(envelope.TenantId), party.PartyId, party.PartyNo,
                party.NameAr, party.NameEn, party.PartyKind, party.Status));
            return;
        }

        profile.ApplyCorePartyUpdate(party.PartyNo, party.Status);
    }
}

internal sealed class SupplierPartyUpdatedConsumer(
    IProcessedEventStore eventStore,
    ITenantSetter tenantSetter,
    IServiceScopeFactory scopeFactory)
    : SupplierPartyEventConsumer<PartyUpdatedV1>(eventStore, tenantSetter, scopeFactory)
{
    public override string ConsumerName => "procurement.core_party_updated";

    protected override async Task ApplyAsync(
        ProcurementDbContext db,
        EventEnvelope<PartyUpdatedV1> envelope,
        CancellationToken cancellationToken)
    {
        var profile = await FindAsync(db, envelope.TenantId, envelope.Payload.PartyId, cancellationToken)
            .ConfigureAwait(false);
        profile?.ApplyCorePartyUpdate(envelope.Payload.PartyNo, envelope.Payload.Status);
    }
}

internal sealed class SupplierPartyBlockedConsumer(
    IProcessedEventStore eventStore,
    ITenantSetter tenantSetter,
    IServiceScopeFactory scopeFactory)
    : SupplierPartyEventConsumer<PartyBlockedV1>(eventStore, tenantSetter, scopeFactory)
{
    public override string ConsumerName => "procurement.core_party_blocked";

    protected override async Task ApplyAsync(
        ProcurementDbContext db,
        EventEnvelope<PartyBlockedV1> envelope,
        CancellationToken cancellationToken)
    {
        var profile = await FindAsync(db, envelope.TenantId, envelope.Payload.PartyId, cancellationToken)
            .ConfigureAwait(false);
        profile?.ApplyCoreBlock(envelope.Payload.Scope, envelope.Payload.ReasonCode,
            envelope.OccurredAt, envelope.ActorId);
    }
}

internal sealed class SupplierPartyUnblockedConsumer(
    IProcessedEventStore eventStore,
    ITenantSetter tenantSetter,
    IServiceScopeFactory scopeFactory)
    : SupplierPartyEventConsumer<PartyUnblockedV1>(eventStore, tenantSetter, scopeFactory)
{
    public override string ConsumerName => "procurement.core_party_unblocked";

    protected override async Task ApplyAsync(
        ProcurementDbContext db,
        EventEnvelope<PartyUnblockedV1> envelope,
        CancellationToken cancellationToken)
    {
        var profile = await FindAsync(db, envelope.TenantId, envelope.Payload.PartyId, cancellationToken)
            .ConfigureAwait(false);
        profile?.ApplyCoreUnblock("active");
    }
}
