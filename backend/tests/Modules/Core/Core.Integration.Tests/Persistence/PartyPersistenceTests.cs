using Construction.Core.Contracts.Queries;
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
        PartyStatus status = PartyStatus.Active)
        => Party.Create(Guid.CreateVersion7(), tenant, partyNo, PartyKind.Company,
            nameAr: null, nameEn: name, countryCode: "SA",
            normalizedName: name.ToLowerInvariant(), initialStatus: status);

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
    public async Task RLS_TenantA_Cannot_See_TenantB_Parties()
    {
        var tenantA = TenantId.From(Guid.NewGuid());
        var tenantB = TenantId.From(Guid.NewGuid());

        await using var provider = BuildProvider();

        using (var scope = OpenTenantScope(provider, tenantA, out var dbA))
        {
            dbA.Parties.Add(NewParty(tenantA, "PTY-RLS-A", "Alpha Contracting"));
            await dbA.SaveChangesAsync();
        }

        using (var scope = OpenTenantScope(provider, tenantB, out var dbB))
        {
            dbB.Parties.Add(NewParty(tenantB, "PTY-RLS-B", "Beta Contracting"));
            await dbB.SaveChangesAsync();
        }

        // Tenant A must see only its own row, even though both exist in the same table.
        using (var scope = OpenTenantScope(provider, tenantA, out var dbA))
        {
            var visible = await dbA.Parties.AsNoTracking().ToListAsync();
            Assert.Single(visible);
            Assert.Equal("PTY-RLS-A", visible[0].PartyNo);
        }

        // And the same holds from the other side.
        using (var scope = OpenTenantScope(provider, tenantB, out var dbB))
        {
            var visible = await dbB.Parties.AsNoTracking().ToListAsync();
            Assert.Single(visible);
            Assert.Equal("PTY-RLS-B", visible[0].PartyNo);
        }
    }

    [DockerFact]
    public async Task RLS_Is_Enforced_For_Party_Child_Tables()
    {
        var tenantA = TenantId.From(Guid.NewGuid());
        var tenantB = TenantId.From(Guid.NewGuid());

        await using var provider = BuildProvider();

        using (var scope = OpenTenantScope(provider, tenantA, out var dbA))
        {
            var party = NewParty(tenantA, "PTY-RLS-CHILD-A", "Child Alpha");
            party.AddContact("A Contact", null, PartyContactType.Commercial,
                "a@alpha.test", null, null, PartyLanguage.En, primary: true);
            party.AddIdentifier(PartyIdentifierType.TaxRegistration,
                "300000000000003", "300000000000003", null, null, null);
            dbA.Parties.Add(party);
            await dbA.SaveChangesAsync();
        }

        using (var scope = OpenTenantScope(provider, tenantB, out var dbB))
        {
            var party = NewParty(tenantB, "PTY-RLS-CHILD-B", "Child Beta");
            party.AddContact("B Contact", null, PartyContactType.Commercial,
                "b@beta.test", null, null, PartyLanguage.En, primary: true);
            party.AddIdentifier(PartyIdentifierType.TaxRegistration,
                "300000000000011", "300000000000011", null, null, null);
            dbB.Parties.Add(party);
            await dbB.SaveChangesAsync();
        }

        // Reading through the aggregate must not leak the other tenant's children.
        using (var scope = OpenTenantScope(provider, tenantA, out var dbA))
        {
            var party = await dbA.Parties.AsNoTracking()
                .Include(p => p.Contacts).Include(p => p.Identifiers)
                .SingleAsync();

            Assert.Equal("PTY-RLS-CHILD-A", party.PartyNo);
            Assert.Equal("A Contact", Assert.Single(party.Contacts).FullName);
            Assert.Equal("300000000000003", Assert.Single(party.Identifiers).NormalizedValue);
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
            party.AddIdentifier(PartyIdentifierType.TaxRegistration, taxId, taxId, null, null, null);
            db.Parties.Add(party);
            await db.SaveChangesAsync();
        }

        using (var scope = OpenTenantScope(provider, tenant, out var db))
        {
            var party = NewParty(tenant, "PTY-TAX-002", "Tax Holder Two");
            party.AddIdentifier(PartyIdentifierType.TaxRegistration, taxId, taxId, null, null, null);
            db.Parties.Add(party);

            var ex = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
            Assert.Equal("23505", Assert.IsType<PostgresException>(ex.InnerException).SqlState);
        }
    }

    [DockerFact]
    public async Task SameTaxId_DifferentTenant_Succeeds()
    {
        // The same legal entity number can legitimately exist in two tenants' books.
        const string taxId = "300000000000030";
        var tenantA = TenantId.From(Guid.NewGuid());
        var tenantB = TenantId.From(Guid.NewGuid());
        await using var provider = BuildProvider();

        using (var scope = OpenTenantScope(provider, tenantA, out var dbA))
        {
            var party = NewParty(tenantA, "PTY-XTEN-A", "Cross Tenant A");
            party.AddIdentifier(PartyIdentifierType.TaxRegistration, taxId, taxId, null, null, null);
            dbA.Parties.Add(party);
            await dbA.SaveChangesAsync();
        }

        using (var scope = OpenTenantScope(provider, tenantB, out var dbB))
        {
            var party = NewParty(tenantB, "PTY-XTEN-B", "Cross Tenant B");
            party.AddIdentifier(PartyIdentifierType.TaxRegistration, taxId, taxId, null, null, null);
            dbB.Parties.Add(party);
            await dbB.SaveChangesAsync();
        }

        using (var scope = OpenTenantScope(provider, tenantB, out var dbB))
        {
            Assert.Equal("PTY-XTEN-B", (await dbB.Parties.AsNoTracking().SingleAsync()).PartyNo);
        }
    }

    [DockerFact]
    public async Task Migration_AddParties_Applies_And_RLS_Is_Enabled_On_All_Party_Tables()
    {
        await using var conn = new NpgsqlConnection(fixture.AdminConnectionString);
        await conn.OpenAsync();

        // Every party table must carry RLS, otherwise tenant isolation is only enforced in app code.
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT c.relname, c.relrowsecurity, c.relforcerowsecurity
            FROM pg_class c
            JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE n.nspname = 'core'
              AND c.relname IN ('parties','party_roles','party_identifiers','party_contacts',
                                'party_bank_accounts','party_duplicate_candidates','party_merge_log')
            ORDER BY c.relname
            """;

        var rows = new List<(string Table, bool Enabled, bool Forced)>();
        await using (var reader = await cmd.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
            {
                rows.Add((reader.GetString(0), reader.GetBoolean(1), reader.GetBoolean(2)));
            }
        }

        Assert.Equal(7, rows.Count);
        Assert.All(rows, r =>
        {
            Assert.True(r.Enabled, $"{r.Table} must have row level security enabled.");
            Assert.True(r.Forced, $"{r.Table} must force row level security so the table owner is bound too.");
        });
    }

    [DockerFact]
    public async Task Migration_AddParties_Creates_The_Trigram_Index_For_Name_Search()
    {
        await using var conn = new NpgsqlConnection(fixture.AdminConnectionString);
        await conn.OpenAsync();

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT indexname FROM pg_indexes
            WHERE schemaname = 'core' AND tablename = 'parties'
            """;

        var indexes = new List<string>();
        await using (var reader = await cmd.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync()) indexes.Add(reader.GetString(0));
        }

        Assert.Contains("ix_parties_normalized_name_trgm", indexes);
    }

    [DockerFact]
    public async Task IPartyDirectory_Finds_An_Active_Party()
    {
        var tenant = TenantId.From(Guid.NewGuid());
        Guid partyId;
        await using var provider = BuildProvider();

        using (var scope = OpenTenantScope(provider, tenant, out var db))
        {
            var party = NewParty(tenant, "PTY-DIR-001", "Directory Active");
            db.Parties.Add(party);
            await db.SaveChangesAsync();
            partyId = party.Id;
        }

        using var readScope = OpenTenantScope(provider, tenant, out _);
        var directory = readScope.ServiceProvider.GetRequiredService<IPartyDirectory>();

        var found = await directory.FindAsync(partyId);

        Assert.NotNull(found);
        Assert.Equal("PTY-DIR-001", found!.PartyNo);
        Assert.Equal("active", found.Status);
    }

    [DockerFact]
    public async Task IPartyDirectory_Returns_Null_For_An_Unknown_Party()
    {
        var tenant = TenantId.From(Guid.NewGuid());
        await using var provider = BuildProvider();

        using var scope = OpenTenantScope(provider, tenant, out _);
        var directory = scope.ServiceProvider.GetRequiredService<IPartyDirectory>();

        Assert.Null(await directory.FindAsync(Guid.NewGuid()));
    }

    [DockerFact]
    public async Task IPartyDirectory_ValidateActive_Succeeds_For_An_Active_Supplier()
    {
        var tenant = TenantId.From(Guid.NewGuid());
        Guid partyId;
        await using var provider = BuildProvider();

        using (var scope = OpenTenantScope(provider, tenant, out var db))
        {
            var party = NewParty(tenant, "PTY-VAL-001", "Active Supplier");
            party.AddRole(PartyRoleType.Supplier);
            db.Parties.Add(party);
            await db.SaveChangesAsync();
            partyId = party.Id;
        }

        using var readScope = OpenTenantScope(provider, tenant, out _);
        var directory = readScope.ServiceProvider.GetRequiredService<IPartyDirectory>();

        var result = await directory.ValidateActiveAsync(partyId, "supplier");

        Assert.True(result.IsSuccess);
        Assert.Equal("PTY-VAL-001", result.Value.PartyNo);
        Assert.Contains("supplier", result.Value.Roles);
    }

    [DockerFact]
    public async Task IPartyDirectory_ValidateActive_Fails_For_A_Blocked_Party()
    {
        var tenant = TenantId.From(Guid.NewGuid());
        Guid partyId;
        await using var provider = BuildProvider();

        using (var scope = OpenTenantScope(provider, tenant, out var db))
        {
            var party = NewParty(tenant, "PTY-VAL-002", "Blocked Supplier");
            party.AddRole(PartyRoleType.Supplier);
            party.Block(PartyBlockScope.All, PartyBlockReasonCode.Legal, Guid.NewGuid(), DateTime.UtcNow);
            db.Parties.Add(party);
            await db.SaveChangesAsync();
            partyId = party.Id;
        }

        using var readScope = OpenTenantScope(provider, tenant, out _);
        var directory = readScope.ServiceProvider.GetRequiredService<IPartyDirectory>();

        var result = await directory.ValidateActiveAsync(partyId, "supplier");

        Assert.True(result.IsFailure);
        Assert.Equal("core.party_blocked", result.Error.Code);
    }

    [DockerFact]
    public async Task IPartyDirectory_ValidateActive_Fails_For_An_Inactive_Party()
    {
        var tenant = TenantId.From(Guid.NewGuid());
        Guid partyId;
        await using var provider = BuildProvider();

        using (var scope = OpenTenantScope(provider, tenant, out var db))
        {
            // Create allows only pending_review or active, so reach inactive through the real transition.
            var party = NewParty(tenant, "PTY-VAL-003", "Inactive Supplier");
            party.Deactivate();
            db.Parties.Add(party);
            await db.SaveChangesAsync();
            partyId = party.Id;
        }

        using var readScope = OpenTenantScope(provider, tenant, out _);
        var directory = readScope.ServiceProvider.GetRequiredService<IPartyDirectory>();

        var result = await directory.ValidateActiveAsync(partyId);

        Assert.True(result.IsFailure);
        Assert.Equal("core.party_inactive", result.Error.Code);
    }

    [DockerFact]
    public async Task IPartyDirectory_ValidateActive_Fails_When_The_Required_Role_Is_Missing()
    {
        var tenant = TenantId.From(Guid.NewGuid());
        Guid partyId;
        await using var provider = BuildProvider();

        using (var scope = OpenTenantScope(provider, tenant, out var db))
        {
            var party = NewParty(tenant, "PTY-VAL-004", "Client Only");
            party.AddRole(PartyRoleType.Client);
            db.Parties.Add(party);
            await db.SaveChangesAsync();
            partyId = party.Id;
        }

        using var readScope = OpenTenantScope(provider, tenant, out _);
        var directory = readScope.ServiceProvider.GetRequiredService<IPartyDirectory>();

        var result = await directory.ValidateActiveAsync(partyId, "supplier");

        Assert.True(result.IsFailure);
        Assert.Equal("core.party_role_missing", result.Error.Code);
    }

    [DockerFact]
    public async Task IPartyDirectory_ValidateActive_Fails_For_An_Unknown_Party()
    {
        var tenant = TenantId.From(Guid.NewGuid());
        await using var provider = BuildProvider();

        using var scope = OpenTenantScope(provider, tenant, out _);
        var directory = scope.ServiceProvider.GetRequiredService<IPartyDirectory>();

        var result = await directory.ValidateActiveAsync(Guid.NewGuid());

        Assert.True(result.IsFailure);
        Assert.Equal("core.party_not_found", result.Error.Code);
    }
}
