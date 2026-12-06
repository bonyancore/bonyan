using Construction.Core.Contracts.Dtos;
using Construction.Core.Contracts.Queries;
using Construction.Core.Core.Application.Ports;
using Construction.Core.Core.Domain.Parties;
using Construction.Core.Infrastructure;
using Construction.Core.Infrastructure.Persistence;
using Construction.Kernel.Tenancy;
using Construction.Kernel.Users;
using Construction.Persistence.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace Construction.Core.Integration.Tests.Persistence;

/// <summary>
/// Persistence-level coverage for COR-107-A that the plan's §21 calls for and that the HTTP tests
/// cannot reach: row-level security, the identifier uniqueness rules across tenants, and the
/// <see cref="IPartyDirectory"/> contract consumed by Procurement and Contracts.
/// </summary>
[Trait("Category", "Integration")]
public sealed class PartyPersistenceTests(CorePostgresFixture fixture)
    : IClassFixture<CorePostgresFixture>
{
    private static Party NewParty(TenantId tenant, string partyNo, string name,
        bool requiresReview = false)
        => Party.Create(Guid.CreateVersion7(), tenant, partyNo, PartyKind.Company,
            normalizedName: name.ToLowerInvariant(), countryCode: "EG",
            requiresReview: requiresReview, nameEn: name);

    private static PartyIdentifier TaxId(TenantId tenant, Guid partyId, string value)
        => PartyIdentifier.Create(Guid.CreateVersion7(), tenant, partyId,
            IdentifierType.TaxRegistration, value, value);

    private static PartyRole Role(TenantId tenant, Guid partyId, PartyRoleType role)
        => PartyRole.Create(Guid.CreateVersion7(), tenant, partyId, role, qualificationEnabled: false);

    private ServiceProvider BuildProvider()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = fixture.AppConnectionString
            })
            .Build();

        var services = new ServiceCollection();
        services.AddScoped<SettableTenantContext>();
        services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<SettableTenantContext>());
        services.AddScoped<ITenantSetter>(sp => sp.GetRequiredService<SettableTenantContext>());
        services.AddScoped<TestUserContext>();
        services.AddScoped<IUserContext>(sp => sp.GetRequiredService<TestUserContext>());
        services.AddCoreInfrastructure(config);

        return services.BuildServiceProvider();
    }

    private sealed class TestUserContext : IUserContext
    {
        public bool IsAuthenticated => false;
        public Guid? UserId => null;
    }

    private static IServiceScope OpenTenantScope(ServiceProvider provider, TenantId tenantId, out CoreDbContext db)
    {
        var scope = provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenantId);
        db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        return scope;
    }

    [DockerFact]
    public async Task Create_Party_And_ReadBack_WithRolesAndContacts()
    {
        var tenant = TenantId.From(Guid.NewGuid());
        await using var provider = BuildProvider();
        var party = NewParty(tenant, "PTY-RB-001", "Readback Co");

        using (var scope = OpenTenantScope(provider, tenant, out var db))
        {
            db.Parties.Add(party);
            db.PartyRoles.Add(Role(tenant, party.Id, PartyRoleType.Supplier));
            db.PartyContacts.Add(PartyContact.Create(Guid.CreateVersion7(), tenant, party.Id,
                "Sara", ContactType.Commercial, isPrimary: true, email: "Sara@Readback.test"));
            await db.SaveChangesAsync();
        }

        using (var scope = OpenTenantScope(provider, tenant, out var db))
        {
            var read = await db.Parties.AsNoTracking()
                .Include(p => p.Roles).Include(p => p.Contacts).SingleAsync(p => p.Id == party.Id);
            Assert.Equal(PartyStatus.Active, read.Status);
            Assert.Equal(PartyRoleType.Supplier, Assert.Single(read.Roles).Role);
            Assert.Equal("sara@readback.test", Assert.Single(read.Contacts).Email);
        }
    }

    [DockerFact]
    public async Task DuplicatePartyNo_SameTenant_Fails()
    {
        var tenant = TenantId.From(Guid.NewGuid());
        await using var provider = BuildProvider();

        using (var scope = OpenTenantScope(provider, tenant, out var db))
        {
            db.Parties.Add(NewParty(tenant, "PTY-DUP-001", "First Party"));
            await db.SaveChangesAsync();
        }

        using (var scope = OpenTenantScope(provider, tenant, out var db))
        {
            db.Parties.Add(NewParty(tenant, "PTY-DUP-001", "Second Party"));
            var ex = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
            Assert.Equal("23505", Assert.IsType<PostgresException>(ex.InnerException).SqlState);
        }
    }

    [DockerFact]
    public async Task DuplicateTaxId_SameTenant_Fails()
    {
        var tenant = TenantId.From(Guid.NewGuid());
        const string taxId = "300000000000021";
        await using var provider = BuildProvider();

        using (var scope = OpenTenantScope(provider, tenant, out var db))
        {
            var party = NewParty(tenant, "PTY-TAX-001", "Tax Holder One");
            db.Parties.Add(party);
            db.PartyIdentifiers.Add(TaxId(tenant, party.Id, taxId));
            await db.SaveChangesAsync();
        }

        using (var scope = OpenTenantScope(provider, tenant, out var db))
        {
            var party = NewParty(tenant, "PTY-TAX-002", "Tax Holder Two");
            db.Parties.Add(party);
            db.PartyIdentifiers.Add(TaxId(tenant, party.Id, taxId));
            var ex = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
            Assert.Equal("23505", Assert.IsType<PostgresException>(ex.InnerException).SqlState);
        }
    }

    [DockerFact]
    public async Task SameTaxId_DifferentTenant_Succeeds()
    {
        const string taxId = "300000000000030";
        var tenantA = TenantId.From(Guid.NewGuid());
        var tenantB = TenantId.From(Guid.NewGuid());
        await using var provider = BuildProvider();

        foreach (var (tenant, no) in new[] { (tenantA, "PTY-XTEN-A"), (tenantB, "PTY-XTEN-B") })
        {
            using var scope = OpenTenantScope(provider, tenant, out var db);
            var party = NewParty(tenant, no, "Cross Tenant " + no);
            db.Parties.Add(party);
            db.PartyIdentifiers.Add(TaxId(tenant, party.Id, taxId));
            await db.SaveChangesAsync();
        }

        using var read = OpenTenantScope(provider, tenantB, out var dbB);
        Assert.Equal("PTY-XTEN-B", (await dbB.Parties.AsNoTracking().SingleAsync()).PartyNo);
    }

    [DockerFact]
    public async Task Block_Party_And_Verify_Status()
    {
        var tenant = TenantId.From(Guid.NewGuid());
        await using var provider = BuildProvider();
        var party = NewParty(tenant, "PTY-BLK-001", "Block Me");

        using (var scope = OpenTenantScope(provider, tenant, out var db))
        {
            party.Block(BlockScope.All, BlockReasonCode.Legal, Guid.NewGuid(), DateTimeOffset.UtcNow);
            db.Parties.Add(party);
            await db.SaveChangesAsync();
        }

        using (var scope = OpenTenantScope(provider, tenant, out var db))
        {
            var read = await db.Parties.AsNoTracking().SingleAsync(p => p.Id == party.Id);
            Assert.Equal(PartyStatus.Blocked, read.Status);
            Assert.Equal(BlockScope.All, read.BlockScopeValue);
            Assert.Equal(BlockReasonCode.Legal, read.BlockReasonCodeValue);
        }
    }

    [DockerFact]
    public async Task Unblock_FraudSuspected_AtDbLevel()
    {
        var tenant = TenantId.From(Guid.NewGuid());
        await using var provider = BuildProvider();
        var party = NewParty(tenant, "PTY-FRD-001", "Fraud Co");

        using (var scope = OpenTenantScope(provider, tenant, out var db))
        {
            party.Block(BlockScope.All, BlockReasonCode.FraudSuspected, Guid.NewGuid(), DateTimeOffset.UtcNow);
            db.Parties.Add(party);
            await db.SaveChangesAsync();
        }

        using (var scope = OpenTenantScope(provider, tenant, out var db))
        {
            var loaded = await db.Parties.SingleAsync(p => p.Id == party.Id);
            var ex = Assert.Throws<Construction.Kernel.DomainRuleViolation>(() => loaded.Unblock(Guid.NewGuid()));
            Assert.Equal("core.party_unblock_forbidden", ex.Code);
            loaded.Unblock(Guid.NewGuid(), actorIsOwnerExecutive: true);
            await db.SaveChangesAsync();
        }

        using (var scope = OpenTenantScope(provider, tenant, out var db))
        {
            var read = await db.Parties.AsNoTracking().SingleAsync(p => p.Id == party.Id);
            Assert.Equal(PartyStatus.Active, read.Status);
            Assert.Null(read.BlockReasonCodeValue);
        }
    }

    [DockerFact]
    public async Task Approve_Party_UpdatesStatus()
    {
        var tenant = TenantId.From(Guid.NewGuid());
        await using var provider = BuildProvider();
        var party = NewParty(tenant, "PTY-APR-001", "Approve Me", requiresReview: true);

        using (var scope = OpenTenantScope(provider, tenant, out var db))
        {
            db.Parties.Add(party);
            await db.SaveChangesAsync();
        }

        using (var scope = OpenTenantScope(provider, tenant, out var db))
        {
            var loaded = await db.Parties.SingleAsync(p => p.Id == party.Id);
            Assert.Equal(PartyStatus.PendingReview, loaded.Status);
            loaded.Approve(Guid.NewGuid());
            await db.SaveChangesAsync();
        }

        using (var scope = OpenTenantScope(provider, tenant, out var db))
            Assert.Equal(PartyStatus.Active, (await db.Parties.AsNoTracking().SingleAsync(p => p.Id == party.Id)).Status);
    }

    [DockerFact]
    public async Task RLS_TenantA_Cannot_See_TenantB_Parties()
    {
        var tenantA = TenantId.From(Guid.NewGuid());
        var tenantB = TenantId.From(Guid.NewGuid());
        await using var provider = BuildProvider();

        foreach (var (tenant, no) in new[] { (tenantA, "PTY-RLS-A"), (tenantB, "PTY-RLS-B") })
        {
            using var scope = OpenTenantScope(provider, tenant, out var db);
            db.Parties.Add(NewParty(tenant, no, "RLS " + no));
            await db.SaveChangesAsync();
        }

        foreach (var (tenant, no) in new[] { (tenantA, "PTY-RLS-A"), (tenantB, "PTY-RLS-B") })
        {
            using var scope = OpenTenantScope(provider, tenant, out var db);
            Assert.Equal(no, Assert.Single(await db.Parties.AsNoTracking().ToListAsync()).PartyNo);
        }
    }

    [DockerFact]
    public async Task Migration_AddParties_Applies_And_RLS_Works()
    {
        await using var conn = new NpgsqlConnection(fixture.AdminConnectionString);
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT c.relname, c.relrowsecurity, c.relforcerowsecurity
            FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE n.nspname = 'core'
              AND c.relname IN ('parties','party_roles','party_identifiers','party_contacts',
                                'party_bank_accounts','party_duplicate_candidates','merge_log')
            ORDER BY c.relname
            """;
        var rows = new List<(string Table, bool Enabled, bool Forced)>();
        await using (var reader = await cmd.ExecuteReaderAsync())
            while (await reader.ReadAsync())
                rows.Add((reader.GetString(0), reader.GetBoolean(1), reader.GetBoolean(2)));

        Assert.Equal(7, rows.Count);
        Assert.All(rows, r =>
        {
            Assert.True(r.Enabled, $"{r.Table} must have row level security enabled.");
            Assert.True(r.Forced, $"{r.Table} must force row level security.");
        });
    }

    [DockerFact]
    public async Task Migration_AddParties_Creates_The_Trigram_Index_For_Name_Search()
    {
        await using var conn = new NpgsqlConnection(fixture.AdminConnectionString);
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT indexname FROM pg_indexes WHERE schemaname = 'core' AND tablename = 'parties'";
        var indexes = new List<string>();
        await using (var reader = await cmd.ExecuteReaderAsync())
            while (await reader.ReadAsync()) indexes.Add(reader.GetString(0));
        Assert.Contains("ix_parties_normalized_name_trgm", indexes);
    }

    private static async Task<Guid> SeedDirectoryPartyAsync(ServiceProvider provider, TenantId tenant, string no,
        Action<Party>? mutate = null, PartyRoleType? role = null)
    {
        using var scope = OpenTenantScope(provider, tenant, out var db);
        var party = NewParty(tenant, no, "Directory " + no);
        mutate?.Invoke(party);
        db.Parties.Add(party);
        if (role is not null) db.PartyRoles.Add(Role(tenant, party.Id, role.Value));
        await db.SaveChangesAsync();
        return party.Id;
    }

    [DockerFact]
    public async Task IPartyDirectory_ValidateActive_ActiveParty_Succeeds()
    {
        var tenant = TenantId.From(Guid.NewGuid());
        await using var provider = BuildProvider();
        var id = await SeedDirectoryPartyAsync(provider, tenant, "PTY-VAL-001", role: PartyRoleType.Supplier);

        using var scope = OpenTenantScope(provider, tenant, out _);
        var result = await scope.ServiceProvider.GetRequiredService<IPartyDirectory>().ValidateActiveAsync(id, "supplier");

        Assert.True(result.IsSuccess);
        Assert.Equal("PTY-VAL-001", result.Value.PartyNo);
        Assert.Contains("supplier", result.Value.Roles);
    }

    [DockerFact]
    public async Task IPartyDirectory_ValidateActive_BlockedParty_Fails()
    {
        var tenant = TenantId.From(Guid.NewGuid());
        await using var provider = BuildProvider();
        var id = await SeedDirectoryPartyAsync(provider, tenant, "PTY-VAL-002",
            p => p.Block(BlockScope.All, BlockReasonCode.Legal, Guid.NewGuid(), DateTimeOffset.UtcNow),
            PartyRoleType.Supplier);

        using var scope = OpenTenantScope(provider, tenant, out _);
        var result = await scope.ServiceProvider.GetRequiredService<IPartyDirectory>().ValidateActiveAsync(id, "supplier");

        Assert.True(result.IsFailure);
        Assert.Equal("core.party_blocked", result.Error.Code);
    }

    [DockerFact]
    public async Task IPartyDirectory_ValidateActive_Fails_For_An_Inactive_Party()
    {
        var tenant = TenantId.From(Guid.NewGuid());
        await using var provider = BuildProvider();
        var id = await SeedDirectoryPartyAsync(provider, tenant, "PTY-VAL-003", p => p.Deactivate());

        using var scope = OpenTenantScope(provider, tenant, out _);
        var result = await scope.ServiceProvider.GetRequiredService<IPartyDirectory>().ValidateActiveAsync(id);

        Assert.Equal("core.party_inactive", result.Error.Code);
    }

    [DockerFact]
    public async Task IPartyDirectory_ValidateActive_Fails_When_The_Required_Role_Is_Missing()
    {
        var tenant = TenantId.From(Guid.NewGuid());
        await using var provider = BuildProvider();
        var id = await SeedDirectoryPartyAsync(provider, tenant, "PTY-VAL-004", role: PartyRoleType.Client);

        using var scope = OpenTenantScope(provider, tenant, out _);
        var result = await scope.ServiceProvider.GetRequiredService<IPartyDirectory>().ValidateActiveAsync(id, "supplier");

        Assert.Equal("core.party_role_missing", result.Error.Code);
    }

    [DockerFact]
    public async Task IPartyDirectory_ValidateActive_Fails_For_An_Unknown_Party()
    {
        var tenant = TenantId.From(Guid.NewGuid());
        await using var provider = BuildProvider();

        using var scope = OpenTenantScope(provider, tenant, out _);
        var result = await scope.ServiceProvider.GetRequiredService<IPartyDirectory>().ValidateActiveAsync(Guid.NewGuid());

        Assert.Equal("core.party_not_found", result.Error.Code);
    }

    // ---- 107-B ----

    private static PartyBankAccount NewAccount(TenantId tenant, Guid partyId, string accountNo, Guid? createdBy = null)
        => PartyBankAccount.Create(Guid.CreateVersion7(), tenant, partyId, "NBE", "Acme", "EGP",
            accountNo: "enc:" + accountNo, accountNoHash: "hash-" + accountNo);

    [DockerFact]
    public async Task Create_BankAccount_And_Verify()
    {
        var tenant = TenantId.From(Guid.NewGuid());
        await using var provider = BuildProvider();
        var party = NewParty(tenant, "PTY-BNK-001", "Bank Holder");
        var account = NewAccount(tenant, party.Id, "1001");

        using (var scope = OpenTenantScope(provider, tenant, out var db))
        {
            db.Parties.Add(party);
            db.PartyBankAccounts.Add(account);
            await db.SaveChangesAsync();
        }

        using (var scope = OpenTenantScope(provider, tenant, out var db))
        {
            var loaded = await db.PartyBankAccounts.SingleAsync(a => a.Id == account.Id);
            loaded.Verify(Guid.NewGuid(), DateTimeOffset.UtcNow, VerificationMethod.BankLetter, null);
            await db.SaveChangesAsync();
        }

        using (var scope = OpenTenantScope(provider, tenant, out var db))
            Assert.Equal(BankAccountStatus.Verified,
                (await db.PartyBankAccounts.AsNoTracking().SingleAsync(a => a.Id == account.Id)).Status);
    }

    [DockerFact]
    public async Task DuplicateIban_SameParty_Fails()
    {
        var tenant = TenantId.From(Guid.NewGuid());
        await using var provider = BuildProvider();
        var party = NewParty(tenant, "PTY-BNK-002", "Iban Holder");
        const string iban = "EG380019000500000000263180002";

        using (var scope = OpenTenantScope(provider, tenant, out var db))
        {
            db.Parties.Add(party);
            db.PartyBankAccounts.Add(PartyBankAccount.Create(Guid.CreateVersion7(), tenant, party.Id,
                "NBE", "Acme", "EGP", iban: iban));
            await db.SaveChangesAsync();
        }

        using (var scope = OpenTenantScope(provider, tenant, out var db))
        {
            db.PartyBankAccounts.Add(PartyBankAccount.Create(Guid.CreateVersion7(), tenant, party.Id,
                "NBE", "Acme", "EGP", iban: iban));
            var ex = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
            Assert.Equal("23505", Assert.IsType<PostgresException>(ex.InnerException).SqlState);
        }
    }

    [DockerFact]
    public async Task RLS_BankAccounts_TenantIsolation()
    {
        var tenantA = TenantId.From(Guid.NewGuid());
        var tenantB = TenantId.From(Guid.NewGuid());
        await using var provider = BuildProvider();

        foreach (var (tenant, no) in new[] { (tenantA, "PTY-BRLS-A"), (tenantB, "PTY-BRLS-B") })
        {
            using var scope = OpenTenantScope(provider, tenant, out var db);
            var party = NewParty(tenant, no, "Bank RLS " + no);
            db.Parties.Add(party);
            db.PartyBankAccounts.Add(NewAccount(tenant, party.Id, no));
            await db.SaveChangesAsync();
        }

        using var read = OpenTenantScope(provider, tenantA, out var dbA);
        Assert.Single(await dbA.PartyBankAccounts.AsNoTracking().ToListAsync());
    }

    // ---- 107-C ----

    [DockerFact]
    public async Task Merge_Party_SetsFromToMerged_AndCreatesLog()
    {
        var tenant = TenantId.From(Guid.NewGuid());
        await using var provider = BuildProvider();
        var from = NewParty(tenant, "PTY-MRG-001", "Merge From");
        var to = NewParty(tenant, "PTY-MRG-002", "Merge Into");

        using (var scope = OpenTenantScope(provider, tenant, out var db))
        {
            db.Parties.AddRange(from, to);
            await db.SaveChangesAsync();
        }

        using (var scope = OpenTenantScope(provider, tenant, out _))
        {
            var merge = scope.ServiceProvider.GetRequiredService<IPartyMergeService>();
            var result = await merge.MergeAsync(from.Id, Guid.NewGuid(),
                new MergePartyRequest(to.Id, "duplicate"), DateTimeOffset.UtcNow);
            Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
        }

        using (var scope = OpenTenantScope(provider, tenant, out var db))
        {
            var read = await db.Parties.AsNoTracking().SingleAsync(p => p.Id == from.Id);
            Assert.Equal(PartyStatus.Merged, read.Status);
            Assert.Equal(to.Id, read.MergedIntoId);
            var log = await db.MergeLogs.AsNoTracking().SingleAsync(l => l.FromId == from.Id);
            Assert.Equal(to.Id, log.ToId);
        }
    }

    [DockerFact]
    public async Task Merge_Party_UpdatesProjectClientPartyId()
    {
        var tenant = TenantId.From(Guid.NewGuid());
        await using var provider = BuildProvider();
        var from = NewParty(tenant, "PTY-MRP-001", "Client From");
        var to = NewParty(tenant, "PTY-MRP-002", "Client Into");
        var project = Construction.Core.Core.Domain.Projects.Project.Create(
            Guid.CreateVersion7(), tenant, "PRJ-MRG-1", "مشروع",
            Construction.Core.Core.Domain.Projects.ProjectType.Commercial, "EGP", clientPartyId: from.Id);

        using (var scope = OpenTenantScope(provider, tenant, out var db))
        {
            db.Parties.AddRange(from, to);
            await db.SaveChangesAsync();
            db.Projects.Add(project);
            await db.SaveChangesAsync();
        }

        using (var scope = OpenTenantScope(provider, tenant, out _))
        {
            var result = await scope.ServiceProvider.GetRequiredService<IPartyMergeService>().MergeAsync(
                from.Id, Guid.NewGuid(), new MergePartyRequest(to.Id, "duplicate"), DateTimeOffset.UtcNow);
            Assert.True(result.IsSuccess);
        }

        using (var scope = OpenTenantScope(provider, tenant, out var db))
            Assert.Equal(to.Id, (await db.Projects.AsNoTracking().SingleAsync(p => p.Id == project.Id)).ClientPartyId);
    }

    [DockerFact]
    public async Task DuplicateCandidate_Create_And_Dismiss()
    {
        var tenant = TenantId.From(Guid.NewGuid());
        await using var provider = BuildProvider();
        var a = NewParty(tenant, "PTY-DC-001", "Cand A");
        var b = NewParty(tenant, "PTY-DC-002", "Cand B");
        var candidate = PartyDuplicateCandidate.Create(Guid.CreateVersion7(), tenant.Value, a.Id, b.Id,
            DuplicateMatchType.TaxId, 1m);

        using (var scope = OpenTenantScope(provider, tenant, out var db))
        {
            db.Parties.AddRange(a, b);
            await db.SaveChangesAsync();
            db.PartyDuplicateCandidates.Add(candidate);
            await db.SaveChangesAsync();
        }

        using (var scope = OpenTenantScope(provider, tenant, out var db))
        {
            var loaded = await db.PartyDuplicateCandidates.SingleAsync(c => c.Id == candidate.Id);
            Assert.Equal(DuplicateCandidateStatus.Open, loaded.Status);
            loaded.Dismiss(Guid.NewGuid(), DateTimeOffset.UtcNow);
            await db.SaveChangesAsync();
        }

        using (var scope = OpenTenantScope(provider, tenant, out var db))
            Assert.Equal(DuplicateCandidateStatus.Dismissed,
                (await db.PartyDuplicateCandidates.AsNoTracking().SingleAsync(c => c.Id == candidate.Id)).Status);
    }

    [DockerFact]
    public async Task DuplicateScan_SameTaxId_CreatesCandidate()
    {
        var tenant = TenantId.From(Guid.NewGuid());
        await using var provider = BuildProvider();
        const string taxId = "300000000000077";
        var a = NewParty(tenant, "PTY-SCN-001", "Scan Alpha");
        var b = NewParty(tenant, "PTY-SCN-002", "Totally Different Name");

        using (var scope = OpenTenantScope(provider, tenant, out var db))
        {
            db.Parties.AddRange(a, b);
            await db.SaveChangesAsync();
            // ux_party_identifiers_type_normalized forbids the same value twice under one type, so the
            // same number registered under two tax-like types is how a tax_id duplicate arises.
            db.PartyIdentifiers.Add(TaxId(tenant, a.Id, taxId));
            db.PartyIdentifiers.Add(PartyIdentifier.Create(Guid.CreateVersion7(), tenant, b.Id,
                IdentifierType.TaxCard, taxId, taxId));
            await db.SaveChangesAsync();
        }

        using (var scope = OpenTenantScope(provider, tenant, out var db))
        {
            var scan = await scope.ServiceProvider.GetRequiredService<IPartyDuplicateService>().ScanAsync();
            Assert.True(scan.IsSuccess);
            var candidate = await db.PartyDuplicateCandidates.AsNoTracking().SingleAsync();
            Assert.Equal(DuplicateMatchType.TaxId, candidate.MatchType);
            Assert.Equal(DuplicateCandidateStatus.Open, candidate.Status);
        }
    }

    [DockerFact]
    public async Task RLS_DuplicateCandidates_TenantIsolation()
    {
        var tenantA = TenantId.From(Guid.NewGuid());
        var tenantB = TenantId.From(Guid.NewGuid());
        await using var provider = BuildProvider();

        foreach (var (tenant, no) in new[] { (tenantA, "PTY-DRLS-A"), (tenantB, "PTY-DRLS-B") })
        {
            using var scope = OpenTenantScope(provider, tenant, out var db);
            var x = NewParty(tenant, no + "1", "Dup RLS " + no + "1");
            var y = NewParty(tenant, no + "2", "Dup RLS " + no + "2");
            db.Parties.AddRange(x, y);
            await db.SaveChangesAsync();
            db.PartyDuplicateCandidates.Add(PartyDuplicateCandidate.Create(Guid.CreateVersion7(), tenant.Value,
                x.Id, y.Id, DuplicateMatchType.NameExact, 1m));
            await db.SaveChangesAsync();
        }

        using var read = OpenTenantScope(provider, tenantA, out var dbA);
        Assert.Single(await dbA.PartyDuplicateCandidates.AsNoTracking().ToListAsync());
    }
}
