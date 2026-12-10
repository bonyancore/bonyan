using System.Globalization;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Persistence;
using Construction.Persistence.Interceptors;
using Construction.Persistence.Tenancy;
using Construction.Platform.Contracts;
using Construction.Platform.Contracts.Entitlements;
using Construction.Platform.Core.Application.Entitlements;
using Construction.Platform.Core.Domain.Entitlements;
using Construction.Platform.Infrastructure.Entitlements;
using Construction.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;

namespace Construction.Platform.Domain.Tests.Infrastructure.Entitlements;

/// <summary>
/// Live PostgreSQL 17 integration tests for PLT-110:
/// - Migration + EF model snapshot consistency (zero pending model changes)
/// - Idempotent Release 1 catalogue seed (6 sections, 10 modules, 30 plan defaults)
/// - Existing-tenant backfill from plan defaults + initial history rows
/// - Seeded platform.entitlement.read permission + tenant_admin/owner_executive grants
/// - RLS isolation on tenant_module_entitlements and entitlement_history
/// - Least-privilege app role (read-only catalogue, no DELETE on entitlements, append-only history)
/// - Runtime EntitlementService (fail-closed, Cairo timezone expiry -> ReadOnly, CheckLimitAsync,
///   transactional mutation + entitlements_version bump + outbox event + post-commit cache invalidation)
/// </summary>
public sealed class LivePostgreSqlEntitlementTests : IAsyncLifetime
{
    private const string AppPassword = "app_dev_pw";

    private sealed class MutableClock(DateTimeOffset utcNow) : IClock
    {
        public DateTimeOffset UtcNow { get; set; } = utcNow;
    }

    private PostgreSqlContainer? _container;
    private string _adminConnStr = default!;
    private string _appConnStr = default!;

    private readonly Guid _starterTenantId = Ids.New();
    private readonly Guid _growthTenantId = Ids.New();

    public async Task InitializeAsync()
    {
        _container = new PostgreSqlBuilder("postgres:17-alpine")
            .WithDatabase("bonyan_plt110_pg")
            .WithUsername("postgres")
            .WithPassword("postgres")
            .Build();

        await _container.StartAsync();
        _adminConnStr = _container.GetConnectionString();

        await using (var conn = new NpgsqlConnection(_adminConnStr))
        {
            await conn.OpenAsync();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = $"""
                CREATE EXTENSION IF NOT EXISTS citext SCHEMA public;
                DO $$
                BEGIN
                    IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = 'app') THEN
                        CREATE ROLE app LOGIN PASSWORD '{AppPassword}' NOSUPERUSER NOBYPASSRLS;
                    END IF;
                END $$;
                GRANT CONNECT ON DATABASE bonyan_plt110_pg TO app;
                CREATE SCHEMA IF NOT EXISTS platform;
                GRANT USAGE ON SCHEMA platform TO app;
                """;
            await cmd.ExecuteNonQueryAsync();
            NpgsqlConnection.ClearPool(conn);
        }

        _appConnStr = new NpgsqlConnectionStringBuilder(_adminConnStr)
        {
            Username = "app",
            Password = AppPassword
        }.ConnectionString;

        // 1. Migrate up to the migration BEFORE PLT-110 so we can seed existing tenants and test backfill!
        await using (var preCtx = CreateAdminDbContext())
        {
            var migrator = preCtx.GetService<IMigrator>();
            await migrator.MigrateAsync("20261203120000_AddProjectMembers");
        }

        // 2. Insert two pre-existing tenants (starter + growth) and their system roles before PLT-110 runs
        await using (var conn = new NpgsqlConnection(_adminConnStr))
        {
            await conn.OpenAsync();
            await using var seedCmd = conn.CreateCommand();
            seedCmd.CommandText = $"""
                INSERT INTO platform.tenants (id, code, name_ar, name_en, status, plan_code, base_currency, time_zone, default_locale, country_code, permissions_version)
                VALUES
                    ('{_starterTenantId}', 'starter-co', 'شركة البداية', 'Starter Co', 'active', 'starter', 'EGP', 'Africa/Cairo', 'ar', 'EG', 1),
                    ('{_growthTenantId}', 'growth-co', 'شركة النمو', 'Growth Co', 'active', 'growth', 'EGP', 'Africa/Cairo', 'ar', 'EG', 1);

                INSERT INTO platform.roles (id, tenant_id, code, name_ar, name_en, description, kind, audience, is_assignable, created_at, updated_at)
                VALUES
                    (gen_random_uuid(), '{_starterTenantId}', 'tenant_admin', 'مدير النظام', 'Tenant Admin', 'Admin', 'system', 'internal', true, now(), now()),
                    (gen_random_uuid(), '{_starterTenantId}', 'owner_executive', 'المالك', 'Owner', 'Owner', 'system', 'internal', true, now(), now());
                """;
            await seedCmd.ExecuteNonQueryAsync();
        }

        // 3. Now apply PLT-110 migration
        await using (var ctx = CreateAdminDbContext())
        {
            await ctx.Database.MigrateAsync();
        }

        // 4. Grant baseline privileges for pre-PLT-110 tables needed by EntitlementService (tenants + outbox)
        //    while keeping PLT-110 tables strictly at the privileges granted by the PLT-110 migration itself!
        await using (var conn = new NpgsqlConnection(_adminConnStr))
        {
            await conn.OpenAsync();
            await using var grantCmd = conn.CreateCommand();
            grantCmd.CommandText = """
                GRANT SELECT, UPDATE ON TABLE platform.tenants TO app;
                GRANT SELECT, INSERT ON TABLE platform.outbox TO app;
                """;
            await grantCmd.ExecuteNonQueryAsync();
        }
    }

    public async Task DisposeAsync()
    {
        if (_container is not null)
        {
            await _container.DisposeAsync();
        }
    }

    private PlatformDbContext CreateAdminDbContext()
    {
        var opts = new DbContextOptionsBuilder<PlatformDbContext>()
            .UseNpgsql(_adminConnStr, n => n.MigrationsHistoryTable("__ef_migrations_history", PlatformDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .Options;
        return new PlatformDbContext(opts, new SettableTenantContext());
    }

    private PlatformDbContext CreateAppDbContext(ITenantContext tenantContext)
    {
        var opts = new DbContextOptionsBuilder<PlatformDbContext>()
            .UseNpgsql(_appConnStr, n => n.MigrationsHistoryTable("__ef_migrations_history", PlatformDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .AddInterceptors(
                new TenantSessionInterceptor(tenantContext),
                new TenantTransactionInterceptor(tenantContext))
            .Options;
        return new PlatformDbContext(opts, tenantContext);
    }

    [Fact]
    public async Task Migration_HasNoPendingModelChanges_SeedsCatalog_BackfillsExistingTenants_AndSeedsPermission()
    {
        await using var ctx = CreateAdminDbContext();

        // 1. EF model snapshot matches DbContext cleanly
        Assert.False(ctx.Database.HasPendingModelChanges());

        // 2. Global catalogue counts: 6 sections, 10 R1 modules, 30 plan defaults
        Assert.Equal(6, await ctx.SectionCatalog.CountAsync());
        Assert.Equal(10, await ctx.ModuleCatalog.CountAsync());
        Assert.Equal(30, await ctx.PlanModuleDefaults.CountAsync());

        // 3. Existing-tenant backfill counts: starter = 8, growth = 10
        var starterIdVo = TenantId.From(_starterTenantId);
        var growthIdVo = TenantId.From(_growthTenantId);

        var starterEntitlements = await ctx.TenantModuleEntitlements
            .IgnoreQueryFilters()
            .Where(e => e.TenantId == starterIdVo)
            .ToListAsync();
        Assert.Equal(8, starterEntitlements.Count);
        Assert.DoesNotContain(starterEntitlements, e => e.ModuleCode == "sourcing");
        Assert.DoesNotContain(starterEntitlements, e => e.ModuleCode == "cash");
        Assert.All(starterEntitlements, e =>
        {
            Assert.Equal(EntitlementSource.Plan, e.Source);
            Assert.Equal(EntitlementStatus.Active, e.Status);
            Assert.Equal("starter", e.PlanCode);
        });

        var starterHistoryCount = await ctx.EntitlementHistory
            .IgnoreQueryFilters()
            .CountAsync(h => h.TenantId == starterIdVo);
        Assert.Equal(8, starterHistoryCount);

        var growthEntitlements = await ctx.TenantModuleEntitlements
            .IgnoreQueryFilters()
            .Where(e => e.TenantId == growthIdVo)
            .ToListAsync();
        Assert.Equal(10, growthEntitlements.Count);
        Assert.Contains(growthEntitlements, e => e.ModuleCode == "sourcing");
        Assert.Contains(growthEntitlements, e => e.ModuleCode == "cash");

        // 4. platform.entitlement.read permission seeded + granted to tenant_admin and owner_executive
        var perm = await ctx.Permissions.SingleOrDefaultAsync(p => p.Code == "platform.entitlement.read");
        Assert.NotNull(perm);

        var grantedRoleCodes = await (
            from rp in ctx.RolePermissions.IgnoreQueryFilters()
            join r in ctx.Roles.IgnoreQueryFilters() on rp.RoleId equals r.Id
            where rp.TenantId == starterIdVo && rp.PermissionId == perm!.Id
            select r.Code
        ).ToListAsync();
        Assert.Contains("tenant_admin", grantedRoleCodes);
        Assert.Contains("owner_executive", grantedRoleCodes);
    }

    [Fact]
    public async Task AppRole_EnforcesRlsIsolation_ReadOnlyCatalog_NoDeleteOnEntitlements_AndAppendOnlyHistory()
    {
        // 1. RLS isolation as app role
        await using (var conn = new NpgsqlConnection(_appConnStr))
        {
            await conn.OpenAsync();

            await using var setStarter = new NpgsqlCommand($"SELECT set_config('app.tenant_id', '{_starterTenantId}', false);", conn);
            await setStarter.ExecuteNonQueryAsync();

            await using var countCmd = new NpgsqlCommand("SELECT count(*) FROM platform.tenant_module_entitlements;", conn);
            var visibleCount = Convert.ToInt64(await countCmd.ExecuteScalarAsync(), CultureInfo.InvariantCulture);
            Assert.Equal(8L, visibleCount);

            await using var crossCmd = new NpgsqlCommand(
                $"SELECT count(*) FROM platform.tenant_module_entitlements WHERE tenant_id = '{_growthTenantId}';", conn);
            Assert.Equal(0L, Convert.ToInt64(await crossCmd.ExecuteScalarAsync(), CultureInfo.InvariantCulture));

            // 2. Read-only global catalogue (INSERT rejected with 42501)
            var catEx = await Assert.ThrowsAsync<PostgresException>(async () =>
            {
                await using var cmd = new NpgsqlCommand(
                    "INSERT INTO platform.section_catalog (code, name_ar, name_en, sort_order) VALUES ('x', 'x', 'x', 99);", conn);
                await cmd.ExecuteNonQueryAsync();
            });
            Assert.Equal("42501", catEx.SqlState);

            // 3. No DELETE on tenant_module_entitlements
            var delEntEx = await Assert.ThrowsAsync<PostgresException>(async () =>
            {
                await using var cmd = new NpgsqlCommand("DELETE FROM platform.tenant_module_entitlements;", conn);
                await cmd.ExecuteNonQueryAsync();
            });
            Assert.Equal("42501", delEntEx.SqlState);

            // 4. Append-only entitlement_history (no UPDATE, no DELETE)
            var updHistEx = await Assert.ThrowsAsync<PostgresException>(async () =>
            {
                await using var cmd = new NpgsqlCommand("UPDATE platform.entitlement_history SET reason = 'tamper';", conn);
                await cmd.ExecuteNonQueryAsync();
            });
            Assert.Equal("42501", updHistEx.SqlState);

            var delHistEx = await Assert.ThrowsAsync<PostgresException>(async () =>
            {
                await using var cmd = new NpgsqlCommand("DELETE FROM platform.entitlement_history;", conn);
                await cmd.ExecuteNonQueryAsync();
            });
            Assert.Equal("42501", delHistEx.SqlState);
        }

        // 5. Cross-tenant entitlement_history reference MUST be rejected by composite FK (tenant_id, entitlement_id)
        await using (var adminConn = new NpgsqlConnection(_adminConnStr))
        {
            await adminConn.OpenAsync();
            Guid starterEntitlementId;
            await using (var getIdCmd = new NpgsqlCommand(
                             $"SELECT id FROM platform.tenant_module_entitlements WHERE tenant_id = '{_starterTenantId}' LIMIT 1;",
                             adminConn))
            {
                starterEntitlementId = (Guid)(await getIdCmd.ExecuteScalarAsync())!;
            }

            var fkEx = await Assert.ThrowsAsync<PostgresException>(async () =>
            {
                await using var badHistoryCmd = new NpgsqlCommand(
                    $"""
                     INSERT INTO platform.entitlement_history (
                         id, tenant_id, entitlement_id, module_code, previous_status, new_status,
                         source, plan_code, starts_on, ends_on, changed_by_operator_id, reason, at
                     )
                     VALUES (
                         gen_random_uuid(), '{_growthTenantId}', '{starterEntitlementId}', 'core',
                         NULL, 'active', 'plan', 'growth', CURRENT_DATE, NULL, NULL, 'cross-tenant-attack', now()
                     );
                     """,
                    adminConn);
                await badHistoryCmd.ExecuteNonQueryAsync();
            });
            Assert.Equal("23503", fkEx.SqlState);
        }
    }

    [Fact]
    public async Task EntitlementService_FailClosed_Expiry_DependencyValidation_VersionBump_Outbox_AndCacheInvalidation()
    {
        var baseDate = DateOnly.FromDateTime(DateTime.UtcNow);
        var clock = new MutableClock(new DateTimeOffset(baseDate.Year, baseDate.Month, baseDate.Day, 10, 0, 0, TimeSpan.Zero));
        var tenantCtx = new SettableTenantContext();
        using var cache = new MemoryCache(new MemoryCacheOptions());
        await using var db = CreateAppDbContext(tenantCtx);
        var outbox = new EfOutboxWriter(db, tenantCtx);
        var service = new EntitlementService(db, cache, tenantCtx, outbox, clock, NullLogger<EntitlementService>.Instance);

        var initialSnapshot = await service.GetSnapshotAsync(_starterTenantId);
        var initialVersion = initialSnapshot.Version;

        // 1. Starter tenant: sourcing is NOT enabled (fails closed, no plan fallback)
        Assert.Equal(EffectiveEntitlementStatus.NotEnabled, await service.GetModuleStatusAsync(_starterTenantId, "sourcing"));
        Assert.False(await service.IsEnabledAsync(_starterTenantId, "sourcing"));
        Assert.Equal(EffectiveEntitlementStatus.Active, await service.GetModuleStatusAsync(_starterTenantId, "procurement"));

        // 2. Grant sourcing (trial ending tomorrow) -> succeeds (procurement is active), bumps version, writes history + outbox, invalidates cache
        var grantResult = await service.GrantOrUpdateAsync(new GrantOrUpdateEntitlementCommand(
            TenantId: _starterTenantId,
            ModuleCode: "sourcing",
            Source: EntitlementSource.Trial,
            PlanCode: null,
            Status: EntitlementStatus.Trial,
            StartsOn: baseDate,
            EndsOn: baseDate.AddDays(1),
            LimitsOverrideJson: "{\"max_rfqs\": 10}",
            Reason: "30-day trial"));

        Assert.True(grantResult.IsSuccess);
        Assert.Equal(initialVersion + 1, grantResult.Value.EntitlementsVersion);

        // Cache was invalidated post-commit -> immediately visible as Trial
        Assert.Equal(EffectiveEntitlementStatus.Trial, await service.GetModuleStatusAsync(_starterTenantId, "sourcing"));
        Assert.True(await service.IsEnabledAsync(_starterTenantId, "sourcing"));

        // Subscription usage limits are unlimited for active/trial modules (PLT-111)
        var unlimitedCheck = await service.CheckLimitAsync(_starterTenantId, "max_rfqs", 10m);
        Assert.Equal(LimitCheckStatus.Allowed, unlimitedCheck.Status);
        Assert.Null(unlimitedCheck.Limit);

        // 3. BR-CTL-02: Cannot suspend procurement while sourcing is active/trial
        var blockedDisable = await service.TransitionStatusAsync(new TransitionEntitlementStatusCommand(
            _starterTenantId, "procurement", EntitlementStatus.Suspended, null, "test"));
        Assert.True(blockedDisable.IsFailure);
        Assert.Equal(PlatformErrorCodes.DependencyMissing, blockedDisable.Error.Code);

        // 4. BR-CTL-01: Cannot suspend foundation module core
        var blockedFoundation = await service.TransitionStatusAsync(new TransitionEntitlementStatusCommand(
            _starterTenantId, "core", EntitlementStatus.Suspended, null, "test"));
        Assert.True(blockedFoundation.IsFailure);
        Assert.Equal(PlatformErrorCodes.FoundationModuleImmutable, blockedFoundation.Error.Code);

        // 5. Outbox contains platform.entitlement.changed.v1 event
        await using (var adminDb = CreateAdminDbContext())
        {
            var outboxEvents = await adminDb.Outbox
                .Where(o => o.TenantId == _starterTenantId && o.Type == EntitlementChangedEvent.EventTypeName)
                .ToListAsync();
            Assert.Single(outboxEvents);
        }

        // 6. Advance clock past Cairo midnight after EndsOn (next day 22:30 UTC == day+2 00:30 Cairo)
        //    -> expired trial becomes ReadOnly automatically even without sweeper!
        var nextDay = baseDate.AddDays(1);
        clock.UtcNow = new DateTimeOffset(nextDay.Year, nextDay.Month, nextDay.Day, 22, 30, 0, TimeSpan.Zero);
        Assert.Equal(EffectiveEntitlementStatus.ReadOnly, await service.GetModuleStatusAsync(_starterTenantId, "sourcing"));
        Assert.False(await service.IsEnabledAsync(_starterTenantId, "sourcing"));

        // 7. Update existing sourcing entitlement (trial -> active addon conversion with null limit override, features, contract_ref)
        //    Verify persisted entity and appended history agree 100%, and null override removes numeric limit!
        var convertResult = await service.GrantOrUpdateAsync(new GrantOrUpdateEntitlementCommand(
            TenantId: _starterTenantId,
            ModuleCode: "sourcing",
            Source: EntitlementSource.Addon,
            PlanCode: "growth",
            Status: EntitlementStatus.Active,
            StartsOn: baseDate.AddDays(2), // StartsOn is immutable on existing rows -> stays baseDate
            EndsOn: null,
            LimitsOverrideJson: "{\"max_rfqs\": null}",
            FeaturesAdd: ["rfq.auto_compare"],
            FeaturesRemove: [],
            ContractRef: "CTR-2026-01",
            Reason: "Converted trial to addon"));

        Assert.True(convertResult.IsSuccess);
        Assert.Equal(initialVersion + 2, convertResult.Value.EntitlementsVersion);

        await using (var verifyDb = CreateAdminDbContext())
        {
            var starterIdVo = TenantId.From(_starterTenantId);
            var persisted = await verifyDb.TenantModuleEntitlements
                .IgnoreQueryFilters()
                .AsNoTracking()
                .SingleAsync(e => e.TenantId == starterIdVo && e.ModuleCode == "sourcing");

            Assert.Equal(EntitlementSource.Addon, persisted.Source);
            Assert.Equal("growth", persisted.PlanCode);
            Assert.Equal(EntitlementStatus.Active, persisted.Status);
            Assert.Equal(baseDate, persisted.StartsOn);
            Assert.Null(persisted.EndsOn);
            Assert.Equal("CTR-2026-01", persisted.ContractRef);
            Assert.Equal("Converted trial to addon", persisted.Reason);
            Assert.Contains("rfq.auto_compare", persisted.FeaturesAdd);

            var latestHistory = await verifyDb.EntitlementHistory
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(h => h.TenantId == starterIdVo && h.EntitlementId == persisted.Id)
                .OrderByDescending(h => h.At)
                .FirstAsync();

            Assert.Equal(EntitlementStatus.Trial, latestHistory.PreviousStatus);
            Assert.Equal(persisted.Status, latestHistory.NewStatus);
            Assert.Equal(persisted.Source, latestHistory.Source);
            Assert.Equal(persisted.PlanCode, latestHistory.PlanCode);
            Assert.Equal(persisted.StartsOn, latestHistory.StartsOn);
            Assert.Equal(persisted.EndsOn, latestHistory.EndsOn);
            Assert.Equal(persisted.Reason, latestHistory.Reason);
        }

        // Null override cleared max_rfqs limit -> now Allowed (unlimited); enabled feature visible
        Assert.True(await service.IsEnabledAsync(_starterTenantId, "sourcing", "rfq.auto_compare"));
        var unlimitedAfterNull = await service.CheckLimitAsync(_starterTenantId, "max_rfqs", 500m);
        Assert.Equal(LimitCheckStatus.Allowed, unlimitedAfterNull.Status);
        Assert.True(unlimitedAfterNull.IsAllowed);
        Assert.Null(unlimitedAfterNull.Limit);

        // 8. CheckLimitAsync on unknown tenant fails closed (Unavailable, IsAllowed == false)
        var missingTenantLimit = await service.CheckLimitAsync(Ids.New(), "max_rfqs", 1m);
        Assert.Equal(LimitCheckStatus.Unavailable, missingTenantLimit.Status);
        Assert.False(missingTenantLimit.IsAllowed);
    }
}
