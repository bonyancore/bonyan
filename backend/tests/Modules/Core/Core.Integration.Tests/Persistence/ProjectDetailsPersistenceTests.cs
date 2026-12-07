using Construction.Core.Core.Domain.Projects;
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
/// COR-102: the contract, site and setup columns of core.projects and the check constraints that guard them,
/// against a real PostgreSQL with the migrations applied.
/// </summary>
public sealed class ProjectDetailsPersistenceTests(CorePostgresFixture fixture)
    : IClassFixture<CorePostgresFixture>
{
    private ServiceProvider BuildAppServiceProvider()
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

    private static IServiceScope OpenTenantScope(ServiceProvider provider, TenantId tenantId, out CoreDbContext db)
    {
        var scope = provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenantId);
        db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        return scope;
    }

    private static Project NewProject(TenantId tenantId) =>
        Project.Create(
            Guid.NewGuid(), tenantId, $"PRJ-D-{Guid.NewGuid():N}"[..16], "مشروع التفاصيل",
            ProjectType.Residential, "EGP",
            plannedStartDate: new DateOnly(2027, 1, 1), plannedEndDate: new DateOnly(2027, 12, 31));

    [DockerFact]
    public async Task NewProject_GetsTheSpecDefaultsInTheDatabase()
    {
        await using var provider = BuildAppServiceProvider();
        var tenant = TenantId.New();
        var project = NewProject(tenant);

        using (OpenTenantScope(provider, tenant, out var db))
        {
            db.Projects.Add(project);
            await db.SaveChangesAsync();
        }

        using (OpenTenantScope(provider, tenant, out var db))
        {
            var loaded = await db.Projects.AsNoTracking().SingleAsync(p => p.Id == project.Id);
            Assert.Equal("EG", loaded.CountryCode);
            Assert.Equal("Africa/Cairo", loaded.SiteTimezone);
            Assert.Equal("details", loaded.CurrentSetupStep);
            Assert.False(loaded.ContractValueIncludesVat);
            Assert.False(loaded.SiteRolesSeeCosts);
        }
    }

    [DockerFact]
    public async Task DetailColumns_RoundTripWithExactValues()
    {
        await using var provider = BuildAppServiceProvider();
        var tenant = TenantId.New();
        var project = NewProject(tenant);
        var clientParty = TestParties.New(tenant);
        var consultantParty = TestParties.New(tenant);
        var client = clientParty.Id;
        var consultant = consultantParty.Id;
        var vat = Guid.NewGuid();
        var template = Guid.NewGuid();
        var admin = Guid.NewGuid();

        project.UpdateDetails(new ProjectDetailsUpdate
        {
            ClientPartyId = client,
            ConsultantPartyId = consultant,
            ContractType = ContractType.CostPlus,
            ContractValueAmount = 98_765_432.1234m,
            ContractValueIncludesVat = true,
            VatTaxCodeId = vat,
            Address = "12 Nile St",
            City = "Giza",
            Governorate = "Giza",
            Latitude = 30.044421m,
            Longitude = 31.235712m,
            GrossFloorAreaM2 = 25_000.5m,
            SiteTimezone = "Africa/Cairo",
            SiteRolesSeeCosts = true,
        });
        project.RecordAppliedTemplate(template);
        project.SetCurrentSetupStep(SetupSteps.Review);
        project.RecordGoLiveOverride("approved by the owner", admin);

        using (OpenTenantScope(provider, tenant, out var db))
        {
            db.Parties.AddRange(clientParty, consultantParty);
            await db.SaveChangesAsync();
            db.Projects.Add(project);
            await db.SaveChangesAsync();
        }

        using (OpenTenantScope(provider, tenant, out var db))
        {
            var p = await db.Projects.AsNoTracking().SingleAsync(x => x.Id == project.Id);
            Assert.Equal(client, p.ClientPartyId);
            Assert.Equal(consultant, p.ConsultantPartyId);
            Assert.Equal(ContractType.CostPlus, p.ContractType);
            Assert.Equal(98_765_432.1234m, p.ContractValueAmount);
            Assert.True(p.ContractValueIncludesVat);
            Assert.Equal(vat, p.VatTaxCodeId);
            Assert.Equal("12 Nile St", p.Address);
            Assert.Equal("Giza", p.City);
            Assert.Equal(30.044421m, p.Latitude);
            Assert.Equal(31.235712m, p.Longitude);
            Assert.Equal(25_000.5m, p.GrossFloorAreaM2);
            Assert.True(p.SiteRolesSeeCosts);
            Assert.Equal(template, p.TradeTemplateId);
            Assert.Equal("review", p.CurrentSetupStep);
            Assert.Equal("approved by the owner", p.GoLiveOverrideReason);
            Assert.Equal(admin, p.GoLiveOverrideBy);
        }
    }

    [DockerFact]
    public async Task Database_Rejects_NegativeContractValue_AndUnknownSetupStep()
    {
        await using var provider = BuildAppServiceProvider();
        var tenant = TenantId.New();
        var project = NewProject(tenant);

        using (OpenTenantScope(provider, tenant, out var db))
        {
            db.Projects.Add(project);
            await db.SaveChangesAsync();
        }

        // The aggregate refuses these values, so go below it with raw SQL to prove the database does too.
        foreach (var (set, constraint) in new[]
                 {
                     ("contract_value_amount = -1", "ck_projects_contract_value"),
                     ("current_setup_step = 'nope'", "ck_projects_current_setup_step"),
                     ("contract_type = 'weird'", "ck_projects_contract_type"),
                     ("origin_id = gen_random_uuid()", "ck_projects_origin_id"),
                 })
        {
            await using var conn = new NpgsqlConnection(fixture.AdminConnectionString);
            await conn.OpenAsync();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = $"UPDATE core.projects SET {set} WHERE id = @id";
            cmd.Parameters.AddWithValue("id", project.Id);

            var ex = await Assert.ThrowsAsync<PostgresException>(() => cmd.ExecuteNonQueryAsync());
            Assert.Equal("23514", ex.SqlState);
            Assert.Equal(constraint, ex.ConstraintName);
        }
    }

    private sealed class TestUserContext : IUserContext
    {
        public bool IsAuthenticated => false;
        public Guid? UserId => null;
    }
}
