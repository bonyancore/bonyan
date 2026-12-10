using Construction.Core.Core.Domain.CostCodes;
using Construction.Core.Core.Domain.Parties;
using Construction.Core.Core.Domain.Projects;
using Construction.Core.Core.Domain.Units;
using Construction.Core.Core.Domain.WorkPackages;
using Construction.Core.Infrastructure.Persistence;
using Construction.Cost.Infrastructure.Persistence;
using Construction.Kernel.Tenancy;
using Construction.Persistence.Tenancy;
using Construction.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace Construction.Cost.Integration.Tests;

/// <summary>
/// A real PostgreSQL database, created empty for this run and dropped afterwards, so every
/// migration and RLS assertion starts from a clean schema (decision D-201-7: the tests use the
/// live server from the environment instead of starting a container per run, because the Docker
/// named-pipe transport times out under load on this host).
/// </summary>
public sealed class CostPostgresFixture : IAsyncLifetime
{
    // Mirrors deploy/docker/initdb/01-roles-schemas.sql for every module schema, so the platform
    // tables this database receives have the same grants as a provisioned environment.
    private const string BootstrapSql = """
        CREATE EXTENSION IF NOT EXISTS citext;
        CREATE EXTENSION IF NOT EXISTS pg_trgm;

        DO $$
        DECLARE s text;
        BEGIN
          FOREACH s IN ARRAY ARRAY['platform','cost','core']
          LOOP
            EXECUTE format('CREATE SCHEMA IF NOT EXISTS %I', s);
            EXECUTE format('GRANT USAGE ON SCHEMA %I TO app', s);
            EXECUTE format('ALTER DEFAULT PRIVILEGES IN SCHEMA %I GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO app', s);
            EXECUTE format('ALTER DEFAULT PRIVILEGES IN SCHEMA %I GRANT USAGE, SELECT ON SEQUENCES TO app', s);
          END LOOP;
        END $$;
        """;

    public bool Enabled { get; private set; }

    public string DatabaseName { get; } = "cost_it_" + Guid.NewGuid().ToString("N")[^8..];

    public string AdminConnectionString { get; private set; } = string.Empty;

    public string AppConnectionString { get; private set; } = string.Empty;

    public async Task InitializeAsync()
    {
        Enabled = string.Equals(
            Environment.GetEnvironmentVariable("INTEGRATION_TESTS_ENABLED"),
            "true",
            StringComparison.OrdinalIgnoreCase);

        if (!Enabled)
        {
            return;
        }

        var admin = new NpgsqlConnectionStringBuilder(
            Environment.GetEnvironmentVariable("COST_PG_ADMIN")
            ?? "Host=127.0.0.1;Port=5432;Username=postgres;Password=postgres_dev")
        {
            Database = "postgres"
        };

        AdminConnectionString = WithDatabase(admin, DatabaseName);

        await using (var maintenance = new NpgsqlConnection(admin.ConnectionString))
        {
            await maintenance.OpenAsync();
            await using var create = maintenance.CreateCommand();
            create.CommandText = $"CREATE DATABASE {DatabaseName};";
            await create.ExecuteNonQueryAsync();
        }

        await using (var connection = new NpgsqlConnection(AdminConnectionString))
        {
            await connection.OpenAsync();
            await using var bootstrap = connection.CreateCommand();
            bootstrap.CommandText = BootstrapSql;
            await bootstrap.ExecuteNonQueryAsync();
        }

        var options = new DbContextOptionsBuilder<CostDbContext>()
            .UseNpgsql(
                AdminConnectionString,
                n => n.MigrationsHistoryTable("__ef_migrations_history", CostDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .Options;

        var tenantContext = new SettableTenantContext();
        await using (var db = new CostDbContext(options, tenantContext))
        {
            await db.Database.MigrateAsync();
        }

        // The budget's number series and its approval instance live in the platform schema, so the
        // isolated database gets the real platform migration too (the same order a deployment uses).
        var platformOptions = new DbContextOptionsBuilder<PlatformDbContext>()
            .UseNpgsql(
                AdminConnectionString,
                n => n.MigrationsHistoryTable("__ef_migrations_history", PlatformDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .Options;

        await using (var platform = new PlatformDbContext(platformOptions, tenantContext))
        {
            await platform.Database.MigrateAsync();
        }

        // The extensions were created on an already-open connection, whose type catalogue was loaded
        // before they existed; pooled connections keep that stale catalogue, so start clean.
        NpgsqlConnection.ClearAllPools();

        var coreOptions = new DbContextOptionsBuilder<CoreDbContext>()
            .UseNpgsql(
                AdminConnectionString,
                n => n.MigrationsHistoryTable("__ef_migrations_history", CoreDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .Options;

        await using (var core = new CoreDbContext(coreOptions, tenantContext))
        {
            await core.Database.MigrateAsync();
        }

        AppConnectionString = AppBuilder().ConnectionString;

        await using (var check = new NpgsqlConnection(AdminConnectionString))
        {
            await check.OpenAsync();
            await using var extensions = check.CreateCommand();
            extensions.CommandText = "SELECT string_agg(extname, ',') FROM pg_extension;";
            var found = (string?)await extensions.ExecuteScalarAsync() ?? string.Empty;

            if (!found.Contains("citext", StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"citext missing in {DatabaseName}; extensions: {found}");
            }
        }
    }

    public Task DisposeAsync()
    {
        if (!Enabled)
        {
            return Task.CompletedTask;
        }

        // The integration suite creates a fresh database per test class. Release idle pooled
        // connections before dropping it so sequential fixtures do not exhaust PostgreSQL's
        // server-wide connection limit.
        NpgsqlConnection.ClearAllPools();
        return DropAsync();
    }

    private async Task DropAsync()
    {
        var admin = new NpgsqlConnectionStringBuilder(AdminConnectionString)
        {
            Database = "postgres"
        };

        await using var connection = new NpgsqlConnection(admin.ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = $"DROP DATABASE IF EXISTS {DatabaseName} WITH (FORCE);";
        await command.ExecuteNonQueryAsync();
    }

    /// <summary>
    /// Seeds one project, one active work package and one postable cost code for the tenant, so the
    /// Core reference reader has something real to verify against.
    /// </summary>
    public async Task<(Guid ProjectId, Guid WorkPackageId, Guid CostCodeId, Guid SecondCostCodeId)> SeedCoreReferencesAsync(
        TenantId tenant)
    {
        var tenantContext = new SettableTenantContext();
        tenantContext.SetTenant(tenant);

        var options = new DbContextOptionsBuilder<CoreDbContext>()
            .UseNpgsql(AdminConnectionString)
            .UseSnakeCaseNamingConvention()
            .Options;

        await using var db = new CoreDbContext(options, tenantContext);

        var clientPartyId = SeedClientParty(db, tenant);

        var projectId = Guid.CreateVersion7();
        var project = Project.Create(
            projectId,
            tenant,
            "PRJ-" + projectId.ToString("N")[^8..],
            "مشروع تجريبي",
            ProjectType.Commercial,
            "SAR",
            nameEn: "Reference project",
            clientPartyId: clientPartyId,
            plannedStartDate: new DateOnly(2026, 1, 1),
            plannedEndDate: new DateOnly(2026, 12, 31));
        db.Projects.Add(project);

        var workPackageId = Guid.CreateVersion7();
        var workPackage = WorkPackage.Create(
            workPackageId,
            tenant,
            projectId,
            ProjectStatus.Setup,
            Guid.CreateVersion7(),
            "WP-" + workPackageId.ToString("N")[^6..],
            "حزمة أعمال",
            "Reference work package",
            ProgressMethod.Quantity,
            isTimeRelated: false);
        workPackage.Activate();
        db.WorkPackages.Add(workPackage);

        var costCodeId = Guid.CreateVersion7();
        var costCode = CostCode.Create(
            costCodeId,
            tenant,
            "CC-" + costCodeId.ToString("N")[^6..],
            "كود تكلفة",
            "Reference cost code",
            level: 1,
            path: "CC-" + costCodeId.ToString("N")[^6..],
            sortOrder: 1,
            isPostable: true,
            category: CostCodeCategories.Material);
        db.CostCodes.Add(costCode);

        var secondCostCodeId = Guid.CreateVersion7();
        var secondCostCode = CostCode.Create(
            secondCostCodeId,
            tenant,
            "CC-" + secondCostCodeId.ToString("N")[^6..],
            "كود تكلفة ثانٍ",
            "Second reference cost code",
            level: 1,
            path: "CC-" + secondCostCodeId.ToString("N")[^6..],
            sortOrder: 2,
            isPostable: true,
            category: CostCodeCategories.Material);
        db.CostCodes.Add(secondCostCode);

        await db.SaveChangesAsync();

        return (projectId, workPackageId, costCodeId, secondCostCodeId);
    }

    /// <summary>
    /// Seeds enough active work packages and postable cost codes that
    /// <paramref name="workPackageCount"/> x <paramref name="costCodeCount"/> distinct
    /// (work package, cost code) pairs exist, which is what the 5,000-line payload test needs
    /// without seeding 5,000 rows of each.
    /// </summary>
    public async Task<(Guid ProjectId, IReadOnlyList<Guid> WorkPackageIds, IReadOnlyList<Guid> CostCodeIds)>
        SeedBulkReferencesAsync(TenantId tenant, int workPackageCount, int costCodeCount)
    {
        var tenantContext = new SettableTenantContext();
        tenantContext.SetTenant(tenant);

        var options = new DbContextOptionsBuilder<CoreDbContext>()
            .UseNpgsql(AdminConnectionString)
            .UseSnakeCaseNamingConvention()
            .Options;

        await using var db = new CoreDbContext(options, tenantContext);

        var clientPartyId = SeedClientParty(db, tenant);

        var projectId = Guid.CreateVersion7();
        var project = Project.Create(
            projectId,
            tenant,
            "PRJ-" + projectId.ToString("N")[^8..],
            "مشروع الدفعة",
            ProjectType.Commercial,
            "SAR",
            nameEn: "Bulk reference project",
            clientPartyId: clientPartyId,
            plannedStartDate: new DateOnly(2026, 1, 1),
            plannedEndDate: new DateOnly(2026, 12, 31));
        db.Projects.Add(project);

        var workPackageIds = new List<Guid>(workPackageCount);

        for (var index = 0; index < workPackageCount; index++)
        {
            var workPackageId = Guid.CreateVersion7();

            // Work packages are unique per (tenant, project, trade, zone), so each one needs its own
            // trade to coexist inside a single project.
            var workPackage = WorkPackage.Create(
                workPackageId,
                tenant,
                projectId,
                ProjectStatus.Setup,
                Guid.CreateVersion7(),
                "WP-" + workPackageId.ToString("N")[^8..],
                "حزمة أعمال",
                "Bulk work package",
                ProgressMethod.Quantity,
                isTimeRelated: false);
            workPackage.Activate();
            db.WorkPackages.Add(workPackage);
            workPackageIds.Add(workPackageId);
        }

        var costCodeIds = new List<Guid>(costCodeCount);

        for (var index = 0; index < costCodeCount; index++)
        {
            var costCodeId = Guid.CreateVersion7();
            var costCode = CostCode.Create(
                costCodeId,
                tenant,
                "CC-" + costCodeId.ToString("N")[^8..],
                "كود تكلفة",
                "Bulk cost code",
                level: 1,
                path: "CC-" + costCodeId.ToString("N")[^8..],
                sortOrder: index + 1,
                isPostable: true,
                category: CostCodeCategories.Material);
            db.CostCodes.Add(costCode);
            costCodeIds.Add(costCodeId);
        }

        await db.SaveChangesAsync();

        return (projectId, workPackageIds, costCodeIds);
    }

    /// <summary>
    /// Returns the Core references already seeded for a tenant, without seeding again. Used when a test
    /// opens a second scope against the same tenant (a parallel request, or a re-read).
    /// </summary>
    public async Task<(Guid ProjectId, Guid WorkPackageId, Guid CostCodeId, Guid SecondCostCodeId)>
        FindCoreReferencesAsync(TenantId tenant)
    {
        var tenantContext = new SettableTenantContext();
        tenantContext.SetTenant(tenant);

        var options = new DbContextOptionsBuilder<CoreDbContext>()
            .UseNpgsql(AdminConnectionString)
            .UseSnakeCaseNamingConvention()
            .Options;

        await using var db = new CoreDbContext(options, tenantContext);

        var project = await db.Projects.AsNoTracking().FirstAsync();
        var workPackage = await db.WorkPackages.AsNoTracking()
            .Where(w => w.ProjectId == project.Id)
            .FirstAsync();
        var costCodes = await db.CostCodes.AsNoTracking()
            .OrderBy(c => c.SortOrder)
            .Take(2)
            .ToListAsync();

        return (project.Id, workPackage.Id, costCodes[0].Id, costCodes[1].Id);
    }

    /// <summary>
    /// The project's client is a real Core party (COR-107 added the foreign key), so the fixture seeds
    /// one instead of pointing the project at a random id that no longer exists.
    /// </summary>
    private static Guid SeedClientParty(CoreDbContext db, TenantId tenant)
    {
        var partyId = Guid.CreateVersion7();
        var party = Party.Create(
            partyId,
            tenant,
            "PTY-" + partyId.ToString("N")[^8..],
            PartyKind.Company,
            "client party",
            "EG",
            requiresReview: false,
            nameAr: "طرف عميل",
            nameEn: "Client party");

        db.Parties.Add(party);

        return partyId;
    }

    private static string WithDatabase(NpgsqlConnectionStringBuilder builder, string database)
    {
        var copy = new NpgsqlConnectionStringBuilder(builder.ConnectionString) { Database = database };
        return copy.ConnectionString;
    }

    /// <summary>
    /// Connection string for the application role pointed at the isolated database.
    /// <c>COST_PG_APP</c> carries the RLS-enforced credentials; <c>ConnectionStrings__Default</c> is only
    /// a fallback, and if it names an admin/superuser the tenant-isolation tests would silently stop
    /// testing anything, so the app credentials are also accepted from it but never the admin user.
    /// </summary>
    public NpgsqlConnectionStringBuilder AppBuilder()
    {
        var appEnvironment = NpgsqlConnectionStringBuilder(
            Environment.GetEnvironmentVariable("COST_PG_APP"));
        var defaultEnvironment = Environment.GetEnvironmentVariable("ConnectionStrings__Default");

        var builder = appEnvironment ?? new NpgsqlConnectionStringBuilder(
            defaultEnvironment ?? "Host=127.0.0.1;Port=5432;Username=app;Password=app_dev_pw");

        if (appEnvironment is null &&
            string.Equals(builder.Username, "postgres", StringComparison.OrdinalIgnoreCase))
        {
            builder.Username = "app";
            builder.Password = Environment.GetEnvironmentVariable("COST_PG_APP_PASSWORD") ?? "app_dev_pw";
        }

        builder.Database = DatabaseName;
        return builder;
    }

    private static NpgsqlConnectionStringBuilder? NpgsqlConnectionStringBuilder(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : new NpgsqlConnectionStringBuilder(value);
}
