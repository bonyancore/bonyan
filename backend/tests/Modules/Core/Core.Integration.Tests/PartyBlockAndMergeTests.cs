using Construction.Core.Contracts;
using Construction.Core.Contracts.Dtos;
using Construction.Core.Contracts.Events;
using Construction.Core.Core.Domain.Parties;
using Construction.Core.Infrastructure.Adapters;
using Construction.Core.Infrastructure.Application;
using Construction.Core.Infrastructure.Persistence;
using Construction.Core.Integration.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace Construction.Core.Integration.Tests;

[Trait("Category", "Integration")]
public sealed class PartyBlockAndMergeTests(CorePostgresFixture fixture)
    : IClassFixture<CorePostgresFixture>
{
    private readonly TestTenantContext _tenant = new();
    private readonly TestOutbox _outbox = new();
    private readonly Guid _actor = Guid.NewGuid();

    private CoreDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<CoreDbContext>()
            .UseNpgsql(
                fixture.AdminConnectionString,
                n => n.MigrationsHistoryTable("__ef_migrations_history", CoreDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .Options;

        return new CoreDbContext(options, _tenant);
    }

    private PartyService Parties(CoreDbContext db) =>
        new(db, new TestCorePlatformGateway(), _outbox, _tenant, duplicates: null!, requiresReview: false);

    private async Task<Party> AddParty(CoreDbContext db)
    {
        var party = TestParties.New(_tenant.Current);
        db.Parties.Add(party);
        await db.SaveChangesAsync();
        return party;
    }

    [DockerFact]
    public async Task RequestBlock_Block_And_Unblock_AreRecordedInAnAppendOnlyHistory()
    {
        await using var db = CreateDbContext();
        var party = await AddParty(db);
        var directory = new PartyDirectoryAdapter(db);

        var requested = await Parties(db).RequestBlockAsync(
            party.Id, _actor, new RequestPartyBlockRequest("Late deliveries"));
        Assert.True(requested.IsSuccess);
        Assert.Equal("active", (await Parties(db).GetAsync(party.Id)).Value.Status);

        var blocked = await Parties(db).BlockAsync(
            party.Id, _actor, new BlockPartyRequest("new_orders", "poor_performance", "Late again"),
            DateTimeOffset.UtcNow);
        Assert.True(blocked.IsSuccess);
        Assert.True(await directory.IsBlockedAsync(party.Id, "new_orders"));
        Assert.False(await directory.IsBlockedAsync(party.Id, "all"));

        Assert.True((await Parties(db).UnblockAsync(party.Id, _actor, new UnblockPartyRequest("Resolved"))).IsSuccess);
        Assert.False(await directory.IsBlockedAsync(party.Id, "new_orders"));
        Assert.Single(_outbox.PublishedEvents.OfType<PartyUnblockedV1>());

        var history = (await Parties(db).ListBlockHistoryAsync(party.Id)).Value;
        Assert.Equal(["unblock", "block", "request_block"], history.Select(h => h.Action));

        await Assert.ThrowsAsync<PostgresException>(() =>
            db.Database.ExecuteSqlInterpolatedAsync(
                $"DELETE FROM core.party_block_history WHERE party_id = {party.Id}"));
    }

    [DockerFact]
    public async Task Merge_NeedsTheSameKind_PublishesTheEvent_AndCanBeUndoneFor90Days()
    {
        await using var db = CreateDbContext();
        var keep = await AddParty(db);
        var duplicate = await AddParty(db);
        var person = Party.Create(
            Guid.CreateVersion7(), _tenant.Current, $"PTY-{Guid.NewGuid():N}"[..16], PartyKind.IndividualBusiness,
            normalizedName: "someone", countryCode: "EG", requiresReview: false, nameEn: "Someone");
        db.Parties.Add(person);
        await db.SaveChangesAsync();
        var merge = new PartyMergeService(db, _tenant, TimeSpan.FromDays(90), _outbox);
        var now = DateTimeOffset.UtcNow;

        var mismatch = await merge.MergeAsync(person.Id, _actor, new MergePartyRequest(keep.Id, "same"), now);
        Assert.Equal(CoreErrorCodes.PartyMergeInvalid, mismatch.Error.Code);

        var merged = await merge.MergeAsync(duplicate.Id, _actor, new MergePartyRequest(keep.Id, "same"), now);
        Assert.True(merged.IsSuccess, merged.IsFailure ? merged.Error.Message : null);
        var evt = Assert.Single(_outbox.PublishedEvents.OfType<PartyMergedV1>());
        Assert.Equal((duplicate.Id, keep.Id, merged.Value.Id), (evt.FromPartyId, evt.ToPartyId, evt.MergeLogId));
    }

    [DockerFact]
    public async Task Merge_MovesRolesContactsAndIdentifiers_AndUndoPutsThemBack()
    {
        await using var db = CreateDbContext();
        var keep = await AddParty(db);
        var duplicate = await AddParty(db);
        var tenantId = _tenant.Current;
        var role = PartyRole.Create(Guid.CreateVersion7(), tenantId, duplicate.Id, PartyRoleType.Supplier, true);
        var contact = PartyContact.Create(
            Guid.CreateVersion7(), tenantId, duplicate.Id, "Mona", ContactType.Commercial, true, email: "m@x.test");
        var identifier = PartyIdentifier.Create(
            Guid.CreateVersion7(), tenantId, duplicate.Id, IdentifierType.Other, "A-1", Guid.NewGuid().ToString("N"));
        var account = PartyBankAccount.Create(
            Guid.CreateVersion7(), tenantId, duplicate.Id, "NBE", "Duplicate Co", "EGP",
            accountNo: "x", accountNoHash: Guid.NewGuid().ToString("N"), isPrimary: true);
        account.Verify(_actor, DateTimeOffset.UtcNow, VerificationMethod.CallBack, null);
        var sharedCategory = Guid.CreateVersion7();
        var scope = PartyScope.Create(tenantId, duplicate.Id, null, Guid.CreateVersion7());
        var duplicateScope = PartyScope.Create(tenantId, duplicate.Id, null, sharedCategory);
        db.AddRange(role, contact, identifier, account, scope, duplicateScope,
            PartyScope.Create(tenantId, keep.Id, null, sharedCategory));
        await db.SaveChangesAsync();

        var merge = new PartyMergeService(db, _tenant, TimeSpan.FromDays(90), _outbox);
        var now = DateTimeOffset.UtcNow;
        var merged = await merge.MergeAsync(duplicate.Id, _actor, new MergePartyRequest(keep.Id, "same"), now);
        Assert.True(merged.IsSuccess, merged.IsFailure ? merged.Error.Message : null);
        db.ChangeTracker.Clear();
        Assert.Equal(keep.Id, (await db.PartyRoles.SingleAsync(r => r.Id == role.Id)).PartyId);
        Assert.Equal(keep.Id, (await db.PartyContacts.SingleAsync(c => c.Id == contact.Id)).PartyId);
        Assert.Equal(keep.Id, (await db.PartyIdentifiers.SingleAsync(i => i.Id == identifier.Id)).PartyId);
        Assert.Equal(keep.Id, (await db.PartyBankAccounts.SingleAsync(a => a.Id == account.Id)).PartyId);
        Assert.Equal(keep.Id, (await db.PartyScopes.SingleAsync(s => s.Id == scope.Id)).PartyId);
        Assert.Equal(duplicate.Id, (await db.PartyScopes.SingleAsync(s => s.Id == duplicateScope.Id)).PartyId);
        Assert.Equal(2, await db.PartyScopes.CountAsync(s => s.PartyId == keep.Id));
        db.ChangeTracker.Clear();

        var late = await merge.UndoAsync(merged.Value.Id, _actor, new UndoMergeRequest("wrong"), now.AddDays(91));
        Assert.Equal("core.merge_undo_expired", late.Error.Code);

        var undone = await merge.UndoAsync(merged.Value.Id, _actor, new UndoMergeRequest("wrong"), now.AddDays(1));
        Assert.True(undone.IsSuccess, undone.IsFailure ? undone.Error.Message : null);
        db.ChangeTracker.Clear();
        var restored = await db.Parties.SingleAsync(p => p.Id == duplicate.Id);
        Assert.Equal(PartyStatus.Active, restored.Status);
        Assert.Null(restored.MergedIntoId);
        Assert.Equal(duplicate.Id, (await db.PartyRoles.SingleAsync(r => r.Id == role.Id)).PartyId);
        var back = await db.PartyContacts.SingleAsync(c => c.Id == contact.Id);
        Assert.Equal((duplicate.Id, true, true), (back.PartyId, back.IsPrimary, back.IsActive));
        Assert.Equal(duplicate.Id, (await db.PartyIdentifiers.SingleAsync(i => i.Id == identifier.Id)).PartyId);

        var restoredAccount = await db.PartyBankAccounts.SingleAsync(a => a.Id == account.Id);
        Assert.Equal((duplicate.Id, true), (restoredAccount.PartyId, restoredAccount.IsPrimary));

        Assert.Equal(2, await db.PartyScopes.CountAsync(s => s.PartyId == duplicate.Id));
        Assert.Equal(1, await db.PartyScopes.CountAsync(s => s.PartyId == keep.Id));

        var again = await merge.UndoAsync(merged.Value.Id, _actor, new UndoMergeRequest("wrong"), now.AddDays(2));
        Assert.Equal("core.merge_undo_unavailable", again.Error.Code);
    }
}
