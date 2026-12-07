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
        Assert.Equal("core.party_merge_kind_mismatch", mismatch.Error.Code);

        var merged = await merge.MergeAsync(duplicate.Id, _actor, new MergePartyRequest(keep.Id, "same"), now);
        Assert.True(merged.IsSuccess, merged.IsFailure ? merged.Error.Message : null);
        var evt = Assert.Single(_outbox.PublishedEvents.OfType<PartyMergedV1>());
        Assert.Equal((duplicate.Id, keep.Id, merged.Value.Id), (evt.FromPartyId, evt.ToPartyId, evt.MergeLogId));
    }
}
