using Construction.Core.Core.Domain.Projects;
using Construction.Core.Core.Domain.WorkPackages;
using Construction.Core.Core.Domain.Zones;
using Construction.Core.Infrastructure;
using Construction.Core.Infrastructure.Persistence;
using Construction.Kernel.Tenancy;
using Construction.Kernel.Users;
using Construction.Persistence.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;

namespace Construction.Core.Integration.Tests.Persistence;

public sealed class CorePostgresFixture : IAsyncLifetime
{
    public const string AppPassword = "app_dev_pw";

    public PostgreSqlContainer? Container { get; private set; }
    public string AdminConnectionString => Container?.GetConnectionString() ?? string.Empty;

    public string AppConnectionString
    {
        get
        {
            var csb = new NpgsqlConnectionStringBuilder(AdminConnectionString)
            {
                Username = "app",
                Password = AppPassword
            };
            return csb.ConnectionString;
        }
    }

    public async Task InitializeAsync()
    {
        if (!string.Equals(
                Environment.GetEnvironmentVariable("INTEGRATION_TESTS_ENABLED"),
                "true",
                StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        Container = new PostgreSqlBuilder("postgres:17-alpine")
            .WithDatabase("construction_core_test")
            .WithUsername("postgres")
            .WithPassword("postgres_dev")
            .Build();

        await Container.StartAsync();

        // Provision role 'app' (NOSUPERUSER NOBYPASSRLS) and schema 'core' as in deploy/docker/initdb/01-roles-schemas.sql
        await using (var conn = new NpgsqlConnection(AdminConnectionString))
        {
            await conn.OpenAsync();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = $"""
                DO $$
                BEGIN
                    IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = 'app') THEN
                        CREATE ROLE app LOGIN PASSWORD '{AppPassword}' NOSUPERUSER NOBYPASSRLS;
                    END IF;
                END $$;

                GRANT CONNECT ON DATABASE construction_core_test TO app;
                CREATE SCHEMA IF NOT EXISTS core;
                CREATE SCHEMA IF NOT EXISTS platform;
                GRANT USAGE ON SCHEMA core, platform TO app;
                ALTER DEFAULT PRIVILEGES IN SCHEMA core GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO app;
                ALTER DEFAULT PRIVILEGES IN SCHEMA core GRANT USAGE, SELECT ON SEQUENCES TO app;
                """;
            await cmd.ExecuteNonQueryAsync();
        }

        // Core services write their events to platform.outbox, so the platform schema is needed too.
        var platformOptions = new DbContextOptionsBuilder<Construction.Platform.Infrastructure.Persistence.PlatformDbContext>()
            .UseNpgsql(
                AdminConnectionString,
                n => n.MigrationsHistoryTable(
                    "__ef_migrations_history",
                    Construction.Platform.Infrastructure.Persistence.PlatformDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .Options;
        await using (var platformCtx = new Construction.Platform.Infrastructure.Persistence.PlatformDbContext(
            platformOptions, new SettableTenantContext()))
        {
            await platformCtx.Database.MigrateAsync();
        }

        // Apply EF Core migrations as owner (postgres)
        var adminOptions = new DbContextOptionsBuilder<CoreDbContext>()
            .UseNpgsql(
                AdminConnectionString,
                n => n.MigrationsHistoryTable("__ef_migrations_history", CoreDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .Options;

        await using var migrateCtx = new CoreDbContext(adminOptions, new SettableTenantContext());
        await migrateCtx.Database.MigrateAsync();

        // Ensure 'app' has table privileges on migrated tables
        await using (var conn = new NpgsqlConnection(AdminConnectionString))
        {
            await conn.OpenAsync();
            await using var grantCmd = conn.CreateCommand();
            grantCmd.CommandText = "GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA core, platform TO app; "
                + "GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA platform TO app;";
            await grantCmd.ExecuteNonQueryAsync();
        }
    }

    public async Task DisposeAsync()
    {
        if (Container is not null)
        {
            await Container.DisposeAsync();
        }
    }
}

public sealed class CorePersistenceIntegrationTests(CorePostgresFixture fixture)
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

    private static IServiceScope OpenTenantScope(
        ServiceProvider provider,
        TenantId tenantId,
        out CoreDbContext db,
        Guid? userId = null)
    {
        var scope = provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenantId);
        if (userId.HasValue)
        {
            scope.ServiceProvider.GetRequiredService<TestUserContext>().SetUser(userId.Value);
        }

        db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        return scope;
    }

    private static Project NewReadyProject(
        TenantId tenantId,
        string code,
        Guid? clientPartyId = null,
        DateOnly? start = null,
        DateOnly? end = null)
    {
        return Project.Create(
            Guid.NewGuid(),
            tenantId,
            code,
            $"مشروع {code}",
            ProjectType.Commercial,
            "SAR",
            nameEn: $"Project {code}",
            clientPartyId: clientPartyId,
            plannedStartDate: start ?? new DateOnly(2026, 1, 1),
            plannedEndDate: end ?? new DateOnly(2026, 12, 31));
    }

    // 1) Migration applies from scratch; tables and RLS policies exist
    [DockerFact]
    public async Task Migration_AppliesFromScratch_AndEnablesRlsPolicies()
    {
        await using var conn = new NpgsqlConnection(fixture.AdminConnectionString);
        await conn.OpenAsync();

        await using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = """
                SELECT c.relname, c.relrowsecurity, c.relforcerowsecurity
                FROM pg_class c
                JOIN pg_namespace n ON n.oid = c.relnamespace
                WHERE n.nspname = 'core' AND c.relname IN ('projects', 'work_packages')
                ORDER BY c.relname;
                """;
            await using var reader = await cmd.ExecuteReaderAsync();

            var rows = new List<(string Name, bool Rls, bool ForceRls)>();
            while (await reader.ReadAsync())
            {
                rows.Add((reader.GetString(0), reader.GetBoolean(1), reader.GetBoolean(2)));
            }

            Assert.Equal(2, rows.Count);
            Assert.All(rows, r =>
            {
                Assert.True(r.Rls);
                Assert.True(r.ForceRls);
            });
        }

        await using (var policyCmd = conn.CreateCommand())
        {
            policyCmd.CommandText = """
                SELECT tablename, policyname, cmd, roles
                FROM pg_policies
                WHERE schemaname = 'core' AND tablename IN ('projects', 'work_packages')
                ORDER BY tablename;
                """;
            await using var reader = await policyCmd.ExecuteReaderAsync();

            var policies = new List<(string Table, string Policy, string Cmd, string[] Roles)>();
            while (await reader.ReadAsync())
            {
                policies.Add((reader.GetString(0), reader.GetString(1), reader.GetString(2), (string[])reader.GetValue(3)));
            }

            Assert.Equal(2, policies.Count);
            Assert.Equal("ti_core_projects", policies[0].Policy);
            Assert.Equal("ALL", policies[0].Cmd);
            Assert.Contains("app", policies[0].Roles);

            Assert.Equal("ti_core_work_packages", policies[1].Policy);
            Assert.Equal("ALL", policies[1].Cmd);
            Assert.Contains("app", policies[1].Roles);
        }
    }

    // 2) Round-trip: Project & WorkPackage saved and read back with exact values
    [DockerFact]
    public async Task RoundTrip_SavesAndReadsProjectAndWorkPackage_WithExactValues()
    {
        await using var provider = BuildAppServiceProvider();
        var tenantId = TenantId.New();
        var clientParty = TestParties.New(tenantId);
        var clientId = clientParty.Id;
        var tradeId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();
        var responsibleId = Guid.NewGuid();
        var activatedAt = new DateTimeOffset(2026, 2, 1, 8, 30, 0, TimeSpan.Zero);

        var project = NewReadyProject(
            tenantId,
            $"PRJ-RT-{Guid.NewGuid():N}"[..16],
            clientPartyId: clientId,
            start: new DateOnly(2026, 2, 1),
            end: new DateOnly(2026, 11, 30));
        project.Activate(new DateOnly(2026, 2, 1), activatedAt);

        var wp = WorkPackage.Create(
            Guid.NewGuid(),
            tenantId,
            project.Id,
            project.Status,
            tradeId,
            "WP-01",
            "أعمال الخرسانة",
            "Concrete Works",
            ProgressMethod.Quantity,
            isTimeRelated: false,
            zoneId: zoneId,
            defaultUnitCode: "M3",
            responsibleUserId: responsibleId);
        wp.Hold("Waiting on lab test");

        using (OpenTenantScope(provider, tenantId, out var db))
        {
            var zone = ProjectZone.Create(
                zoneId, tenantId, project.Id, "ZN-RT", "منطقة الاختبار", ZoneType.Building, "/ZN-RT", 1, 1);
            db.Parties.Add(clientParty);
            await db.SaveChangesAsync();
            db.Projects.Add(project);
            db.Zones.Add(zone);
            db.WorkPackages.Add(wp);
            await db.SaveChangesAsync();
        }

        using (OpenTenantScope(provider, tenantId, out var db))
        {
            var loadedProject = await db.Projects.AsNoTracking().SingleAsync(p => p.Id == project.Id);
            Assert.Equal(project.Code, loadedProject.Code);
            Assert.Equal(project.NameAr, loadedProject.NameAr);
            Assert.Equal(project.NameEn, loadedProject.NameEn);
            Assert.Equal(ProjectType.Commercial, loadedProject.ProjectType);
            Assert.Equal(ProjectStatus.Active, loadedProject.Status);
            Assert.Equal("SAR", loadedProject.ContractCurrency);
            Assert.Equal(clientId, loadedProject.ClientPartyId);
            Assert.Equal(new DateOnly(2026, 2, 1), loadedProject.PlannedStartDate);
            Assert.Equal(new DateOnly(2026, 11, 30), loadedProject.PlannedEndDate);
            Assert.Equal(new DateOnly(2026, 2, 1), loadedProject.ActualStartDate);
            Assert.Equal(activatedAt, loadedProject.ActivatedAt);
            Assert.Equal(ProjectOriginType.Manual, loadedProject.OriginType);

            var loadedWp = await db.WorkPackages.AsNoTracking().SingleAsync(w => w.Id == wp.Id);
            Assert.Equal(project.Id, loadedWp.ProjectId);
            Assert.Equal(tradeId, loadedWp.TradeId);
            Assert.Equal(zoneId, loadedWp.ZoneId);
            Assert.Equal("WP-01", loadedWp.Code);
            Assert.Equal("أعمال الخرسانة", loadedWp.NameAr);
            Assert.Equal("Concrete Works", loadedWp.NameEn);
            Assert.Equal(ProgressMethod.Quantity, loadedWp.ProgressMethod);
            Assert.Equal("M3", loadedWp.DefaultUnitCode);
            Assert.False(loadedWp.IsTimeRelated);
            Assert.Equal(responsibleId, loadedWp.ResponsibleUserId);
            Assert.Equal(WorkPackageStatus.OnHold, loadedWp.Status);
        }
    }

    // 3) Tenant isolation: Tenant A's data is invisible to Tenant B via both EF and raw SQL (RLS)
    [DockerFact]
    public async Task TenantIsolation_TenantBCannotSeeTenantAData_ViaEfOrRawSql()
    {
        await using var provider = BuildAppServiceProvider();
        var tenantA = TenantId.New();
        var tenantB = TenantId.New();

        var projectA = NewReadyProject(tenantA, $"PRJ-ISO-{Guid.NewGuid():N}"[..16]);
        var wpA = WorkPackage.Create(
            Guid.NewGuid(), tenantA, projectA.Id, projectA.Status,
            Guid.NewGuid(), "WP-ISO", "بند", "Package",
            ProgressMethod.Stage, isTimeRelated: false);

        using (OpenTenantScope(provider, tenantA, out var db))
        {
            db.Projects.Add(projectA);
            db.WorkPackages.Add(wpA);
            await db.SaveChangesAsync();
        }

        using (OpenTenantScope(provider, tenantB, out var db))
        {
            // EF query (query filter + RLS)
            Assert.Empty(await db.Projects.Where(p => p.Id == projectA.Id).ToListAsync());
            Assert.Empty(await db.WorkPackages.Where(w => w.Id == wpA.Id).ToListAsync());

            // Raw SQL under 'app' role (bypasses EF query filter, proves PostgreSQL RLS itself)
            await db.Database.OpenConnectionAsync();
            try
            {
                var conn = db.Database.GetDbConnection();
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT COUNT(*) FROM core.projects WHERE id = @id;";
                AddParam(cmd, "id", projectA.Id);

                var count = Convert.ToInt64(await cmd.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
                Assert.Equal(0, count);
            }
            finally
            {
                await db.Database.CloseConnectionAsync();
            }
        }
    }

    // 4) WITH CHECK: Inserting a row with a different tenant_id under 'app' role fails with 42501
    [DockerFact]
    public async Task RlsWithCheck_InsertWithMismatchedTenantId_FailsWith42501()
    {
        await using var provider = BuildAppServiceProvider();
        var tenantA = TenantId.New();
        var tenantB = TenantId.New();

        using var scope = OpenTenantScope(provider, tenantA, out var db);
        await db.Database.OpenConnectionAsync();
        try
        {
            var conn = db.Database.GetDbConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                INSERT INTO core.projects (
                    id, tenant_id, code, name_ar, project_type, status, contract_currency,
                    origin_type, created_at, updated_at)
                VALUES (
                    @id, @tenantB, @code, 'مشروع', 'commercial', 'setup', 'SAR',
                    'manual', now(), now());
                """;

            AddParam(cmd, "id", Guid.NewGuid());
            AddParam(cmd, "tenantB", tenantB.Value);
            AddParam(cmd, "code", $"SPOOF-{Guid.NewGuid():N}"[..16]);

            var ex = await Assert.ThrowsAsync<PostgresException>(() => cmd.ExecuteNonQueryAsync());
            Assert.Equal("42501", ex.SqlState);
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }

    // 5) Project code uniqueness per tenant
    [DockerFact]
    public async Task ProjectCode_UniqueWithinTenant_AllowedAcrossTenants()
    {
        await using var provider = BuildAppServiceProvider();
        var tenantA = TenantId.New();
        var tenantB = TenantId.New();
        var sharedCode = $"PRJ-UQ-{Guid.NewGuid():N}"[..16];

        using (OpenTenantScope(provider, tenantA, out var db))
        {
            db.Projects.Add(NewReadyProject(tenantA, sharedCode));
            await db.SaveChangesAsync();
        }

        // Duplicate within Tenant A fails
        using (OpenTenantScope(provider, tenantA, out var db))
        {
            db.Projects.Add(NewReadyProject(tenantA, sharedCode));
            var ex = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
            var pgEx = Assert.IsType<PostgresException>(ex.InnerException);
            Assert.Equal("23505", pgEx.SqlState);
        }

        // Same code in Tenant B succeeds
        using (OpenTenantScope(provider, tenantB, out var db))
        {
            db.Projects.Add(NewReadyProject(tenantB, sharedCode));
            await db.SaveChangesAsync();
        }
    }

    // 6) Origin uniqueness: multiple manual projects allowed, duplicate tender origin_id rejected
    [DockerFact]
    public async Task ProjectOrigin_MultipleManualAllowed_DuplicateTenderOriginRejected()
    {
        await using var provider = BuildAppServiceProvider();
        var tenantId = TenantId.New();
        var tenderId = Guid.NewGuid();

        using (OpenTenantScope(provider, tenantId, out var db))
        {
            db.Projects.Add(NewReadyProject(tenantId, $"MAN-1-{Guid.NewGuid():N}"[..16]));
            db.Projects.Add(NewReadyProject(tenantId, $"MAN-2-{Guid.NewGuid():N}"[..16]));
            db.Projects.Add(Project.CreateDraft(
                Guid.NewGuid(), tenantId, $"TND-1-{Guid.NewGuid():N}"[..16],
                "مناقصة 1", ProjectType.Infrastructure, "SAR", tenderId));
            await db.SaveChangesAsync();
        }

        using (OpenTenantScope(provider, tenantId, out var db))
        {
            db.Projects.Add(Project.CreateDraft(
                Guid.NewGuid(), tenantId, $"TND-2-{Guid.NewGuid():N}"[..16],
                "مناقصة 2", ProjectType.Infrastructure, "SAR", tenderId));

            var ex = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
            var pgEx = Assert.IsType<PostgresException>(ex.InnerException);
            Assert.Equal("23505", pgEx.SqlState);
        }
    }

    // 7) WorkPackage uniqueness: code per project, top-level (trade, zone) with NULLS NOT DISTINCT, archive frees slot, child WP unrestricted
    [DockerFact]
    public async Task WorkPackageUniqueness_EnforcesCodeAndTopLevelTradeZoneSlot()
    {
        await using var provider = BuildAppServiceProvider();
        var tenantId = TenantId.New();
        var project = NewReadyProject(tenantId, $"PRJ-WP-{Guid.NewGuid():N}"[..16]);
        var tradeId = Guid.NewGuid();

        var topNullZone = WorkPackage.Create(
            Guid.NewGuid(), tenantId, project.Id, project.Status,
            tradeId, "WP-01", "بند رئيسي", "Top Null Zone",
            ProgressMethod.Quantity, isTimeRelated: false, zoneId: null);

        var dupZone = ProjectZone.Create(
            Guid.NewGuid(), tenantId, project.Id, "ZN-WP-DUP", "منطقة", ZoneType.Building, "/ZN-WP-DUP", 1, 1);

        using (OpenTenantScope(provider, tenantId, out var db))
        {
            db.Projects.Add(project);
            db.Zones.Add(dupZone);
            db.WorkPackages.Add(topNullZone);
            await db.SaveChangesAsync();
        }

        // Duplicate code in same project fails
        using (OpenTenantScope(provider, tenantId, out var db))
        {
            db.WorkPackages.Add(WorkPackage.Create(
                Guid.NewGuid(), tenantId, project.Id, project.Status,
                Guid.NewGuid(), "WP-01", "مكرر", "Dup Code",
                ProgressMethod.Milestone, isTimeRelated: false, zoneId: dupZone.Id));

            var ex = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
            Assert.Equal("23505", Assert.IsType<PostgresException>(ex.InnerException).SqlState);
        }

        // Duplicate top-level (trade, NULL zone) fails due to NULLS NOT DISTINCT
        using (OpenTenantScope(provider, tenantId, out var db))
        {
            db.WorkPackages.Add(WorkPackage.Create(
                Guid.NewGuid(), tenantId, project.Id, project.Status,
                tradeId, "WP-02", "تخصص مكرر", "Dup Null Zone",
                ProgressMethod.Quantity, isTimeRelated: false, zoneId: null));

            var ex = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
            Assert.Equal("23505", Assert.IsType<PostgresException>(ex.InnerException).SqlState);
        }

        // Child WP (parent_id != null) with same (trade, NULL zone) is NOT restricted
        using (OpenTenantScope(provider, tenantId, out var db))
        {
            db.WorkPackages.Add(WorkPackage.Create(
                Guid.NewGuid(), tenantId, project.Id, project.Status,
                tradeId, "WP-01-A", "بند فرعي", "Child WP",
                ProgressMethod.Quantity, isTimeRelated: false, zoneId: null, parentId: topNullZone.Id));
            await db.SaveChangesAsync();
        }

        // Archive the first top-level WP, then a new top-level WP in the same (trade, NULL zone) slot succeeds
        using (OpenTenantScope(provider, tenantId, out var db))
        {
            var tracked = await db.WorkPackages.SingleAsync(w => w.Id == topNullZone.Id);
            tracked.Archive();
            await db.SaveChangesAsync();

            db.WorkPackages.Add(WorkPackage.Create(
                Guid.NewGuid(), tenantId, project.Id, project.Status,
                tradeId, "WP-03", "بديل", "Replacement Top WP",
                ProgressMethod.Quantity, isTimeRelated: false, zoneId: null));
            await db.SaveChangesAsync();
        }
    }

    // 8) Check constraints: invalid status and planned_end_date < planned_start_date rejected by DB
    [DockerFact]
    public async Task CheckConstraints_InvalidStatusAndInvalidPlannedDates_RejectedByPostgres()
    {
        await using var provider = BuildAppServiceProvider();
        var tenantId = TenantId.New();

        using var scope = OpenTenantScope(provider, tenantId, out var db);
        await db.Database.OpenConnectionAsync();
        try
        {
            var conn = db.Database.GetDbConnection();

            await using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = """
                    INSERT INTO core.projects (
                        id, tenant_id, code, name_ar, project_type, status, contract_currency,
                        origin_type, created_at, updated_at)
                    VALUES (
                        @id, @t, @code, 'مشروع', 'commercial', 'bad_status', 'SAR',
                        'manual', now(), now());
                    """;
                AddParam(cmd, "id", Guid.NewGuid());
                AddParam(cmd, "t", tenantId.Value);
                AddParam(cmd, "code", $"CHK-S-{Guid.NewGuid():N}"[..16]);

                var ex = await Assert.ThrowsAsync<PostgresException>(() => cmd.ExecuteNonQueryAsync());
                Assert.Equal("23514", ex.SqlState);
            }

            await using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = """
                    INSERT INTO core.projects (
                        id, tenant_id, code, name_ar, project_type, status, contract_currency,
                        origin_type, planned_start_date, planned_end_date, created_at, updated_at)
                    VALUES (
                        @id, @t, @code, 'مشروع', 'commercial', 'setup', 'SAR',
                        'manual', '2026-06-01'::date, '2026-05-01'::date, now(), now());
                    """;
                AddParam(cmd, "id", Guid.NewGuid());
                AddParam(cmd, "t", tenantId.Value);
                AddParam(cmd, "code", $"CHK-D-{Guid.NewGuid():N}"[..16]);

                var ex = await Assert.ThrowsAsync<PostgresException>(() => cmd.ExecuteNonQueryAsync());
                Assert.Equal("23514", ex.SqlState);
            }
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }

    // 9) Composite FK: WorkPackage cannot reference a Project belonging to another tenant
    [DockerFact]
    public async Task CompositeForeignKey_WorkPackageReferencingOtherTenantsProject_Fails()
    {
        await using var provider = BuildAppServiceProvider();
        var tenantA = TenantId.New();
        var tenantB = TenantId.New();

        var projectA = NewReadyProject(tenantA, $"PRJ-FK-{Guid.NewGuid():N}"[..16]);

        using (OpenTenantScope(provider, tenantA, out var db))
        {
            db.Projects.Add(projectA);
            await db.SaveChangesAsync();
        }

        // Tenant B tries to create a WorkPackage pointing to Project A's ID
        using (OpenTenantScope(provider, tenantB, out var db))
        {
            var wp = WorkPackage.Create(
                Guid.NewGuid(),
                tenantB,
                projectA.Id,
                ProjectStatus.Setup,
                Guid.NewGuid(),
                "WP-CROSS",
                "بند",
                "Cross Tenant WP",
                ProgressMethod.Stage,
                isTimeRelated: false);

            db.WorkPackages.Add(wp);
            var ex = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
            var pgEx = Assert.IsType<PostgresException>(ex.InnerException);
            Assert.Equal("23503", pgEx.SqlState);
            Assert.Equal("fk_work_packages_projects_tenant_id_project_id", pgEx.ConstraintName);
        }
    }

    // 10) Interceptors: Audit fields populated on add; modifying another tenant's entity rejected
    [DockerFact]
    public async Task Interceptors_StampAuditFields_AndRejectCrossTenantMutation()
    {
        await using var provider = BuildAppServiceProvider();
        var tenantA = TenantId.New();
        var tenantB = TenantId.New();
        var userId = Guid.NewGuid();

        var project = NewReadyProject(tenantA, $"PRJ-AUD-{Guid.NewGuid():N}"[..16]);

        using (OpenTenantScope(provider, tenantA, out var db, userId))
        {
            db.Projects.Add(project);
            await db.SaveChangesAsync();

            Assert.NotEqual(default, project.CreatedAt);
            Assert.Equal(userId, project.CreatedBy);
            Assert.Equal(userId, project.UpdatedBy);
        }

        // Attempting to modify Tenant A's entity while active tenant is Tenant B is rejected
        using (OpenTenantScope(provider, tenantB, out var db, userId))
        {
            db.Projects.Attach(project);
            project.Cancel();
            db.Entry(project).State = EntityState.Modified;

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
            Assert.Contains("Tenant mismatch", ex.Message, StringComparison.Ordinal);
        }
    }

    private static void AddParam(System.Data.Common.DbCommand cmd, string name, object value)
    {
        var p = cmd.CreateParameter();
        p.ParameterName = name;
        p.Value = value;
        cmd.Parameters.Add(p);
    }

    private sealed class TestUserContext : IUserContext
    {
        private Guid? _userId;

        public bool IsAuthenticated => _userId.HasValue;
        public Guid? UserId => _userId;

        public void SetUser(Guid userId) => _userId = userId;
    }
}
