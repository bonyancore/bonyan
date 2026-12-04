using System.Data;
using System.Data.Common;
using System.Globalization;
using System.Text.Json;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Persistence;
using Construction.Persistence.Migrations;
using Construction.Platform.Contracts;
using Construction.Platform.Contracts.Identity;
using Construction.Platform.Core.Application.Approvals;
using Construction.Platform.Core.Application.Audit;
using Construction.Platform.Core.Application.Identity;
using Construction.Platform.Core.Application.Notifications;
using Construction.Platform.Core.Application.Outbox;
using Construction.Platform.Core.Domain.Identity;
using Construction.Platform.Core.Domain.Tenancy;
using Construction.Platform.Infrastructure;
using Construction.Platform.Infrastructure.Application;
using Construction.Platform.Infrastructure.Approvals;
using Construction.Platform.Infrastructure.Audit;
using Construction.Platform.Infrastructure.Identity;
using Construction.Platform.Infrastructure.Jobs.Outbox;
using Construction.Platform.Infrastructure.Notifications;
using Construction.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;

namespace Construction.Platform.Domain.Tests.Infrastructure.Identity;

/// <summary>
/// Live PostgreSQL integration tests for PLT-107 RBAC:
/// - App role read-only hardening on platform.permissions
/// - PostgreSQL RLS tenant isolation on roles, role_permissions, role_limits, user_roles
/// - Composite FK MATCH SIMPLE on assigned_by (NULL allowed, same-tenant allowed, cross-tenant 23503)
/// - Pre-flight reconciliation validation (zero mutations on missing/deprecated template permission)
/// - Full reconciliation lifecycle, custom role preservation, code collision guard, idempotency
/// - Role deletion blocking for active, scheduled, and expired assignments (ON DELETE RESTRICT)
/// - Dual-connection PostgreSQL FOR UPDATE concurrency proof for last tenant_admin
/// - Audit transaction atomicity & permissions_version semantics
/// - PostgresApproverDirectory active role resolution
///
/// Uses Testcontainers when Docker is available; otherwise uses an isolated temporary database on local PostgreSQL
/// (env var BONYAN_TEST_PG_ADMIN_CONN or localhost:5432 postgres) and drops it on dispose.
/// </summary>
public sealed class LivePostgreSqlRbacTests : IAsyncLifetime
{
    private PostgreSqlContainer? _container;
    private string _adminConnStr = default!;
    private string _appConnStr = default!;
    private NpgsqlDataSource _adminDataSource = default!;
    private NpgsqlDataSource _appDataSource = default!;
    private string? _localTempDbName;
    private string? _localServerConnStr;

    public async Task InitializeAsync()
    {
        var customAdminConn = Environment.GetEnvironmentVariable("BONYAN_TEST_PG_ADMIN_CONN");
        if (!string.IsNullOrWhiteSpace(customAdminConn))
        {
            await InitializeOnExistingPostgresAsync(customAdminConn);
        }
        else
        {
            try
            {
                _container = new PostgreSqlBuilder("postgres:17-alpine")
                    .WithDatabase("bonyan_rbac_test")
                    .WithUsername("postgres")
                    .WithPassword("postgres")
                    .Build();
                await _container.StartAsync();
                _adminConnStr = _container.GetConnectionString();
            }
            catch
            {
                _container = null;
                await InitializeOnExistingPostgresAsync("Host=localhost;Port=5432;Database=postgres;Username=postgres;Password=postgres");
            }
        }

        // 1. Provision prerequisite 'app' role (NOSUPERUSER NOBYPASSRLS) and citext extension before building DataSources
        await using (var conn = new NpgsqlConnection(_adminConnStr))
        {
            await conn.OpenAsync();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                CREATE EXTENSION IF NOT EXISTS citext SCHEMA public;
                DO $$
                BEGIN
                    IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = 'app') THEN
                        CREATE ROLE app LOGIN PASSWORD 'app_dev_pw' NOSUPERUSER NOBYPASSRLS;
                    ELSE
                        ALTER ROLE app WITH LOGIN PASSWORD 'app_dev_pw' NOSUPERUSER NOBYPASSRLS;
                    END IF;
                END $$;
                """;
            await cmd.ExecuteNonQueryAsync();
            NpgsqlConnection.ClearPool(conn);
        }

        // 2. Build app connection string targeting the same database
        var builder = new NpgsqlConnectionStringBuilder(_adminConnStr)
        {
            Username = "app",
            Password = "app_dev_pw"
        };
        var appConnStr = builder.ConnectionString;
        _appConnStr = appConnStr;

        // 3. Create fixture-level DataSources after citext exists so Npgsql loads citext OIDs on first open
        _adminDataSource = new NpgsqlDataSourceBuilder(_adminConnStr).Build();
        _appDataSource = new NpgsqlDataSourceBuilder(appConnStr).Build();

        // 4. Apply all Platform EF Core migrations (including 20261125160000_AddRolesAndPermissions)
        await using (var migrateDb = CreateDbContext(_adminDataSource, new AsyncLocalTenantContext()))
        {
            await migrateDb.Database.MigrateAsync();
        }

        // 5. Ensure app role has USAGE/SELECT on tenants & users & audit_log for runtime tests
        // (platform.permissions explicitly remains SELECT-only per migration Step 6!)
        await using (var conn = await _adminDataSource.OpenConnectionAsync())
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                GRANT USAGE ON SCHEMA platform TO app;
                GRANT SELECT, INSERT, UPDATE ON TABLE platform.tenants TO app;
                GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE platform.users TO app;
                GRANT SELECT, INSERT ON TABLE platform.audit_log TO app;
                GRANT SELECT, INSERT, UPDATE ON TABLE platform.outbox TO app;
                GRANT SELECT, INSERT, UPDATE ON TABLE platform.outbox_dead TO app;
                GRANT SELECT ON TABLE platform.notification_templates TO app;
                GRANT SELECT, INSERT, UPDATE ON TABLE platform.notifications TO app;
                GRANT SELECT, INSERT, UPDATE ON TABLE platform.notification_deliveries TO app;
                GRANT SELECT, INSERT, UPDATE ON TABLE platform.notification_preferences TO app;
                """;
            await cmd.ExecuteNonQueryAsync();
        }
    }

    private async Task InitializeOnExistingPostgresAsync(string serverConnStr)
    {
        _localServerConnStr = serverConnStr;
        _localTempDbName = "bonyan_rbac_test_" + Guid.NewGuid().ToString("N")[..12];

        await using (var conn = new NpgsqlConnection(serverConnStr))
        {
            await conn.OpenAsync();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = $"CREATE DATABASE \"{_localTempDbName}\";";
            await cmd.ExecuteNonQueryAsync();
        }

        var dbBuilder = new NpgsqlConnectionStringBuilder(serverConnStr)
        {
            Database = _localTempDbName
        };
        _adminConnStr = dbBuilder.ConnectionString;
    }

    public async Task DisposeAsync()
    {
        if (_appDataSource is not null)
        {
            await _appDataSource.DisposeAsync();
        }

        if (_adminDataSource is not null)
        {
            await _adminDataSource.DisposeAsync();
        }

        if (_container is not null)
        {
            await _container.DisposeAsync();
        }
        else if (_localTempDbName is not null && _localServerConnStr is not null)
        {
            await using var conn = new NpgsqlConnection(_localServerConnStr);
            await conn.OpenAsync();
            await using var terminate = conn.CreateCommand();
            terminate.CommandText = $"""
                SELECT pg_terminate_backend(pid)
                FROM pg_stat_activity
                WHERE datname = '{_localTempDbName}' AND pid <> pg_backend_pid();
                """;
            await terminate.ExecuteNonQueryAsync();

            await using var drop = conn.CreateCommand();
            drop.CommandText = $"DROP DATABASE IF EXISTS \"{_localTempDbName}\";";
            await drop.ExecuteNonQueryAsync();
        }
    }

    private static PlatformDbContext CreateDbContext(NpgsqlDataSource dataSource, ITenantContext tenantContext)
    {
        var options = new DbContextOptionsBuilder<PlatformDbContext>()
            .UseNpgsql(dataSource)
            .UseSnakeCaseNamingConvention()
            .AddInterceptors(
                new TenantSessionInterceptor(tenantContext),
                new TenantTransactionInterceptor(tenantContext))
            .Options;

        return new PlatformDbContext(options, tenantContext);
    }

    private static RoleService CreateRoleService(
        PlatformDbContext db,
        IAuditLog auditLog,
        IAuthorizationContext authCtx,
        AsyncLocalTenantContext tenantContext,
        IClock clock) =>
        new(db, auditLog, authCtx, tenantContext, clock, new EfOutboxWriter(db, tenantContext, clock));

    private async Task<(Guid TenantId, Guid Admin1Id, Guid Admin2Id)> SeedTenantWithTwoAdminsAsync(string suffix, string planCode = "growth")
    {
        var tenantId = Guid.NewGuid();
        var tenantIdVo = TenantId.From(tenantId);
        var admin1Id = Guid.NewGuid();
        var admin2Id = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        var tenantSetter = new AsyncLocalTenantContext();
        await using var db = CreateDbContext(_adminDataSource, tenantSetter);
        db.Tenants.Add(Tenant.Create(tenantId, $"t-{suffix}-{tenantId:N}"[..20], "شركة", "Company", planCode));
        await db.SaveChangesAsync();

        using var scope = tenantSetter.BeginScope(tenantIdVo);
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var clock = new FixedClock(now);
        var authCtx = new AuthorizationContext(db, cache, tenantSetter, clock, NullLogger<AuthorizationContext>.Instance);
        var provisioner = new TenantRoleProvisioner(db, new PostgresAuditLog(), authCtx, tenantSetter, clock);
        await provisioner.ProvisionTenantAsync(tenantId);

        var u1 = User.Create(admin1Id, tenantIdVo, $"admin1-{tenantId:N}@acme.test", "أ1", "Admin 1");
        u1.SetPassword("hash1", now);
        var u2 = User.Create(admin2Id, tenantIdVo, $"admin2-{tenantId:N}@acme.test", "أ2", "Admin 2");
        u2.SetPassword("hash2", now);
        db.Users.AddRange(u1, u2);
        await db.SaveChangesAsync();

        var adminRole = await db.Roles.FirstAsync(r => r.TenantId == tenantIdVo && r.Code == Role.TenantAdminCode);
        db.UserRoles.Add(UserRole.Create(Guid.NewGuid(), tenantIdVo, admin1Id, adminRole.Id, null, null, now, null));
        db.UserRoles.Add(UserRole.Create(Guid.NewGuid(), tenantIdVo, admin2Id, adminRole.Id, null, null, now, null));
        await db.SaveChangesAsync();

        return (tenantId, admin1Id, admin2Id);
    }

    [Fact]
    public async Task PostgresPermissions_AppRole_IsStrictlyReadOnly()
    {
        await using var conn = await _appDataSource.OpenConnectionAsync();

        // SELECT succeeds and returns all seeded official permissions (platform + module catalog)
        await using (var selectCmd = conn.CreateCommand())
        {
            selectCmd.CommandText = "SELECT count(*) FROM platform.permissions;";
            var count = Convert.ToInt32(await selectCmd.ExecuteScalarAsync(), CultureInfo.InvariantCulture);
            Assert.Equal(PlatformPermissions.All.Count + ModulePermissionCatalog.All.Count, count);
        }

        // INSERT fails with 42501 insufficient_privilege
        await using (var insertCmd = conn.CreateCommand())
        {
            insertCmd.CommandText = """
                INSERT INTO platform.permissions (id, code, module, resource, action, name_ar, name_en, description)
                VALUES (gen_random_uuid(), 'platform.hack.test', 'platform', 'hack', 'test', 'x', 'x', 'x');
                """;
            var ex = await Assert.ThrowsAsync<PostgresException>(() => insertCmd.ExecuteNonQueryAsync());
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, ex.SqlState);
        }

        // UPDATE fails with 42501 insufficient_privilege
        await using (var updateCmd = conn.CreateCommand())
        {
            updateCmd.CommandText = "UPDATE platform.permissions SET description = 'tampered' WHERE code = 'platform.role.view';";
            var ex = await Assert.ThrowsAsync<PostgresException>(() => updateCmd.ExecuteNonQueryAsync());
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, ex.SqlState);
        }

        // DELETE fails with 42501 insufficient_privilege
        await using (var deleteCmd = conn.CreateCommand())
        {
            deleteCmd.CommandText = "DELETE FROM platform.permissions WHERE code = 'platform.role.view';";
            var ex = await Assert.ThrowsAsync<PostgresException>(() => deleteCmd.ExecuteNonQueryAsync());
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, ex.SqlState);
        }
    }

    [Fact]
    public async Task PostgresRbac_AppRole_RLS_EnforcesStrictTenantIsolation()
    {
        var (tenantA, _, _) = await SeedTenantWithTwoAdminsAsync("rlsa");
        var (tenantB, _, _) = await SeedTenantWithTwoAdminsAsync("rlsb");

        await using var conn = await _appDataSource.OpenConnectionAsync();

        await using var tx = await conn.BeginTransactionAsync();
        await using (var setCmd = conn.CreateCommand())
        {
            setCmd.Transaction = tx;
            setCmd.CommandText = $"SELECT set_config('app.tenant_id', '{tenantA}', true);";
            await setCmd.ExecuteNonQueryAsync();
        }

        // Querying platform.roles as app under tenantA sees ONLY tenantA's 16 roles (0 rows from tenantB)
        await using (var countCmd = conn.CreateCommand())
        {
            countCmd.Transaction = tx;
            countCmd.CommandText = $"SELECT count(*) FROM platform.roles WHERE tenant_id = '{tenantB}';";
            var crossTenantCount = Convert.ToInt64(await countCmd.ExecuteScalarAsync(), CultureInfo.InvariantCulture);
            Assert.Equal(0L, crossTenantCount);
        }

        await using (var ownCountCmd = conn.CreateCommand())
        {
            ownCountCmd.Transaction = tx;
            ownCountCmd.CommandText = "SELECT count(*) FROM platform.roles;";
            var ownCount = Convert.ToInt64(await ownCountCmd.ExecuteScalarAsync(), CultureInfo.InvariantCulture);
            Assert.Equal(16L, ownCount);
        }

        await tx.CommitAsync();
    }

    [Fact]
    public async Task AssignedBy_CompositeFK_MatchSimple_AllowsNullAndSameTenant_RejectsCrossTenant()
    {
        var (tenantA, adminA1, adminA2) = await SeedTenantWithTwoAdminsAsync("fka");
        var (tenantB, adminB1, _) = await SeedTenantWithTwoAdminsAsync("fkb");

        var tenantSetter = new AsyncLocalTenantContext();
        using var scope = tenantSetter.BeginScope(TenantId.From(tenantA));
        await using var db = CreateDbContext(_adminDataSource, tenantSetter);

        var pmRoleA = await db.Roles.FirstAsync(r => r.TenantId == TenantId.From(tenantA) && r.Code == "project_manager");
        var fcRoleA = await db.Roles.FirstAsync(r => r.TenantId == TenantId.From(tenantA) && r.Code == "finance_controller");
        var qsRoleA = await db.Roles.FirstAsync(r => r.TenantId == TenantId.From(tenantA) && r.Code == "cost_qs_engineer");

        // 1. assigned_by = NULL succeeds under PostgreSQL MATCH SIMPLE
        db.UserRoles.Add(UserRole.Create(Guid.NewGuid(), TenantId.From(tenantA), adminA1, pmRoleA.Id, null, null, DateTimeOffset.UtcNow, null));
        await db.SaveChangesAsync();

        // 2. assigned_by = same-tenant user succeeds
        db.UserRoles.Add(UserRole.Create(Guid.NewGuid(), TenantId.From(tenantA), adminA1, fcRoleA.Id, null, null, DateTimeOffset.UtcNow, adminA2));
        await db.SaveChangesAsync();

        // 3. assigned_by = cross-tenant user (adminB1) fails with 23503 foreign_key_violation
        db.UserRoles.Add(UserRole.Create(Guid.NewGuid(), TenantId.From(tenantA), adminA1, qsRoleA.Id, null, null, DateTimeOffset.UtcNow, adminB1));
        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        var pgEx = Assert.IsType<PostgresException>(ex.InnerException);
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, pgEx.SqlState);
    }

    [Fact]
    public async Task Reconciliation_PreFlight_DeprecatedTemplatePermission_AbortsWithZeroMutations()
    {
        var (tenantId, _, _) = await SeedTenantWithTwoAdminsAsync("preflight");

        var tenantSetter = new AsyncLocalTenantContext();
        using var scope = tenantSetter.BeginScope(TenantId.From(tenantId));
        await using var db = CreateDbContext(_adminDataSource, tenantSetter);

        var versionBefore = await db.Tenants.Where(t => t.Id == tenantId).Select(t => t.PermissionsVersion).SingleAsync();
        var grantCountBefore = await db.RolePermissions.CountAsync(rp => rp.TenantId == TenantId.From(tenantId));

        // Mark a template-referenced permission as deprecated in DB, AND remove it from the officialCodes set
        // passed to ReconcileCoreAsync to prove pre-flight validates MasterTemplates directly (not just PlatformPermissions.All).
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE platform.permissions SET deprecated_at = now() WHERE code = 'platform.view.share'");

        try
        {
            var reducedOfficialCodes = new HashSet<string>(PlatformPermissions.All.Where(c => c != "platform.view.share"), StringComparer.Ordinal);
            using var cache = new MemoryCache(new MemoryCacheOptions());
            var clock = new FixedClock(DateTimeOffset.UtcNow);
            var authCtx = new AuthorizationContext(db, cache, tenantSetter, clock, NullLogger<AuthorizationContext>.Instance);
            var provisioner = new TenantRoleProvisioner(db, new PostgresAuditLog(), authCtx, tenantSetter, clock);

            await Assert.ThrowsAsync<MissingPermissionCatalogueException>(() =>
                provisioner.ReconcileCoreAsync(tenantId, reducedOfficialCodes, MasterRoleTemplates.All, CancellationToken.None));

            var versionAfter = await db.Tenants.AsNoTracking().Where(t => t.Id == tenantId).Select(t => t.PermissionsVersion).SingleAsync();
            var grantCountAfter = await db.RolePermissions.AsNoTracking().CountAsync(rp => rp.TenantId == TenantId.From(tenantId));
            Assert.Equal(versionBefore, versionAfter);
            Assert.Equal(grantCountBefore, grantCountAfter);
        }
        finally
        {
            // Restore clean catalogue state for subsequent tests
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE platform.permissions SET deprecated_at = NULL WHERE code = 'platform.view.share'");
        }
    }

    [Fact]
    public async Task Reconciliation_PreservesCustomRoles_RepairsDrift_AndIsIdempotent()
    {
        var (tenantId, _, _) = await SeedTenantWithTwoAdminsAsync("reconcile");
        var tenantIdVo = TenantId.From(tenantId);

        var tenantSetter = new AsyncLocalTenantContext();
        using var scope = tenantSetter.BeginScope(tenantIdVo);
        await using var db = CreateDbContext(_adminDataSource, tenantSetter);

        // Create a custom role with a custom grant and limit — must stay 100% untouched
        var customRole = Role.CreateCustom(Guid.NewGuid(), tenantIdVo, "custom.auditor", "مدقق", "Auditor", "Custom", DateTimeOffset.UtcNow);
        db.Roles.Add(customRole);
        var auditViewPerm = await db.Permissions.FirstAsync(p => p.Code == "platform.audit.view");
        db.RolePermissions.Add(RolePermission.Create(Guid.NewGuid(), tenantIdVo, customRole.Id, auditViewPerm.Id, FieldScope.Own, DateTimeOffset.UtcNow));
        db.RoleLimits.Add(RoleLimit.Create(Guid.NewGuid(), tenantIdVo, customRole.Id, "procurement.purchase_order", 50000m, false, "EGP"));
        await db.SaveChangesAsync();

        // Introduce drift on a system role (delete one grant from estimator)
        var estimator = await db.Roles.FirstAsync(r => r.TenantId == tenantIdVo && r.Code == "estimator");
        var estGrant = await db.RolePermissions.FirstAsync(rp => rp.TenantId == tenantIdVo && rp.RoleId == estimator.Id);
        db.RolePermissions.Remove(estGrant);
        await db.SaveChangesAsync();

        using var cache = new MemoryCache(new MemoryCacheOptions());
        var clock = new FixedClock(DateTimeOffset.UtcNow);
        var authCtx = new AuthorizationContext(db, cache, tenantSetter, clock, NullLogger<AuthorizationContext>.Instance);
        var provisioner = new TenantRoleProvisioner(db, new PostgresAuditLog(), authCtx, tenantSetter, clock);

        // First run repairs the missing grant and bumps permissions_version
        var r1 = await provisioner.ReconcileTenantSystemRolesAsync(tenantId);
        Assert.Equal(1, r1.GrantsAdded);
        Assert.True(r1.PermissionsVersionIncremented);

        // Custom role, grant, and limit are completely untouched
        Assert.True(await db.Roles.AsNoTracking().AnyAsync(r => r.Id == customRole.Id));
        Assert.Equal(1, await db.RolePermissions.AsNoTracking().CountAsync(rp => rp.RoleId == customRole.Id));
        Assert.Equal(1, await db.RoleLimits.AsNoTracking().CountAsync(rl => rl.RoleId == customRole.Id));

        // Second run is 100% idempotent (0 mutations, no version bump)
        var versionAfterR1 = await db.Tenants.AsNoTracking().Where(t => t.Id == tenantId).Select(t => t.PermissionsVersion).SingleAsync();
        var r2 = await provisioner.ReconcileTenantSystemRolesAsync(tenantId);
        var versionAfterR2 = await db.Tenants.AsNoTracking().Where(t => t.Id == tenantId).Select(t => t.PermissionsVersion).SingleAsync();
        Assert.Equal(0, r2.TotalMutations);
        Assert.False(r2.PermissionsVersionIncremented);
        Assert.Equal(versionAfterR1, versionAfterR2);
    }

    [Fact]
    public async Task RoleDelete_BlockedForActiveScheduledAndExpiredAssignments_AndEnforcedByRestrictFK()
    {
        var (tenantId, admin1Id, _) = await SeedTenantWithTwoAdminsAsync("delrole");
        var tenantIdVo = TenantId.From(tenantId);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        var tenantSetter = new AsyncLocalTenantContext();
        using var scope = tenantSetter.BeginScope(tenantIdVo);
        await using var db = CreateDbContext(_appDataSource, tenantSetter);
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var clock = new FixedClock(DateTimeOffset.UtcNow);
        var authCtx = new AuthorizationContext(db, cache, tenantSetter, clock, NullLogger<AuthorizationContext>.Instance);
        var roleService = CreateRoleService(db, new PostgresAuditLog(), authCtx, tenantSetter, clock);

        var createRes = await roleService.CreateRoleAsync(tenantId, admin1Id, new CreateRoleRequest("custom.temp_role", "مؤقت", "Temp Role"));
        Assert.True(createRes.IsSuccess);
        var roleId = createRes.Value.Id;

        // 1. Scheduled assignment (future) blocks deletion with 409 role_in_use
        var urScheduled = UserRole.Create(Guid.NewGuid(), tenantIdVo, admin1Id, roleId, today.AddDays(5), today.AddDays(10), DateTimeOffset.UtcNow, admin1Id);
        db.UserRoles.Add(urScheduled);
        await db.SaveChangesAsync();

        var delScheduled = await roleService.DeleteRoleAsync(tenantId, admin1Id, roleId);
        Assert.True(delScheduled.IsFailure);
        Assert.Equal(PlatformErrorCodes.RoleInUse, delScheduled.Error.Code);

        // 2. Expired assignment (past) ALSO blocks deletion with 409 role_in_use
        db.UserRoles.Remove(urScheduled);
        await db.SaveChangesAsync();
        var urExpired = UserRole.Create(Guid.NewGuid(), tenantIdVo, admin1Id, roleId, today.AddDays(-10), today.AddDays(-1), DateTimeOffset.UtcNow, admin1Id);
        db.UserRoles.Add(urExpired);
        await db.SaveChangesAsync();

        var delExpired = await roleService.DeleteRoleAsync(tenantId, admin1Id, roleId);
        Assert.True(delExpired.IsFailure);
        Assert.Equal(PlatformErrorCodes.RoleInUse, delExpired.Error.Code);

        // 3. Direct SQL DELETE on platform.roles fails with PostgreSQL 23503 due to fk_user_roles_roles ON DELETE RESTRICT
        await using (var rawConn = await _adminDataSource.OpenConnectionAsync())
        {
            await using var delCmd = rawConn.CreateCommand();
            delCmd.CommandText = $"DELETE FROM platform.roles WHERE id = '{roleId}';";
            var pgEx = await Assert.ThrowsAsync<PostgresException>(() => delCmd.ExecuteNonQueryAsync());
            Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, pgEx.SqlState);
        }

        // 4. After explicitly removing the assignment, deletion succeeds
        db.UserRoles.Remove(urExpired);
        await db.SaveChangesAsync();

        var delSuccess = await roleService.DeleteRoleAsync(tenantId, admin1Id, roleId);
        Assert.True(delSuccess.IsSuccess);
    }

    [Fact]
    public async Task LastAdmin_ConcurrentRemoval_TwoIndependentConnections_Serialized()
    {
        var (tenantId, admin1Id, admin2Id) = await SeedTenantWithTwoAdminsAsync("concur");
        var tenantIdVo = TenantId.From(tenantId);

        async Task<Result<IReadOnlyList<UserRoleAssignmentDto>>> TryDemoteAsync(Guid targetAdminId)
        {
            var setter = new AsyncLocalTenantContext();
            using var scope = setter.BeginScope(tenantIdVo);
            await using var db = CreateDbContext(_appDataSource, setter);
            using var cache = new MemoryCache(new MemoryCacheOptions());
            var clock = new FixedClock(DateTimeOffset.UtcNow);
            var authCtx = new AuthorizationContext(db, cache, setter, clock, NullLogger<AuthorizationContext>.Instance);
            var service = CreateRoleService(db, new PostgresAuditLog(), authCtx, setter, clock);

            return await service.AssignUserRolesAsync(
                tenantId,
                admin1Id,
                targetAdminId,
                new AssignUserRolesRequest([new UserRoleAssignmentInput("project_manager")]));
        }

        // Launch two concurrent demotions on two independent PostgreSQL connections
        var task1 = Task.Run(() => TryDemoteAsync(admin1Id));
        var task2 = Task.Run(() => TryDemoteAsync(admin2Id));
        var results = await Task.WhenAll(task1, task2);

        // Exactly ONE must succeed and ONE must fail with platform.last_tenant_admin
        Assert.Equal(1, results.Count(r => r.IsSuccess));
        Assert.Equal(1, results.Count(r => r.IsFailure && r.Error.Code == PlatformErrorCodes.LastTenantAdmin));

        // Verify in PostgreSQL that active tenant_admin count is strictly 1
        var verifySetter = new AsyncLocalTenantContext();
        using var verifyScope = verifySetter.BeginScope(tenantIdVo);
        await using var verifyDb = CreateDbContext(_appDataSource, verifySetter);
        var adminRole = await verifyDb.Roles.FirstAsync(r => r.TenantId == tenantIdVo && r.Code == Role.TenantAdminCode);
        var remainingAdmins = await verifyDb.UserRoles.CountAsync(ur => ur.TenantId == tenantIdVo && ur.RoleId == adminRole.Id);
        Assert.Equal(1, remainingAdmins);
    }

    [Fact]
    public async Task AssignUserRoles_NonAssignableInternalRole_IsRejected_WithoutMutation_WhileAssignableRolesStillWork()
    {
        var (tenantId, admin1Id, admin2Id) = await SeedTenantWithTwoAdminsAsync("nonassign");
        var tenantIdVo = TenantId.From(tenantId);
        var now = DateTimeOffset.UtcNow;

        // Seed a non-assignable internal SYSTEM role via the admin connection
        await using (var seedDb = CreateDbContext(_adminDataSource, new AsyncLocalTenantContext()))
        {
            seedDb.Roles.Add(Role.CreateSystem(
                Guid.NewGuid(), tenantIdVo, "restricted_internal", "مقيد", "Restricted", "Restricted internal role",
                Role.AudienceInternal, false, now));
            await seedDb.SaveChangesAsync();
        }

        var setter = new AsyncLocalTenantContext();
        using var scope = setter.BeginScope(tenantIdVo);
        await using var db = CreateDbContext(_appDataSource, setter);
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var clock = new FixedClock(now);
        var authCtx = new AuthorizationContext(db, cache, setter, clock, NullLogger<AuthorizationContext>.Instance);
        var service = CreateRoleService(db, new PostgresAuditLog(), authCtx, setter, clock);

        // Custom role, then flip is_assignable = false directly (no public API exists to do so)
        var custom = await service.CreateRoleAsync(tenantId, admin1Id, new CreateRoleRequest("custom.hidden", "مخفي", "Hidden"));
        Assert.True(custom.IsSuccess);
        await using (var conn = await _adminDataSource.OpenConnectionAsync())
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = $"UPDATE platform.roles SET is_assignable = false WHERE id = '{custom.Value.Id}';";
            await cmd.ExecuteNonQueryAsync();
        }

        async Task<long> VersionAsync()
        {
            await using var cmd = _adminDataSource.CreateCommand(
                $"SELECT permissions_version FROM platform.tenants WHERE id = '{tenantId}'");
            return Convert.ToInt64(await cmd.ExecuteScalarAsync(), CultureInfo.InvariantCulture);
        }

        var versionBefore = await VersionAsync();

        // 1. Non-assignable internal system role is rejected
        var sysResult = await service.AssignUserRolesAsync(
            tenantId, admin1Id, admin2Id,
            new AssignUserRolesRequest([new UserRoleAssignmentInput("tenant_admin"), new UserRoleAssignmentInput("restricted_internal")]));
        Assert.True(sysResult.IsFailure);
        Assert.Equal(PlatformErrorCodes.ValidationFailed, sysResult.Error.Code);
        Assert.Contains("restricted_internal", sysResult.Error.Message);

        // 2. Non-assignable custom role is rejected
        var customResult = await service.AssignUserRolesAsync(
            tenantId, admin1Id, admin2Id,
            new AssignUserRolesRequest([new UserRoleAssignmentInput("tenant_admin"), new UserRoleAssignmentInput("custom.hidden")]));
        Assert.True(customResult.IsFailure);
        Assert.Equal(PlatformErrorCodes.ValidationFailed, customResult.Error.Code);

        // 3. External-role restriction is preserved
        var externalResult = await service.AssignUserRolesAsync(
            tenantId, admin1Id, admin2Id,
            new AssignUserRolesRequest([new UserRoleAssignmentInput("tenant_admin"), new UserRoleAssignmentInput("supplier_user")]));
        Assert.True(externalResult.IsFailure);
        Assert.Contains("External role", externalResult.Error.Message);

        // Rejections caused no mutation: admin2 still has exactly tenant_admin; permissions_version unchanged
        var admin2RolesResult = await service.GetUserRolesAsync(tenantId, admin2Id);
        Assert.True(admin2RolesResult.IsSuccess);
        Assert.Equal(["tenant_admin"], admin2RolesResult.Value.Select(r => r.RoleCode).ToArray());
        Assert.Equal(versionBefore, await VersionAsync());

        // 4. Assignable system role and assignable custom role continue to work
        var okCustom = await service.CreateRoleAsync(tenantId, admin1Id, new CreateRoleRequest("custom.visible", "ظاهر", "Visible"));
        Assert.True(okCustom.IsSuccess);
        var okResult = await service.AssignUserRolesAsync(
            tenantId, admin1Id, admin2Id,
            new AssignUserRolesRequest([
                new UserRoleAssignmentInput("tenant_admin"),
                new UserRoleAssignmentInput("project_manager"),
                new UserRoleAssignmentInput("custom.visible")]));
        Assert.True(okResult.IsSuccess);
        Assert.Equal(3, okResult.Value.Count);
    }

    [Fact]
    public async Task Audit_TransactionAtomicity_RollsBackMutationOnAuditFailure()
    {
        var (tenantId, admin1Id, _) = await SeedTenantWithTwoAdminsAsync("audit");
        var tenantIdVo = TenantId.From(tenantId);

        var setter = new AsyncLocalTenantContext();
        using var scope = setter.BeginScope(tenantIdVo);
        await using var db = CreateDbContext(_appDataSource, setter);
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var clock = new FixedClock(DateTimeOffset.UtcNow);
        var authCtx = new AuthorizationContext(db, cache, setter, clock, NullLogger<AuthorizationContext>.Instance);

        var failingAudit = new ThrowingAuditLog();
        var roleService = CreateRoleService(db, failingAudit, authCtx, setter, clock);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            roleService.CreateRoleAsync(tenantId, admin1Id, new CreateRoleRequest("custom.rollback_test", "اختبار", "Rollback Test")));

        // Role creation MUST have rolled back completely
        Assert.False(await db.Roles.AsNoTracking().AnyAsync(r => r.TenantId == tenantIdVo && r.Code == "custom.rollback_test"));
    }

    [Fact]
    public async Task PostgresApproverDirectory_ResolvesActiveRoleHoldersOnly()
    {
        var (tenantId, admin1Id, admin2Id) = await SeedTenantWithTwoAdminsAsync("approver");
        var tenantIdVo = TenantId.From(tenantId);

        var setter = new AsyncLocalTenantContext();
        using var scope = setter.BeginScope(tenantIdVo);
        await using var db = CreateDbContext(_appDataSource, setter);

        // Deactivate admin2; only admin1 should be returned
        var u2 = await db.Users.FirstAsync(u => u.TenantId == tenantIdVo && u.Id == admin2Id);
        u2.Deactivate(admin1Id, "Left company", DateTimeOffset.UtcNow);
        await db.SaveChangesAsync();

        var directory = new PostgresApproverDirectory(db, setter, new FixedClock(DateTimeOffset.UtcNow));
        var candidates = await directory.ResolveAsync(new ApprovalResolutionRequest(
            tenantId,
            "procurement.purchase_order",
            Guid.NewGuid(),
            null,
            10000m,
            "EGP",
            ["tenant_admin"]));

        Assert.Single(candidates);
        Assert.Equal(admin1Id, candidates[0].UserId);
        Assert.Equal("tenant_admin", candidates[0].Role);
        Assert.True(candidates[0].IsActive);
    }

    [Fact]
    public async Task PostgresRbac_AppRole_RLS_UnsetAndEmptyTenantId_ReturnZeroRowsAcrossAllRbacTables()
    {
        var (tenantA, _, _) = await SeedTenantWithTwoAdminsAsync("unset");
        var tenantAVo = TenantId.From(tenantA);

        // Seed a role_limit row too so all 4 RBAC tenant tables contain non-zero rows
        await using (var seedDb = CreateDbContext(_adminDataSource, new AsyncLocalTenantContext()))
        {
            var pmRole = await seedDb.Roles.IgnoreQueryFilters().FirstAsync(r => r.TenantId == tenantAVo && r.Code == "project_manager");
            seedDb.RoleLimits.Add(RoleLimit.Create(Guid.NewGuid(), tenantAVo, pmRole.Id, "procurement.purchase_order", 25000m, false, "EGP"));
            await seedDb.SaveChangesAsync();
        }

        var unpooledBuilder = new NpgsqlConnectionStringBuilder(_adminConnStr)
        {
            Username = "app",
            Password = "app_dev_pw",
            Pooling = false
        };

        await using var appConn = new NpgsqlConnection(unpooledBuilder.ConnectionString);
        await appConn.OpenAsync();

        var rbacTables = new[] { "roles", "role_permissions", "role_limits", "user_roles" };

        // 1. No app.tenant_id set on fresh session -> 0 rows visible across all 4 RBAC tenant tables
        foreach (var table in rbacTables)
        {
            await using var cmd = appConn.CreateCommand();
            cmd.CommandText = $"SELECT count(*) FROM platform.{table};";
            var count = Convert.ToInt64(await cmd.ExecuteScalarAsync(), CultureInfo.InvariantCulture);
            Assert.Equal(0L, count);
        }

        // 2. Empty app.tenant_id ('') -> 0 rows visible across all 4 RBAC tenant tables
        await using var tx = await appConn.BeginTransactionAsync();
        await using (var setEmpty = appConn.CreateCommand())
        {
            setEmpty.Transaction = tx;
            setEmpty.CommandText = "SELECT set_config('app.tenant_id', '', true);";
            await setEmpty.ExecuteNonQueryAsync();
        }

        foreach (var table in rbacTables)
        {
            await using var cmd = appConn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = $"SELECT count(*) FROM platform.{table};";
            var count = Convert.ToInt64(await cmd.ExecuteScalarAsync(), CultureInfo.InvariantCulture);
            Assert.Equal(0L, count);
        }

        await tx.CommitAsync();
    }

    [Fact]
    public async Task PostgresRbac_AppRole_RLS_CrossTenantWriteIsolation_BlocksInsertUpdateAndDelete()
    {
        var (tenantA, _, _) = await SeedTenantWithTwoAdminsAsync("writea");
        var (tenantB, adminB1, _) = await SeedTenantWithTwoAdminsAsync("writeb");
        var tenantBVo = TenantId.From(tenantB);

        Guid roleBId;
        Guid limitBId;
        await using (var seedDb = CreateDbContext(_adminDataSource, new AsyncLocalTenantContext()))
        {
            var customRoleB = Role.CreateCustom(Guid.NewGuid(), tenantBVo, "custom.target_b", "هدف", "Target B", "Original", DateTimeOffset.UtcNow);
            roleBId = customRoleB.Id;
            var limitB = RoleLimit.Create(Guid.NewGuid(), tenantBVo, roleBId, "procurement.purchase_order", 15000m, false, "EGP");
            limitBId = limitB.Id;
            seedDb.Roles.Add(customRoleB);
            seedDb.RoleLimits.Add(limitB);
            await seedDb.SaveChangesAsync();
        }

        await using var appConn = await _appDataSource.OpenConnectionAsync();
        await using var tx = await appConn.BeginTransactionAsync();

        await using (var setCmd = appConn.CreateCommand())
        {
            setCmd.Transaction = tx;
            setCmd.CommandText = $"SELECT set_config('app.tenant_id', '{tenantA}', true);";
            await setCmd.ExecuteNonQueryAsync();
        }

        // 1. Tenant A can access ONLY Tenant A rows (distinct tenant_id is solely tenantA)
        await using (var selectCmd = appConn.CreateCommand())
        {
            selectCmd.Transaction = tx;
            selectCmd.CommandText = "SELECT DISTINCT tenant_id FROM platform.roles;";
            var visibleTenants = new List<Guid>();
            await using (var reader = await selectCmd.ExecuteReaderAsync())
            {
                while (await reader.ReadAsync())
                {
                    visibleTenants.Add(reader.GetGuid(0));
                }
            }

            Assert.Equal([tenantA], visibleTenants);
        }

        // 2. Tenant A cannot INSERT a Tenant B row (violates WITH CHECK -> 42501 insufficient_privilege; use SAVEPOINT to continue tx)
        await using (var spCmd = appConn.CreateCommand())
        {
            spCmd.Transaction = tx;
            spCmd.CommandText = "SAVEPOINT before_spoof_insert;";
            await spCmd.ExecuteNonQueryAsync();
        }

        await using (var insertCmd = appConn.CreateCommand())
        {
            insertCmd.Transaction = tx;
            insertCmd.CommandText = """
                INSERT INTO platform.roles (id, tenant_id, code, name_ar, name_en, kind, audience, is_assignable, created_at, updated_at)
                VALUES (gen_random_uuid(), @tenantB, 'custom.spoofed', 'مزيف', 'Spoofed', 'custom', 'internal', true, now(), now());
                """;
            insertCmd.Parameters.AddWithValue("tenantB", tenantB);

            var insertEx = await Assert.ThrowsAsync<PostgresException>(() => insertCmd.ExecuteNonQueryAsync());
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, insertEx.SqlState);
        }

        await using (var rbSpCmd = appConn.CreateCommand())
        {
            rbSpCmd.Transaction = tx;
            rbSpCmd.CommandText = "ROLLBACK TO SAVEPOINT before_spoof_insert;";
            await rbSpCmd.ExecuteNonQueryAsync();
        }

        // 3. Tenant A cannot UPDATE Tenant B rows (0 rows affected)
        await using (var updateRoleCmd = appConn.CreateCommand())
        {
            updateRoleCmd.Transaction = tx;
            updateRoleCmd.CommandText = "UPDATE platform.roles SET name_en = 'Tampered' WHERE id = @roleBId;";
            updateRoleCmd.Parameters.AddWithValue("roleBId", roleBId);
            Assert.Equal(0, await updateRoleCmd.ExecuteNonQueryAsync());
        }

        await using (var updateLimitCmd = appConn.CreateCommand())
        {
            updateLimitCmd.Transaction = tx;
            updateLimitCmd.CommandText = "UPDATE platform.role_limits SET max_amount = 999999 WHERE id = @limitBId;";
            updateLimitCmd.Parameters.AddWithValue("limitBId", limitBId);
            Assert.Equal(0, await updateLimitCmd.ExecuteNonQueryAsync());
        }

        // 4. Tenant A cannot DELETE Tenant B rows (0 rows affected across user_roles, role_limits, role_permissions, roles)
        await using (var delUrCmd = appConn.CreateCommand())
        {
            delUrCmd.Transaction = tx;
            delUrCmd.CommandText = "DELETE FROM platform.user_roles WHERE tenant_id = @tenantB AND user_id = @adminB1;";
            delUrCmd.Parameters.AddWithValue("tenantB", tenantB);
            delUrCmd.Parameters.AddWithValue("adminB1", adminB1);
            Assert.Equal(0, await delUrCmd.ExecuteNonQueryAsync());
        }

        await using (var delLimitCmd = appConn.CreateCommand())
        {
            delLimitCmd.Transaction = tx;
            delLimitCmd.CommandText = "DELETE FROM platform.role_limits WHERE id = @limitBId;";
            delLimitCmd.Parameters.AddWithValue("limitBId", limitBId);
            Assert.Equal(0, await delLimitCmd.ExecuteNonQueryAsync());
        }

        await using (var delRoleCmd = appConn.CreateCommand())
        {
            delRoleCmd.Transaction = tx;
            delRoleCmd.CommandText = "DELETE FROM platform.roles WHERE id = @roleBId;";
            delRoleCmd.Parameters.AddWithValue("roleBId", roleBId);
            Assert.Equal(0, await delRoleCmd.ExecuteNonQueryAsync());
        }

        await tx.CommitAsync();

        // Verify via admin connection that Tenant B's rows remain 100% untouched in PostgreSQL
        await using var verifyDb = CreateDbContext(_adminDataSource, new AsyncLocalTenantContext());
        var roleBAfter = await verifyDb.Roles.IgnoreQueryFilters().AsNoTracking().SingleAsync(r => r.Id == roleBId);
        var limitBAfter = await verifyDb.RoleLimits.IgnoreQueryFilters().AsNoTracking().SingleAsync(rl => rl.Id == limitBId);
        Assert.Equal("Target B", roleBAfter.NameEn);
        Assert.Equal(15000m, limitBAfter.MaxAmount);
    }

    [Fact]
    public async Task PostgresRbac_RlsMigrationGuard_RejectsDuplicatePolicyAndPrivilegedAppRole()
    {
        await using var adminConn = await _adminDataSource.OpenConnectionAsync();

        // 1. Pre-existing deterministic RLS policy causes EnableTenantRowLevelSecurity to fail closed without dropping/altering it
        var expectedPolicyName = MigrationBuilderRlsExtensions.GetDeterministicPolicyName("platform", "test_rls_unexpected_policy");
        await using (var setupCmd = adminConn.CreateCommand())
        {
            setupCmd.CommandText = $"""
                CREATE TABLE platform.test_rls_unexpected_policy (
                    id uuid PRIMARY KEY,
                    tenant_id uuid NOT NULL
                );
                CREATE POLICY {expectedPolicyName} ON platform.test_rls_unexpected_policy
                    FOR ALL TO app USING (true);
                """;
            await setupCmd.ExecuteNonQueryAsync();
        }

        var unexpectedBuilder = new MigrationBuilder("Npgsql");
        unexpectedBuilder.EnableTenantRowLevelSecurity("platform", "test_rls_unexpected_policy");
        var unexpectedSql = unexpectedBuilder.Operations.OfType<SqlOperation>().Single().Sql;

        await using (var guardCmd = adminConn.CreateCommand())
        {
            guardCmd.CommandText = unexpectedSql;
            var ex = await Assert.ThrowsAsync<PostgresException>(() => guardCmd.ExecuteNonQueryAsync());
            Assert.Contains(expectedPolicyName, ex.MessageText);
            Assert.Contains("already exists. To modify an existing policy", ex.MessageText);
        }

        await using (var checkPolCmd = adminConn.CreateCommand())
        {
            checkPolCmd.CommandText = """
                SELECT array_agg(policyname ORDER BY policyname)
                FROM pg_policies
                WHERE schemaname = 'platform' AND tablename = 'test_rls_unexpected_policy';
                """;
            var policies = (string[]?)await checkPolCmd.ExecuteScalarAsync();
            Assert.NotNull(policies);
            Assert.Equal([expectedPolicyName], policies);
        }

        // 2. Role 'app' with BYPASSRLS or SUPERUSER is rejected by EnableTenantRowLevelSecurity
        await using (var setupRoleGuard = adminConn.CreateCommand())
        {
            setupRoleGuard.CommandText = """
                CREATE TABLE platform.test_rls_role_guard (
                    id uuid PRIMARY KEY,
                    tenant_id uuid NOT NULL
                );
                """;
            await setupRoleGuard.ExecuteNonQueryAsync();
        }

        var roleGuardBuilder = new MigrationBuilder("Npgsql");
        roleGuardBuilder.EnableTenantRowLevelSecurity("platform", "test_rls_role_guard");
        var roleGuardSql = roleGuardBuilder.Operations.OfType<SqlOperation>().Single().Sql;

        try
        {
            await using (var bypassCmd = adminConn.CreateCommand())
            {
                bypassCmd.CommandText = "ALTER ROLE app WITH BYPASSRLS;";
                await bypassCmd.ExecuteNonQueryAsync();
            }

            await using (var execBypass = adminConn.CreateCommand())
            {
                execBypass.CommandText = roleGuardSql;
                var exBypass = await Assert.ThrowsAsync<PostgresException>(() => execBypass.ExecuteNonQueryAsync());
                Assert.Contains("BYPASSRLS", exBypass.MessageText);
            }

            await using (var superCmd = adminConn.CreateCommand())
            {
                superCmd.CommandText = "ALTER ROLE app WITH NOBYPASSRLS SUPERUSER;";
                await superCmd.ExecuteNonQueryAsync();
            }

            await using (var execSuper = adminConn.CreateCommand())
            {
                execSuper.CommandText = roleGuardSql;
                var exSuper = await Assert.ThrowsAsync<PostgresException>(() => execSuper.ExecuteNonQueryAsync());
                Assert.Contains("SUPERUSER", exSuper.MessageText);
            }
        }
        finally
        {
            await using var restoreCmd = adminConn.CreateCommand();
            restoreCmd.CommandText = "ALTER ROLE app WITH NOSUPERUSER NOBYPASSRLS;";
            await restoreCmd.ExecuteNonQueryAsync();
        }
    }

    [Fact]
    public async Task PostgresRbac_MigrationSchema_MatchesEfColumnLengthsAndIndexes()
    {
        await using var adminConn = await _adminDataSource.OpenConnectionAsync();

        var expectedVarcharLengths = new (string Table, string Column, int MaxLength)[]
        {
            ("permissions", "code", 150),
            ("permissions", "module", 64),
            ("permissions", "resource", 64),
            ("permissions", "action", 64),
            ("permissions", "name_ar", 200),
            ("permissions", "name_en", 200),
            ("permissions", "description", 500),
            ("permissions", "min_plan", 32),
            ("permissions", "release", 16),
            ("roles", "code", 100),
            ("roles", "name_ar", 200),
            ("roles", "name_en", 200),
            ("roles", "description", 500),
            ("roles", "kind", 16),
            ("roles", "audience", 16),
            ("role_permissions", "field_scope", 16),
            ("role_limits", "record_type", 150)
        };

        foreach (var (table, column, expectedLen) in expectedVarcharLengths)
        {
            await using var colCmd = adminConn.CreateCommand();
            colCmd.CommandText = """
                SELECT data_type, character_maximum_length
                FROM information_schema.columns
                WHERE table_schema = 'platform' AND table_name = @table AND column_name = @column;
                """;
            colCmd.Parameters.AddWithValue("table", table);
            colCmd.Parameters.AddWithValue("column", column);

            await using var reader = await colCmd.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync(), $"Expected column platform.{table}.{column} to exist.");
            Assert.Equal("character varying", reader.GetString(0));
            Assert.Equal(expectedLen, reader.GetInt32(1));
        }

        await using var idxCmd = adminConn.CreateCommand();
        idxCmd.CommandText = """
            SELECT indexname
            FROM pg_indexes
            WHERE schemaname = 'platform'
              AND tablename IN ('role_permissions', 'user_roles');
            """;
        var indexes = new HashSet<string>(StringComparer.Ordinal);
        await using (var idxReader = await idxCmd.ExecuteReaderAsync())
        {
            while (await idxReader.ReadAsync())
            {
                indexes.Add(idxReader.GetString(0));
            }
        }

        Assert.Contains("ix_role_permissions_permission_id", indexes);
        Assert.Contains("ix_role_permissions_tenant_perm", indexes);
        Assert.Contains("ix_user_roles_tenant_id_assigned_by", indexes);
        Assert.Contains("ix_user_roles_tenant_role", indexes);
        Assert.Contains("ix_user_roles_tenant_user_active", indexes);
    }

    [Fact]
    public async Task PostgresRbac_MigrationBackfill_PopulatesExistingTenantsTimestampsAndIsIdempotent()
    {
        var preTenantA = Guid.NewGuid();
        var preTenantB = Guid.NewGuid();
        var preTenantAVo = TenantId.From(preTenantA);
        var preTenantBVo = TenantId.From(preTenantB);

        await using var db = CreateDbContext(_adminDataSource, new AsyncLocalTenantContext());
        var migrator = db.Database.GetService<IMigrator>();

        // 1. Roll back 20261125160000_AddRolesAndPermissions so we can seed pre-existing tenants BEFORE RBAC tables exist
        await migrator.MigrateAsync("20261122180000_AddUsersAndRefreshTokens");

        await using (var conn = await _adminDataSource.OpenConnectionAsync())
        {
            await using var checkDropped = conn.CreateCommand();
            checkDropped.CommandText = "SELECT to_regclass('platform.roles') IS NULL AND to_regclass('platform.role_permissions') IS NULL;";
            Assert.True((bool)(await checkDropped.ExecuteScalarAsync())!);
        }

        // 2. Insert two pre-existing tenants prior to applying 20261125160000_AddRolesAndPermissions
        //    (using raw SQL matching the 20261122180000 schema before later columns like entitlements_version existed)
        await using (var conn = await _adminDataSource.OpenConnectionAsync())
        {
            await using var insertTenants = conn.CreateCommand();
            insertTenants.CommandText = $"""
                INSERT INTO platform.tenants (id, code, name_ar, name_en, status, plan_code, base_currency, time_zone, default_locale, country_code, permissions_version)
                VALUES
                    ('{preTenantA}', '{"pre-a-" + preTenantA.ToString("N")[..14]}', 'شركة أ', 'Pre Tenant A', 'provisioning', 'growth', 'EGP', 'Africa/Cairo', 'ar', 'EG', 1),
                    ('{preTenantB}', '{"pre-b-" + preTenantB.ToString("N")[..14]}', 'شركة ب', 'Pre Tenant B', 'provisioning', 'enterprise', 'EGP', 'Africa/Cairo', 'ar', 'EG', 1);
                """;
            await insertTenants.ExecuteNonQueryAsync();
        }

        // 3. Apply 20261125160000_AddRolesAndPermissions via EF Migrator so BuildPermissionSeedSql(),
        //    BuildSystemRolesBackfillSql(), and BuildSystemRoleGrantsBackfillSql() execute against pre-existing tenants
        var windowStart = DateTimeOffset.UtcNow.AddSeconds(-5);
        await migrator.MigrateAsync("20261125160000_AddRolesAndPermissions");
        var windowEnd = DateTimeOffset.UtcNow.AddSeconds(5);

        var expectedGrantCountPerTenant = MasterRoleTemplates.All.Sum(t => t.Grants.Count);
        Assert.True(expectedGrantCountPerTenant > 0);

        // 4. Verify system roles, permission grants, and created_at / updated_at timestamps for both pre-existing tenants
        foreach (var tidVo in new[] { preTenantAVo, preTenantBVo })
        {
            var roles = await db.Roles
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(r => r.TenantId == tidVo)
                .ToListAsync();

            Assert.Equal(MasterRoleTemplates.All.Count, roles.Count);

            foreach (var template in MasterRoleTemplates.All)
            {
                var role = Assert.Single(roles, r => r.Code == template.Code);
                Assert.Equal(Role.KindSystem, role.Kind);
                Assert.Equal(template.NameAr, role.NameAr);
                Assert.Equal(template.NameEn, role.NameEn);
                Assert.Equal(template.Description, role.Description);
                Assert.Equal(template.Audience, role.Audience);
                Assert.Equal(template.IsAssignable, role.IsAssignable);
                Assert.InRange(role.CreatedAt, windowStart, windowEnd);
                Assert.InRange(role.UpdatedAt, windowStart, windowEnd);
                Assert.Equal(role.CreatedAt, role.UpdatedAt);
            }

            var grants = await (
                from rp in db.RolePermissions.IgnoreQueryFilters().AsNoTracking()
                join r in db.Roles.IgnoreQueryFilters().AsNoTracking() on new { rp.TenantId, rp.RoleId } equals new { r.TenantId, RoleId = r.Id }
                join p in db.Permissions.AsNoTracking() on rp.PermissionId equals p.Id
                where rp.TenantId == tidVo
                select new { rp.Id, RoleCode = r.Code, PermCode = p.Code, rp.FieldScope, rp.CreatedAt })
                .ToListAsync();

            Assert.Equal(expectedGrantCountPerTenant, grants.Count);
            Assert.All(grants, g => Assert.InRange(g.CreatedAt, windowStart, windowEnd));

            foreach (var template in MasterRoleTemplates.All)
            {
                foreach (var expectedGrant in template.Grants)
                {
                    var actualGrant = Assert.Single(grants, g => g.RoleCode == template.Code && g.PermCode == expectedGrant.PermissionCode);
                    Assert.Equal(expectedGrant.FieldScope, actualGrant.FieldScope);
                }
            }
        }

        // 5. Snapshot preTenantA roles & grants, add a custom role + grant, deprecate a permission,
        //    then re-execute the exact generated backfill SQL operations to prove non-destructive idempotency
        var rolesBeforeRerun = await db.Roles
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(r => r.TenantId == preTenantAVo)
            .OrderBy(r => r.Code)
            .Select(r => new { r.Id, r.Code, r.CreatedAt, r.UpdatedAt })
            .ToListAsync();

        var grantsBeforeRerun = await db.RolePermissions
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(rp => rp.TenantId == preTenantAVo)
            .OrderBy(rp => rp.RoleId)
            .ThenBy(rp => rp.PermissionId)
            .Select(rp => new { rp.Id, rp.RoleId, rp.PermissionId, rp.FieldScope, rp.CreatedAt })
            .ToListAsync();

        var customRole = Role.CreateCustom(Guid.NewGuid(), preTenantAVo, "custom.preserved", "مخصص", "Preserved Custom", "Custom", DateTimeOffset.UtcNow);
        var viewSharePerm = await db.Permissions.FirstAsync(p => p.Code == "platform.view.share");
        db.Roles.Add(customRole);
        db.RolePermissions.Add(RolePermission.Create(Guid.NewGuid(), preTenantAVo, customRole.Id, viewSharePerm.Id, FieldScope.Own, DateTimeOffset.UtcNow));
        await db.SaveChangesAsync();

        await db.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE platform.permissions SET deprecated_at = now() WHERE code = 'platform.view.share'");

        try
        {
            await Task.Delay(30);

            var migration = new Construction.Platform.Infrastructure.Persistence.Migrations.AddRolesAndPermissions();
            var backfillSqlOps = migration.UpOperations
                .OfType<SqlOperation>()
                .Select(op => op.Sql)
                .Where(sql =>
                    sql.StartsWith("INSERT INTO platform.permissions", StringComparison.Ordinal) ||
                    sql.StartsWith("INSERT INTO platform.roles", StringComparison.Ordinal) ||
                    sql.StartsWith("INSERT INTO platform.role_permissions", StringComparison.Ordinal))
                .ToList();

            Assert.Equal(3, backfillSqlOps.Count);

            await using (var rerunConn = await _adminDataSource.OpenConnectionAsync())
            {
                foreach (var sql in backfillSqlOps)
                {
                    await using var cmd = rerunConn.CreateCommand();
                    cmd.CommandText = sql;
                    await cmd.ExecuteNonQueryAsync();
                }
            }

            // System roles: IDs, CreatedAt, and UpdatedAt are 100% unchanged (ON CONFLICT DO NOTHING)
            var systemRolesAfterRerun = await db.Roles
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(r => r.TenantId == preTenantAVo && r.Kind == Role.KindSystem)
                .OrderBy(r => r.Code)
                .Select(r => new { r.Id, r.Code, r.CreatedAt, r.UpdatedAt })
                .ToListAsync();

            Assert.Equal(rolesBeforeRerun, systemRolesAfterRerun);

            // System role grants: IDs, FieldScope, and CreatedAt are 100% unchanged (ON CONFLICT DO NOTHING)
            var systemGrantsAfterRerun = await db.RolePermissions
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(rp => rp.TenantId == preTenantAVo && rp.RoleId != customRole.Id)
                .OrderBy(rp => rp.RoleId)
                .ThenBy(rp => rp.PermissionId)
                .Select(rp => new { rp.Id, rp.RoleId, rp.PermissionId, rp.FieldScope, rp.CreatedAt })
                .ToListAsync();

            Assert.Equal(grantsBeforeRerun, systemGrantsAfterRerun);

            // Custom role & custom grant remain preserved, and deprecated_at was NOT cleared
            Assert.True(await db.Roles.IgnoreQueryFilters().AsNoTracking().AnyAsync(r => r.Id == customRole.Id));
            Assert.Equal(1, await db.RolePermissions.IgnoreQueryFilters().AsNoTracking().CountAsync(rp => rp.RoleId == customRole.Id));

            var viewShareAfter = await db.Permissions.AsNoTracking().SingleAsync(p => p.Code == "platform.view.share");
            Assert.NotNull(viewShareAfter.DeprecatedAt);
        }
        finally
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE platform.permissions SET deprecated_at = NULL WHERE code = 'platform.view.share'");
            await migrator.MigrateAsync();
        }
    }

    [Fact]
    public async Task CreateRole_StarterTenant_CloneTenantAdmin_RejectedByPlanGuard_WithFullAtomicity()
    {
        var (tenantId, admin1Id, _) = await SeedTenantWithTwoAdminsAsync("starterclone", "starter");
        var tenantIdVo = TenantId.From(tenantId);

        var setter = new AsyncLocalTenantContext();
        using var scope = setter.BeginScope(tenantIdVo);
        await using var db = CreateDbContext(_appDataSource, setter);
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var clock = new FixedClock(DateTimeOffset.UtcNow);
        var authCtx = new AuthorizationContext(db, cache, setter, clock, NullLogger<AuthorizationContext>.Instance);
        var roleService = CreateRoleService(db, new PostgresAuditLog(), authCtx, setter, clock);

        var versionBefore = await GetTenantPermissionsVersionAsync(tenantId);
        var roleCountBefore = await db.Roles.AsNoTracking().CountAsync(r => r.TenantId == tenantIdVo);
        var grantCountBefore = await db.RolePermissions.AsNoTracking().CountAsync(rp => rp.TenantId == tenantIdVo);
        var auditCountBefore = await GetTenantAuditCountAsync(tenantId);

        // 1. Starter tenant attempting to clone tenant_admin is rejected (BR-PLT-14: growth-only permissions blocked)
        var rejected = await roleService.CreateRoleAsync(
            tenantId,
            admin1Id,
            new CreateRoleRequest(
                "custom.starter_admin",
                "مدير مخصص",
                "Starter Admin Clone",
                "Attempted clone on starter plan",
                CloneFrom: Role.TenantAdminCode,
                Reason: "Backup starter administrator"));

        Assert.True(rejected.IsFailure);
        Assert.Equal(PlatformErrorCodes.PermissionPlanBlocked, rejected.Error.Code);

        // Full failure atomicity: zero partial roles, grants, audit rows, or permissions_version changes
        Assert.False(await db.Roles.AsNoTracking().AnyAsync(r => r.TenantId == tenantIdVo && r.Code == "custom.starter_admin"));
        Assert.Equal(roleCountBefore, await db.Roles.AsNoTracking().CountAsync(r => r.TenantId == tenantIdVo));
        Assert.Equal(grantCountBefore, await db.RolePermissions.AsNoTracking().CountAsync(rp => rp.TenantId == tenantIdVo));
        Assert.Equal(auditCountBefore, await GetTenantAuditCountAsync(tenantId));
        Assert.Equal(versionBefore, await GetTenantPermissionsVersionAsync(tenantId));

        // 2. Cloning a starter-compatible, non-sensitive role (project_manager) on starter succeeds with 0 growth grants
        var allowed = await roleService.CreateRoleAsync(
            tenantId,
            admin1Id,
            new CreateRoleRequest(
                "custom.starter_pm",
                "مدير مشروع مخصص",
                "Custom Starter PM",
                CloneFrom: "document_controller"));

        Assert.True(allowed.IsSuccess);
        Assert.NotEmpty(allowed.Value.Permissions);
        var growthCodes = PlatformPermissions.Catalog.Where(p => p.MinPlan != "starter").Select(p => p.Code).ToHashSet(StringComparer.Ordinal);
        Assert.DoesNotContain(allowed.Value.Permissions, p => growthCodes.Contains(p.PermissionCode));
    }

    [Fact]
    public async Task CreateRole_GrowthTenant_CloneTenantAdmin_AndSensitiveRoles_EnforcesReason_AuditEvidence_AndCopiesAllGrants()
    {
        var (tenantId, admin1Id, _) = await SeedTenantWithTwoAdminsAsync("growthclone", "growth");
        var tenantIdVo = TenantId.From(tenantId);

        var setter = new AsyncLocalTenantContext();
        using var scope = setter.BeginScope(tenantIdVo);
        await using var db = CreateDbContext(_appDataSource, setter);
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var clock = new FixedClock(DateTimeOffset.UtcNow);
        var authCtx = new AuthorizationContext(db, cache, setter, clock, NullLogger<AuthorizationContext>.Instance);
        var roleService = CreateRoleService(db, new PostgresAuditLog(), authCtx, setter, clock);

        var versionBefore = await GetTenantPermissionsVersionAsync(tenantId);
        var roleCountBefore = await db.Roles.AsNoTracking().CountAsync(r => r.TenantId == tenantIdVo);
        var grantCountBefore = await db.RolePermissions.AsNoTracking().CountAsync(rp => rp.TenantId == tenantIdVo);
        var auditCountBefore = await GetTenantAuditCountAsync(tenantId);

        // 1. Cloning tenant_admin without a reason fails with platform.sensitive_reason_required (BR-PLT-16)
        var missingReason = await roleService.CreateRoleAsync(
            tenantId,
            admin1Id,
            new CreateRoleRequest(
                "custom.no_reason_admin",
                "بدون سبب",
                "No Reason Admin",
                CloneFrom: Role.TenantAdminCode,
                Reason: null));

        Assert.True(missingReason.IsFailure);
        Assert.Equal(PlatformErrorCodes.SensitiveReasonRequired, missingReason.Error.Code);

        // 2. Cloning owner_executive (starter-tier sensitive permissions, no platform.role.manage) with whitespace reason also fails
        var blankReasonExec = await roleService.CreateRoleAsync(
            tenantId,
            admin1Id,
            new CreateRoleRequest(
                "custom.no_reason_exec",
                "تنفيذي",
                "No Reason Executive",
                CloneFrom: "owner_executive",
                Reason: "   "));

        Assert.True(blankReasonExec.IsFailure);
        Assert.Equal(PlatformErrorCodes.SensitiveReasonRequired, blankReasonExec.Error.Code);

        // Verify full failure atomicity after both rejected attempts
        Assert.Equal(roleCountBefore, await db.Roles.AsNoTracking().CountAsync(r => r.TenantId == tenantIdVo));
        Assert.Equal(grantCountBefore, await db.RolePermissions.AsNoTracking().CountAsync(rp => rp.TenantId == tenantIdVo));
        Assert.Equal(auditCountBefore, await GetTenantAuditCountAsync(tenantId));
        Assert.Equal(versionBefore, await GetTenantPermissionsVersionAsync(tenantId));

        // 3. Cloning tenant_admin on growth tenant WITH a reason succeeds and includes platform.role.manage + growth permissions
        const string cloneReason = "Delegated deputy tenant administrator for regional operations";
        var created = await roleService.CreateRoleAsync(
            tenantId,
            admin1Id,
            new CreateRoleRequest(
                "custom.deputy_admin",
                "نائب المدير",
                "Deputy Admin",
                "Cloned from tenant_admin",
                CloneFrom: Role.TenantAdminCode,
                Reason: cloneReason));

        Assert.True(created.IsSuccess);
        var expectedAdminGrants = ModulePermissionCatalog.ApplyDefaultRoleGrants(
                MasterRoleTemplates.All,
                ModulePermissionCatalog.All)
            .Single(t => t.Code == Role.TenantAdminCode)
            .Grants.Select(g => g.PermissionCode)
            .OrderBy(c => c, StringComparer.Ordinal)
            .ToArray();

        var actualGrants = created.Value.Permissions
            .Select(p => p.PermissionCode)
            .OrderBy(c => c, StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(expectedAdminGrants, actualGrants);
        Assert.Contains("platform.role.manage", actualGrants);
        Assert.Contains("platform.approval_policy.manage_custom", actualGrants);
        Assert.Contains("platform.notification.manage_templates", actualGrants);

        // 0 users assigned => permissions_version unchanged
        Assert.Equal(versionBefore, await GetTenantPermissionsVersionAsync(tenantId));

        // Verify transactional canonical 'create' audit evidence (D1 & D2: single create row containing cloned permissions & limits)
        var auditRows = await GetEntityAuditRowsAsync(tenantId, created.Value.Id);
        var roleCreatedAudit = Assert.Single(auditRows);
        Assert.Equal("create", roleCreatedAudit.Action);
        Assert.Equal(cloneReason, roleCreatedAudit.Reason);
        Assert.Contains("tenant_admin", roleCreatedAudit.After);
        Assert.Contains("platform.role.manage", roleCreatedAudit.After);
    }

    [Fact]
    public async Task CreateRole_RoleManageCloneException_AppliesOnlyToDirectSystemTenantAdmin_RejectsTransitiveAndDeprecatedClonesAtomically()
    {
        var (tenantId, admin1Id, _) = await SeedTenantWithTwoAdminsAsync("transclone", "growth");
        var tenantIdVo = TenantId.From(tenantId);

        var setter = new AsyncLocalTenantContext();
        using var scope = setter.BeginScope(tenantIdVo);
        await using var db = CreateDbContext(_appDataSource, setter);
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var clock = new FixedClock(DateTimeOffset.UtcNow);
        var authCtx = new AuthorizationContext(db, cache, setter, clock, NullLogger<AuthorizationContext>.Instance);
        var roleService = CreateRoleService(db, new PostgresAuditLog(), authCtx, setter, clock);

        var directClone = await roleService.CreateRoleAsync(
            tenantId,
            admin1Id,
            new CreateRoleRequest(
                "custom.first_hop_admin",
                "نسخة أولى",
                "First Hop Admin",
                CloneFrom: Role.TenantAdminCode,
                Reason: "Direct clone from system tenant_admin"));
        Assert.True(directClone.IsSuccess);
        Assert.Contains(directClone.Value.Permissions, p => p.PermissionCode == "platform.role.manage");

        var versionBefore = await GetTenantPermissionsVersionAsync(tenantId);
        var roleCountBefore = await db.Roles.AsNoTracking().CountAsync(r => r.TenantId == tenantIdVo);
        var grantCountBefore = await db.RolePermissions.AsNoTracking().CountAsync(rp => rp.TenantId == tenantIdVo);
        var auditCountBefore = await GetTenantAuditCountAsync(tenantId);

        // 1. Transitive clone from custom.first_hop_admin is NOT cloning from system tenant_admin:
        //    must reject the whole operation atomically (never grant platform.role.manage and never partially create without it)
        var transitiveClone = await roleService.CreateRoleAsync(
            tenantId,
            admin1Id,
            new CreateRoleRequest(
                "custom.second_hop_admin",
                "نسخة ثانية",
                "Second Hop Admin",
                CloneFrom: "custom.first_hop_admin",
                Reason: "Attempted transitive clone"));

        Assert.True(transitiveClone.IsFailure);
        Assert.Equal(PlatformErrorCodes.ValidationFailed, transitiveClone.Error.Code);
        Assert.Contains("platform.role.manage", transitiveClone.Error.Message);
        Assert.False(await db.Roles.AsNoTracking().AnyAsync(r => r.TenantId == tenantIdVo && r.Code == "custom.second_hop_admin"));
        Assert.Equal(roleCountBefore, await db.Roles.AsNoTracking().CountAsync(r => r.TenantId == tenantIdVo));
        Assert.Equal(grantCountBefore, await db.RolePermissions.AsNoTracking().CountAsync(rp => rp.TenantId == tenantIdVo));
        Assert.Equal(auditCountBefore, await GetTenantAuditCountAsync(tenantId));
        Assert.Equal(versionBefore, await GetTenantPermissionsVersionAsync(tenantId));

        // 2. Cloning a role holding a newly deprecated permission is also rejected atomically (parity with SetRolePermissionsAsync)
        var sourceCustom = await roleService.CreateRoleAsync(
            tenantId,
            admin1Id,
            new CreateRoleRequest("custom.dep_source", "مصدر", "Dep Source"));
        Assert.True(sourceCustom.IsSuccess);

        var setShare = await roleService.SetRolePermissionsAsync(
            tenantId,
            admin1Id,
            sourceCustom.Value.Id,
            new SetRolePermissionsRequest([new RolePermissionGrantInput("platform.view.share")]));
        Assert.True(setShare.IsSuccess);

        await using (var adminDb = CreateDbContext(_adminDataSource, new AsyncLocalTenantContext()))
        {
            await adminDb.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE platform.permissions SET deprecated_at = now() WHERE code = 'platform.view.share'");
        }

        try
        {
            var depRoleCountBefore = await db.Roles.AsNoTracking().CountAsync(r => r.TenantId == tenantIdVo);
            var depAuditCountBefore = await GetTenantAuditCountAsync(tenantId);

            var depClone = await roleService.CreateRoleAsync(
                tenantId,
                admin1Id,
                new CreateRoleRequest("custom.dep_target", "هدف", "Dep Target", CloneFrom: "custom.dep_source"));

            Assert.True(depClone.IsFailure);
            Assert.Equal(PlatformErrorCodes.ValidationFailed, depClone.Error.Code);
            Assert.Contains("Deprecated permission", depClone.Error.Message);
            Assert.Equal(depRoleCountBefore, await db.Roles.AsNoTracking().CountAsync(r => r.TenantId == tenantIdVo));
            Assert.Equal(depAuditCountBefore, await GetTenantAuditCountAsync(tenantId));
        }
        finally
        {
            await using var restoreDb = CreateDbContext(_adminDataSource, new AsyncLocalTenantContext());
            await restoreDb.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE platform.permissions SET deprecated_at = NULL WHERE code = 'platform.view.share'");
        }
    }

    [Fact]
    public async Task SetRolePermissions_EnforcesPlan_SensitiveReason_RoleManage_SystemRoleImmutability_AndAuditAtomicity()
    {
        var (starterTenantId, starterAdminId, _) = await SeedTenantWithTwoAdminsAsync("setpermstart", "starter");
        var (growthTenantId, growthAdminId, _) = await SeedTenantWithTwoAdminsAsync("setpermgrow", "growth");
        var starterVo = TenantId.From(starterTenantId);
        var growthVo = TenantId.From(growthTenantId);

        // A. Starter tenant: plan-blocked permission rejected atomically
        {
            var setter = new AsyncLocalTenantContext();
            using var scope = setter.BeginScope(starterVo);
            await using var db = CreateDbContext(_appDataSource, setter);
            using var cache = new MemoryCache(new MemoryCacheOptions());
            var clock = new FixedClock(DateTimeOffset.UtcNow);
            var authCtx = new AuthorizationContext(db, cache, setter, clock, NullLogger<AuthorizationContext>.Instance);
            var service = CreateRoleService(db, new PostgresAuditLog(), authCtx, setter, clock);

            var customStarter = await service.CreateRoleAsync(
                starterTenantId, starterAdminId, new CreateRoleRequest("custom.starter_custom", "مخصص", "Starter Custom"));
            Assert.True(customStarter.IsSuccess);

            var verBefore = await GetTenantPermissionsVersionAsync(starterTenantId);
            var auditBefore = await GetTenantAuditCountAsync(starterTenantId);

            var planBlocked = await service.SetRolePermissionsAsync(
                starterTenantId,
                starterAdminId,
                customStarter.Value.Id,
                new SetRolePermissionsRequest([
                    new RolePermissionGrantInput("platform.role.view"),
                    new RolePermissionGrantInput("platform.approval_policy.manage_custom")]));

            Assert.True(planBlocked.IsFailure);
            Assert.Equal(PlatformErrorCodes.PermissionPlanBlocked, planBlocked.Error.Code);
            Assert.Equal(0, await db.RolePermissions.AsNoTracking().CountAsync(rp => rp.TenantId == starterVo && rp.RoleId == customStarter.Value.Id));
            Assert.Equal(auditBefore, await GetTenantAuditCountAsync(starterTenantId));
            Assert.Equal(verBefore, await GetTenantPermissionsVersionAsync(starterTenantId));
        }

        // B. Growth tenant: system-role immutability, platform.role.manage restriction, sensitive reason required & valid sensitive grant with audit
        {
            var setter = new AsyncLocalTenantContext();
            using var scope = setter.BeginScope(growthVo);
            await using var db = CreateDbContext(_appDataSource, setter);
            using var cache = new MemoryCache(new MemoryCacheOptions());
            var clock = new FixedClock(DateTimeOffset.UtcNow);
            var authCtx = new AuthorizationContext(db, cache, setter, clock, NullLogger<AuthorizationContext>.Instance);
            var service = CreateRoleService(db, new PostgresAuditLog(), authCtx, setter, clock);

            var pmSystemRole = await db.Roles.AsNoTracking().FirstAsync(r => r.TenantId == growthVo && r.Code == "project_manager");
            var customGrowth = await service.CreateRoleAsync(
                growthTenantId, growthAdminId, new CreateRoleRequest("custom.compliance_officer", "مسؤول امتثال", "Compliance Officer"));
            Assert.True(customGrowth.IsSuccess);

            var verBefore = await GetTenantPermissionsVersionAsync(growthTenantId);
            var auditBefore = await GetTenantAuditCountAsync(growthTenantId);

            // 1. System role cannot be modified (BR-PLT-14)
            var sysAttempt = await service.SetRolePermissionsAsync(
                growthTenantId,
                growthAdminId,
                pmSystemRole.Id,
                new SetRolePermissionsRequest([new RolePermissionGrantInput("platform.file.view")]));
            Assert.True(sysAttempt.IsFailure);
            Assert.Equal(PlatformErrorCodes.RoleSystemImmutable, sysAttempt.Error.Code);

            // 2. Non-cloned custom role cannot acquire platform.role.manage even on growth with a reason (BR-PLT-14)
            var roleManageAttempt = await service.SetRolePermissionsAsync(
                growthTenantId,
                growthAdminId,
                customGrowth.Value.Id,
                new SetRolePermissionsRequest(
                    [new RolePermissionGrantInput("platform.role.manage")],
                    Reason: "Trying to grant role.manage directly"));
            Assert.True(roleManageAttempt.IsFailure);
            Assert.Equal(PlatformErrorCodes.ValidationFailed, roleManageAttempt.Error.Code);
            Assert.Contains("platform.role.manage", roleManageAttempt.Error.Message);

            // 3. Sensitive permission without reason is rejected atomically (neither sensitive nor non-sensitive grant saved)
            var noReasonAttempt = await service.SetRolePermissionsAsync(
                growthTenantId,
                growthAdminId,
                customGrowth.Value.Id,
                new SetRolePermissionsRequest(
                    [
                        new RolePermissionGrantInput("platform.role.view"),
                        new RolePermissionGrantInput("platform.audit.view")
                    ],
                    Reason: null));
            Assert.True(noReasonAttempt.IsFailure);
            Assert.Equal(PlatformErrorCodes.SensitiveReasonRequired, noReasonAttempt.Error.Code);

            // Verify zero mutations across all three rejected attempts
            Assert.Equal(0, await db.RolePermissions.AsNoTracking().CountAsync(rp => rp.TenantId == growthVo && rp.RoleId == customGrowth.Value.Id));
            Assert.Equal(auditBefore, await GetTenantAuditCountAsync(growthTenantId));
            Assert.Equal(verBefore, await GetTenantPermissionsVersionAsync(growthTenantId));

            // 4. Sensitive permission WITH reason succeeds, increments permissions_version, and records reason in audit_log
            const string validReason = "Quarterly external compliance audit review";
            var okSensitive = await service.SetRolePermissionsAsync(
                growthTenantId,
                growthAdminId,
                customGrowth.Value.Id,
                new SetRolePermissionsRequest(
                    [
                        new RolePermissionGrantInput("platform.role.view", "all"),
                        new RolePermissionGrantInput("platform.audit.view", "all")
                    ],
                    Reason: validReason));

            Assert.True(okSensitive.IsSuccess);
            Assert.Equal(["platform.audit.view", "platform.role.view"], okSensitive.Value.Select(p => p.PermissionCode).ToArray());
            Assert.Equal(verBefore + 1, await GetTenantPermissionsVersionAsync(growthTenantId));

            var roleAudits = await GetEntityAuditRowsAsync(growthTenantId, customGrowth.Value.Id);
            var permAudit = Assert.Single(roleAudits, a => a.Action == "permission_change");
            Assert.Equal(validReason, permAudit.Reason);
            Assert.Contains("platform.audit.view", permAudit.After);
        }
    }

    [Fact]
    public async Task SetRoleLimits_EnforcesBaseCurrency_SystemRoleImmutability_AndFailureAtomicity()
    {
        var (tenantId, admin1Id, _) = await SeedTenantWithTwoAdminsAsync("setlimits", "growth");
        var tenantIdVo = TenantId.From(tenantId);

        var setter = new AsyncLocalTenantContext();
        using var scope = setter.BeginScope(tenantIdVo);
        await using var db = CreateDbContext(_appDataSource, setter);
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var clock = new FixedClock(DateTimeOffset.UtcNow);
        var authCtx = new AuthorizationContext(db, cache, setter, clock, NullLogger<AuthorizationContext>.Instance);
        var service = CreateRoleService(db, new PostgresAuditLog(), authCtx, setter, clock);

        var pmSystemRole = await db.Roles.AsNoTracking().FirstAsync(r => r.TenantId == tenantIdVo && r.Code == "project_manager");
        var customRole = await service.CreateRoleAsync(
            tenantId, admin1Id, new CreateRoleRequest("custom.limit_holder", "معتمد", "Limit Holder"));
        Assert.True(customRole.IsSuccess);

        // 1. System-role limits are immutable (BR-PLT-14)
        var verBeforeSys = await GetTenantPermissionsVersionAsync(tenantId);
        var auditBeforeSys = await GetTenantAuditCountAsync(tenantId);

        var sysAttempt = await service.SetRoleLimitsAsync(
            tenantId,
            admin1Id,
            pmSystemRole.Id,
            new SetRoleLimitsRequest([new RoleLimitInput("procurement.purchase_order", 50000m, "EGP")]));

        Assert.True(sysAttempt.IsFailure);
        Assert.Equal(PlatformErrorCodes.RoleSystemImmutable, sysAttempt.Error.Code);
        Assert.Equal(verBeforeSys, await GetTenantPermissionsVersionAsync(tenantId));
        Assert.Equal(auditBeforeSys, await GetTenantAuditCountAsync(tenantId));

        // 2. Valid limit in tenant base currency (EGP) succeeds
        var initialLimit = await service.SetRoleLimitsAsync(
            tenantId,
            admin1Id,
            customRole.Value.Id,
            new SetRoleLimitsRequest([new RoleLimitInput("procurement.purchase_order", 100000m, "EGP")]));

        Assert.True(initialLimit.IsSuccess);
        var saved = Assert.Single(initialLimit.Value);
        Assert.Equal(100000m, saved.MaxAmount);
        Assert.Equal("EGP", saved.Currency);

        // 3. Mismatched currency (BR-PLT-19) fails atomically without altering existing limits, audit_log, or permissions_version
        var verBeforeMismatch = await GetTenantPermissionsVersionAsync(tenantId);
        var auditBeforeMismatch = await GetTenantAuditCountAsync(tenantId);

        var mismatch = await service.SetRoleLimitsAsync(
            tenantId,
            admin1Id,
            customRole.Value.Id,
            new SetRoleLimitsRequest([
                new RoleLimitInput("procurement.purchase_order", 250000m, "EGP"),
                new RoleLimitInput("contracts.variation_order", 50000m, "USD")]));

        Assert.True(mismatch.IsFailure);
        Assert.Equal(PlatformErrorCodes.ValidationFailed, mismatch.Error.Code);
        Assert.Contains("BR-PLT-19", mismatch.Error.Message);

        var persistedLimits = await db.RoleLimits
            .AsNoTracking()
            .Where(rl => rl.TenantId == tenantIdVo && rl.RoleId == customRole.Value.Id)
            .ToListAsync();
        var untouched = Assert.Single(persistedLimits);
        Assert.Equal("procurement.purchase_order", untouched.RecordType);
        Assert.Equal(100000m, untouched.MaxAmount);
        Assert.Equal("EGP", untouched.Currency);
        Assert.Equal(verBeforeMismatch, await GetTenantPermissionsVersionAsync(tenantId));
        Assert.Equal(auditBeforeMismatch, await GetTenantAuditCountAsync(tenantId));
    }

    [Fact]
    public async Task CanonicalAuditActions_AllRbacOperations_RecordExactCanonicalVerbsSnapshotsAndReasons()
    {
        var (tenantId, admin1Id, admin2Id) = await SeedTenantWithTwoAdminsAsync("canaudit", "growth");
        var tenantIdVo = TenantId.From(tenantId);

        // Seed a limit on a source custom role so cloning exercises both cloned permissions and cloned limits in create.after
        var setter = new AsyncLocalTenantContext();
        using var scope = setter.BeginScope(tenantIdVo);
        await using var db = CreateDbContext(_appDataSource, setter);
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var clock = new FixedClock(DateTimeOffset.UtcNow);
        var authCtx = new AuthorizationContext(db, cache, setter, clock, NullLogger<AuthorizationContext>.Instance);
        var service = CreateRoleService(db, new PostgresAuditLog(), authCtx, setter, clock);

        // 1. Plain role creation -> 'create'
        var plainRole = await service.CreateRoleAsync(
            tenantId, admin1Id, new CreateRoleRequest("custom.audit_source", "مصدر", "Audit Source", "Initial desc"));
        Assert.True(plainRole.IsSuccess);

        // 2. Non-sensitive permission change -> 'permission_change' (D1: applies to all role-permission mutations)
        var nonSensitiveGrant = await service.SetRolePermissionsAsync(
            tenantId,
            admin1Id,
            plainRole.Value.Id,
            new SetRolePermissionsRequest([new RolePermissionGrantInput("platform.role.view", "all")]));
        Assert.True(nonSensitiveGrant.IsSuccess);

        // 3. Role limit change -> 'update' (D2: never 'permission_change')
        var setLimit = await service.SetRoleLimitsAsync(
            tenantId,
            admin1Id,
            plainRole.Value.Id,
            new SetRoleLimitsRequest([new RoleLimitInput("procurement.purchase_order", 75000m, "EGP")]));
        Assert.True(setLimit.IsSuccess);

        // 4. Metadata update -> 'update'
        var updatedMeta = await service.UpdateRoleAsync(
            tenantId,
            admin1Id,
            plainRole.Value.Id,
            new UpdateRoleRequest("مصدر محدث", "Audit Source v2", "Updated desc"));
        Assert.True(updatedMeta.IsSuccess);

        // 5. Sensitive permission grant -> 'permission_change' with mandatory reason
        const string sensitiveReason = "Authorized internal auditor access";
        var sensitiveGrant = await service.SetRolePermissionsAsync(
            tenantId,
            admin1Id,
            plainRole.Value.Id,
            new SetRolePermissionsRequest(
                [
                    new RolePermissionGrantInput("platform.role.view", "all"),
                    new RolePermissionGrantInput("platform.audit.view", "own")
                ],
                Reason: sensitiveReason));
        Assert.True(sensitiveGrant.IsSuccess);

        // 6. Cloned role creation (with sensitive grant + limit) -> single 'create' row including permissions & limits (D2)
        const string cloneReason = "Cloning audit source with limits and sensitive grant";
        var clonedRole = await service.CreateRoleAsync(
            tenantId,
            admin1Id,
            new CreateRoleRequest(
                "custom.audit_cloned",
                "منسوخ",
                "Audit Cloned",
                CloneFrom: "custom.audit_source",
                Reason: cloneReason));
        Assert.True(clonedRole.IsSuccess);

        var clonedRoleAudits = await GetDetailedAuditRowsAsync(tenantId, "role", clonedRole.Value.Id);
        var singleCloneCreate = Assert.Single(clonedRoleAudits);
        Assert.Equal("create", singleCloneCreate.Action);
        Assert.Null(singleCloneCreate.Before);
        Assert.Equal(cloneReason, singleCloneCreate.Reason);
        Assert.Contains("custom.audit_source", singleCloneCreate.After);
        Assert.Contains("platform.audit.view", singleCloneCreate.After);
        Assert.Contains("procurement.purchase_order", singleCloneCreate.After);
        Assert.Contains("75000", singleCloneCreate.After);

        // Verify exact ordered canonical audit trail on plainRole: create -> permission_change -> update -> update -> permission_change
        var plainAudits = await GetDetailedAuditRowsAsync(tenantId, "role", plainRole.Value.Id);
        Assert.Equal(["create", "permission_change", "update", "update", "permission_change"], plainAudits.Select(a => a.Action).ToArray());
        Assert.Contains("procurement.purchase_order", plainAudits[2].After);
        Assert.Contains("Audit Source v2", plainAudits[3].After);
        Assert.Contains("Audit Source", plainAudits[3].Before!);
        Assert.Equal(sensitiveReason, plainAudits[4].Reason);

        // 7. User role assignment -> 'role_change' on entity_type = 'user'
        var assignRes = await service.AssignUserRolesAsync(
            tenantId,
            admin1Id,
            admin2Id,
            new AssignUserRolesRequest(
            [
                new UserRoleAssignmentInput("tenant_admin"),
                new UserRoleAssignmentInput("project_manager")
            ]));
        Assert.True(assignRes.IsSuccess);

        var userAudits = await GetDetailedAuditRowsAsync(tenantId, "user", admin2Id);
        var roleChangeAudit = Assert.Single(userAudits);
        Assert.Equal("role_change", roleChangeAudit.Action);
        Assert.Contains("tenant_admin", roleChangeAudit.Before!);
        Assert.Contains("project_manager", roleChangeAudit.After);

        // 8. Delete unassigned cloned role -> 'delete'
        var deleteRes = await service.DeleteRoleAsync(tenantId, admin1Id, clonedRole.Value.Id);
        Assert.True(deleteRes.IsSuccess);

        var clonedAuditsAfterDelete = await GetDetailedAuditRowsAsync(tenantId, "role", clonedRole.Value.Id);
        Assert.Equal(["create", "delete"], clonedAuditsAfterDelete.Select(a => a.Action).ToArray());
        Assert.Contains("custom.audit_cloned", clonedAuditsAfterDelete[1].Before!);
        Assert.Equal(string.Empty, clonedAuditsAfterDelete[1].After);

        // 9. Automatic TenantRoleProvisioner reconciliation -> 'custom' (SeedTenantWithTwoAdminsAsync ran initial provisioning)
        var tenantAudits = await GetDetailedAuditRowsAsync(tenantId, "tenant", tenantId);
        var reconcileAudit = Assert.Single(tenantAudits);
        Assert.Equal("custom", reconcileAudit.Action);
        Assert.Null(reconcileAudit.UserId);
        Assert.Equal("Automated platform template reconciliation", reconcileAudit.Reason);

        // Zero dotted RBAC audit action names exist anywhere for this tenant
        await using var checkConn = await _adminDataSource.OpenConnectionAsync();
        await using var checkCmd = checkConn.CreateCommand();
        checkCmd.CommandText = "SELECT count(*) FROM platform.audit_log WHERE tenant_id = @tid AND action LIKE 'platform.%';";
        checkCmd.Parameters.AddWithValue("tid", tenantId);
        Assert.Equal(0L, Convert.ToInt64(await checkCmd.ExecuteScalarAsync(), CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task SensitiveGrant_TriggerMatrix_EnforcesReasonOnAllSensitiveMutations_AndStagesOutboxOnlyForGrantsAndExpansions()
    {
        var (tenantId, admin1Id, admin2Id) = await SeedTenantWithTwoAdminsAsync("trigmatrix", "growth");
        var tenantIdVo = TenantId.From(tenantId);

        var setter = new AsyncLocalTenantContext();
        using var scope = setter.BeginScope(tenantIdVo);
        await using var db = CreateDbContext(_appDataSource, setter);
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var clock = new FixedClock(DateTimeOffset.UtcNow);
        var authCtx = new AuthorizationContext(db, cache, setter, clock, NullLogger<AuthorizationContext>.Instance);
        var service = CreateRoleService(db, new PostgresAuditLog(), authCtx, setter, clock);

        var roleRes = await service.CreateRoleAsync(
            tenantId, admin1Id, new CreateRoleRequest("custom.matrix_role", "مصفوفة", "Matrix Role"));
        Assert.True(roleRes.IsSuccess);
        var roleId = roleRes.Value.Id;
        Assert.Empty(await GetTenantOutboxRowsAsync(tenantId));

        // 1. Non-sensitive permission grant -> 0 outbox events
        var nonSens = await service.SetRolePermissionsAsync(
            tenantId, admin1Id, roleId,
            new SetRolePermissionsRequest([new RolePermissionGrantInput("platform.file.view", "own")]));
        Assert.True(nonSens.IsSuccess);
        Assert.Empty(await GetTenantOutboxRowsAsync(tenantId));

        // 2. Adding sensitive permission ('own') -> 1 outbox event
        var addSensOwn = await service.SetRolePermissionsAsync(
            tenantId, admin1Id, roleId,
            new SetRolePermissionsRequest(
                [
                    new RolePermissionGrantInput("platform.file.view", "own"),
                    new RolePermissionGrantInput("platform.audit.view", "own")
                ],
                Reason: "Initial own-scoped audit grant"));
        Assert.True(addSensOwn.IsSuccess);
        Assert.Single(await GetTenantOutboxRowsAsync(tenantId));

        // 3. Expanding non-sensitive permission while keeping sensitive permission at 'own' -> 0 new outbox events, no reason required
        var expandNonSensOnly = await service.SetRolePermissionsAsync(
            tenantId, admin1Id, roleId,
            new SetRolePermissionsRequest(
            [
                new RolePermissionGrantInput("platform.file.view", "all"),
                new RolePermissionGrantInput("platform.audit.view", "own")
            ]));
        Assert.True(expandNonSensOnly.IsSuccess);
        Assert.Single(await GetTenantOutboxRowsAsync(tenantId));

        // 4. Expanding sensitive permission scope ('own' -> 'all'): requires reason AND emits 2nd outbox event
        var expandMissingReason = await service.SetRolePermissionsAsync(
            tenantId, admin1Id, roleId,
            new SetRolePermissionsRequest(
            [
                new RolePermissionGrantInput("platform.file.view", "all"),
                new RolePermissionGrantInput("platform.audit.view", "all")
            ]));
        Assert.True(expandMissingReason.IsFailure);
        Assert.Equal(PlatformErrorCodes.SensitiveReasonRequired, expandMissingReason.Error.Code);
        Assert.Single(await GetTenantOutboxRowsAsync(tenantId));

        var expandWithReason = await service.SetRolePermissionsAsync(
            tenantId, admin1Id, roleId,
            new SetRolePermissionsRequest(
                [
                    new RolePermissionGrantInput("platform.file.view", "all"),
                    new RolePermissionGrantInput("platform.audit.view", "all")
                ],
                Reason: "Expanded audit scope to tenant-wide"));
        Assert.True(expandWithReason.IsSuccess);
        Assert.Equal(2, (await GetTenantOutboxRowsAsync(tenantId)).Count);

        // 5. Narrowing sensitive permission scope ('all' -> 'own'): D4 still requires reason, but emits 0 new outbox events
        var narrowMissingReason = await service.SetRolePermissionsAsync(
            tenantId, admin1Id, roleId,
            new SetRolePermissionsRequest(
            [
                new RolePermissionGrantInput("platform.file.view", "all"),
                new RolePermissionGrantInput("platform.audit.view", "own")
            ]));
        Assert.True(narrowMissingReason.IsFailure);
        Assert.Equal(PlatformErrorCodes.SensitiveReasonRequired, narrowMissingReason.Error.Code);

        var narrowWithReason = await service.SetRolePermissionsAsync(
            tenantId, admin1Id, roleId,
            new SetRolePermissionsRequest(
                [
                    new RolePermissionGrantInput("platform.file.view", "all"),
                    new RolePermissionGrantInput("platform.audit.view", "own")
                ],
                Reason: "Narrowing scope after quarterly review"));
        Assert.True(narrowWithReason.IsSuccess);
        Assert.Equal(2, (await GetTenantOutboxRowsAsync(tenantId)).Count);

        // 6. Revoking sensitive permission: D4 still requires reason, emits 0 new outbox events
        var revokeMissingReason = await service.SetRolePermissionsAsync(
            tenantId, admin1Id, roleId,
            new SetRolePermissionsRequest([new RolePermissionGrantInput("platform.file.view", "all")]));
        Assert.True(revokeMissingReason.IsFailure);
        Assert.Equal(PlatformErrorCodes.SensitiveReasonRequired, revokeMissingReason.Error.Code);

        var revokeWithReason = await service.SetRolePermissionsAsync(
            tenantId, admin1Id, roleId,
            new SetRolePermissionsRequest(
                [new RolePermissionGrantInput("platform.file.view", "all")],
                Reason: "Revoking sensitive audit permission"));
        Assert.True(revokeWithReason.IsSuccess);
        Assert.Equal(2, (await GetTenantOutboxRowsAsync(tenantId)).Count);

        // 7. Limit-only change -> 0 new outbox events
        var limitRes = await service.SetRoleLimitsAsync(
            tenantId, admin1Id, roleId,
            new SetRoleLimitsRequest([new RoleLimitInput("procurement.purchase_order", 20000m, "EGP")]));
        Assert.True(limitRes.IsSuccess);
        Assert.Equal(2, (await GetTenantOutboxRowsAsync(tenantId)).Count);

        // 8. Cloning non-sensitive role ('project_manager') -> 0 new outbox events; cloning sensitive ('owner_executive') -> +1 outbox event
        var cloneNonSens = await service.CreateRoleAsync(
            tenantId, admin1Id, new CreateRoleRequest("custom.pm_clone", "مدير", "PM Clone", CloneFrom: "document_controller"));
        Assert.True(cloneNonSens.IsSuccess);
        Assert.Equal(2, (await GetTenantOutboxRowsAsync(tenantId)).Count);

        var cloneSens = await service.CreateRoleAsync(
            tenantId, admin1Id,
            new CreateRoleRequest("custom.exec_clone", "تنفيذي", "Exec Clone", CloneFrom: "owner_executive", Reason: "Executive delegate"));
        Assert.True(cloneSens.IsSuccess);
        Assert.Equal(3, (await GetTenantOutboxRowsAsync(tenantId)).Count);

        // 9. Zero eligible active tenant_admins -> preserves RBAC mutation & audit, safely skips publishing empty-recipient outbox event
        await using (var adminConn = await _adminDataSource.OpenConnectionAsync())
        {
            await using var deactCmd = adminConn.CreateCommand();
            deactCmd.CommandText = "UPDATE platform.users SET status = 'deactivated' WHERE tenant_id = @tid;";
            deactCmd.Parameters.AddWithValue("tid", tenantId);
            await deactCmd.ExecuteNonQueryAsync();
        }

        var noAdminsSens = await service.SetRolePermissionsAsync(
            tenantId, admin1Id, roleId,
            new SetRolePermissionsRequest(
                [new RolePermissionGrantInput("platform.user.manage", "all")],
                Reason: "Bootstrap emergency role with zero active admins"));
        Assert.True(noAdminsSens.IsSuccess);
        Assert.Equal(3, (await GetTenantOutboxRowsAsync(tenantId)).Count); // Unchanged: no empty-recipient event published

        var auditsAfterNoAdmin = await GetDetailedAuditRowsAsync(tenantId, "role", roleId);
        Assert.Equal("Bootstrap emergency role with zero active admins", auditsAfterNoAdmin.Last().Reason);
    }

    [Fact]
    public async Task SensitiveGrant_TransactionAtomicity_CommitsAndRollsBackRoleAuditAndOutboxTogether()
    {
        var (tenantId, admin1Id, _) = await SeedTenantWithTwoAdminsAsync("txatomic", "growth");
        var tenantIdVo = TenantId.From(tenantId);

        var setter = new AsyncLocalTenantContext();
        using var scope = setter.BeginScope(tenantIdVo);
        await using var db = CreateDbContext(_appDataSource, setter);
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var clock = new FixedClock(DateTimeOffset.UtcNow);
        var authCtx = new AuthorizationContext(db, cache, setter, clock, NullLogger<AuthorizationContext>.Instance);

        var baseService = CreateRoleService(db, new PostgresAuditLog(), authCtx, setter, clock);
        var targetRole = await baseService.CreateRoleAsync(
            tenantId, admin1Id, new CreateRoleRequest("custom.atomic_target", "ذري", "Atomic Target"));
        Assert.True(targetRole.IsSuccess);

        var auditBaseline = await GetTenantAuditCountAsync(tenantId);
        var outboxBaseline = (await GetTenantOutboxRowsAsync(tenantId)).Count;

        // 1. Failure during audit write AFTER _outbox.Publish(envelope) rolls back role_permissions AND outbox
        await using (var failAuditDb = CreateDbContext(_appDataSource, setter))
        {
            var failingService = CreateRoleService(failAuditDb, new ThrowingAuditLog(), authCtx, setter, clock);
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                failingService.SetRolePermissionsAsync(
                    tenantId,
                    admin1Id,
                    targetRole.Value.Id,
                    new SetRolePermissionsRequest(
                        [new RolePermissionGrantInput("platform.audit.view", "all")],
                        Reason: "Should roll back on audit failure")));
        }

        Assert.Equal(0, await db.RolePermissions.AsNoTracking().CountAsync(rp => rp.TenantId == tenantIdVo && rp.RoleId == targetRole.Value.Id));
        Assert.Equal(auditBaseline, await GetTenantAuditCountAsync(tenantId));
        Assert.Equal(outboxBaseline, (await GetTenantOutboxRowsAsync(tenantId)).Count);

        // 2. Failure during SaveChangesAsync (PostgreSQL trigger aborting platform.outbox INSERT) AFTER PostgresAuditLog.WriteAsync
        //    proves audit_log, role_permissions, and outbox all roll back together in PostgreSQL!
        await using (var adminConn = await _adminDataSource.OpenConnectionAsync())
        {
            await using var trigCmd = adminConn.CreateCommand();
            trigCmd.CommandText = $"""
                CREATE OR REPLACE FUNCTION platform.fail_outbox_for_test()
                RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF NEW.tenant_id = '{tenantId}' THEN
                        RAISE EXCEPTION 'simulated_outbox_insert_failure';
                    END IF;
                    RETURN NEW;
                END $$;

                CREATE TRIGGER trg_fail_outbox_for_test
                    BEFORE INSERT ON platform.outbox
                    FOR EACH ROW EXECUTE FUNCTION platform.fail_outbox_for_test();
                """;
            await trigCmd.ExecuteNonQueryAsync();
        }

        try
        {
            await using var failOutboxDb = CreateDbContext(_appDataSource, setter);
            var realAuditService = CreateRoleService(failOutboxDb, new PostgresAuditLog(), authCtx, setter, clock);

            await Assert.ThrowsAsync<DbUpdateException>(() =>
                realAuditService.SetRolePermissionsAsync(
                    tenantId,
                    admin1Id,
                    targetRole.Value.Id,
                    new SetRolePermissionsRequest(
                        [new RolePermissionGrantInput("platform.audit.view", "all")],
                        Reason: "Should roll back audit and grant when outbox insert fails")));
        }
        finally
        {
            await using var adminConn = await _adminDataSource.OpenConnectionAsync();
            await using var dropTrig = adminConn.CreateCommand();
            dropTrig.CommandText = """
                DROP TRIGGER IF EXISTS trg_fail_outbox_for_test ON platform.outbox;
                DROP FUNCTION IF EXISTS platform.fail_outbox_for_test();
                """;
            await dropTrig.ExecuteNonQueryAsync();
        }

        // Neither audit_log nor role_permissions nor outbox persisted!
        Assert.Equal(0, await db.RolePermissions.AsNoTracking().CountAsync(rp => rp.TenantId == tenantIdVo && rp.RoleId == targetRole.Value.Id));
        Assert.Equal(auditBaseline, await GetTenantAuditCountAsync(tenantId));
        Assert.Equal(outboxBaseline, (await GetTenantOutboxRowsAsync(tenantId)).Count);

        // 3. Clean execution commits role_permissions, audit_log, and platform.outbox atomically with matching correlation_id
        await using var okDb = CreateDbContext(_appDataSource, setter);
        var okService = CreateRoleService(okDb, new PostgresAuditLog(), authCtx, setter, clock);
        var committed = await okService.SetRolePermissionsAsync(
            tenantId,
            admin1Id,
            targetRole.Value.Id,
            new SetRolePermissionsRequest(
                [new RolePermissionGrantInput("platform.audit.view", "all")],
                Reason: "Atomic commit verification"));
        Assert.True(committed.IsSuccess);

        var outboxRows = await GetTenantOutboxRowsAsync(tenantId);
        var outboxRow = Assert.Single(outboxRows);
        var roleAudits = await GetDetailedAuditRowsAsync(tenantId, "role", targetRole.Value.Id);
        var permAudit = Assert.Single(roleAudits, a => a.Action == "permission_change");
        Assert.Equal(outboxRow.Id, permAudit.CorrelationId);
    }

    [Fact]
    public async Task SensitiveGrant_EndToEnd_Templates_PointInTimeSnapshot_PiiExclusion_RogueDemotion_AndCrossTenantRlsIsolation()
    {
        // 1. Verify all 4 seeded global PLT.SECURITY.SENSITIVE_GRANT templates exist in PostgreSQL (and survive Down + Up)
        await using (var migDb = CreateDbContext(_adminDataSource, new AsyncLocalTenantContext()))
        {
            var migrator = migDb.Database.GetService<IMigrator>();
            await migrator.MigrateAsync("20261125160000_AddRolesAndPermissions");

            await using (var checkConn = await _adminDataSource.OpenConnectionAsync())
            {
                await using var countRemoved = checkConn.CreateCommand();
                countRemoved.CommandText = "SELECT count(*) FROM platform.notification_templates WHERE code = 'PLT.SECURITY.SENSITIVE_GRANT';";
                Assert.Equal(0L, Convert.ToInt64(await countRemoved.ExecuteScalarAsync(), CultureInfo.InvariantCulture));

                // Existing PLT-209 templates untouched by Down()
                await using var countExisting = checkConn.CreateCommand();
                countExisting.CommandText = "SELECT count(*) FROM platform.notification_templates WHERE code = 'approval.requested';";
                Assert.Equal(4L, Convert.ToInt64(await countExisting.ExecuteScalarAsync(), CultureInfo.InvariantCulture));
            }

            await migrator.MigrateAsync();
        }

        var (tenantA, adminA1Ar, adminA2En) = await SeedTenantWithTwoAdminsAsync("e2ea", "growth");
        var (tenantB, adminB1, _) = await SeedTenantWithTwoAdminsAsync("e2eb", "growth");
        var tenantAVo = TenantId.From(tenantA);
        var now = DateTimeOffset.Parse("2026-11-26T00:30:00Z", CultureInfo.InvariantCulture); // 02:30 Cairo (inside overnight quiet hours 21:00-06:30!)
        var today = DateOnly.FromDateTime(now.UtcDateTime);

        var deactivatedAdminA3 = Guid.NewGuid();
        var expiredAdminA4 = Guid.NewGuid();
        var futureAdminA5 = Guid.NewGuid();
        var regularPmA6 = Guid.NewGuid();

        await using (var setupDb = CreateDbContext(_adminDataSource, new AsyncLocalTenantContext()))
        {
            // Configure adminA2En with 'en' locale; adminA1Ar already defaults to 'ar'
            await setupDb.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE platform.users SET locale = 'en', email = 'secret-admin2@acme.test', full_name_en = 'Secret Admin Two' WHERE id = {adminA2En}");
            await setupDb.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE platform.users SET locale = 'ar', email = 'secret-admin1@acme.test', full_name_ar = 'مدير سري أول' WHERE id = {adminA1Ar}");

            var uDeact = User.Create(deactivatedAdminA3, tenantAVo, "deact@acme.test", "معطل", "Deactivated Admin");
            uDeact.SetPassword("h", now);
            uDeact.Deactivate(adminA1Ar, "Terminated", now);

            var uExpired = User.Create(expiredAdminA4, tenantAVo, "expired@acme.test", "منتهي", "Expired Admin");
            uExpired.SetPassword("h", now);

            var uFuture = User.Create(futureAdminA5, tenantAVo, "future@acme.test", "مستقبلي", "Future Admin");
            uFuture.SetPassword("h", now);

            var uPm = User.Create(regularPmA6, tenantAVo, "pm@acme.test", "مدير مشروع", "PM User");
            uPm.SetPassword("h", now);

            setupDb.Users.AddRange(uDeact, uExpired, uFuture, uPm);
            await setupDb.SaveChangesAsync();

            var adminRoleA = await setupDb.Roles.IgnoreQueryFilters().FirstAsync(r => r.TenantId == tenantAVo && r.Code == Role.TenantAdminCode);
            var pmRoleA = await setupDb.Roles.IgnoreQueryFilters().FirstAsync(r => r.TenantId == tenantAVo && r.Code == "project_manager");

            setupDb.UserRoles.AddRange(
                UserRole.Create(Guid.NewGuid(), tenantAVo, deactivatedAdminA3, adminRoleA.Id, null, null, now, adminA1Ar),
                UserRole.Create(Guid.NewGuid(), tenantAVo, expiredAdminA4, adminRoleA.Id, today.AddDays(-10), today.AddDays(-1), now, adminA1Ar),
                UserRole.Create(Guid.NewGuid(), tenantAVo, futureAdminA5, adminRoleA.Id, today.AddDays(1), today.AddDays(10), now, adminA1Ar),
                UserRole.Create(Guid.NewGuid(), tenantAVo, regularPmA6, pmRoleA.Id, null, null, now, adminA1Ar));
            await setupDb.SaveChangesAsync();
        }

        // Build Worker-equivalent DI container pointing at live _appConnStr (role 'app', NOSUPERUSER NOBYPASSRLS)
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = _appConnStr,
                ["Modules:Platform"] = "true",
                ["Platform:Jobs:Store"] = "InMemory",
                ["Identity:JwtSigningKey"] = "live-pg-rbac-test-signing-key-min-32-bytes!!"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(config);
        services.AddLogging();
        services.AddSingleton<AsyncLocalTenantContext>();
        services.AddSingleton<ITenantContext>(sp => sp.GetRequiredService<AsyncLocalTenantContext>());
        services.AddSingleton<ITenantSetter>(sp => sp.GetRequiredService<AsyncLocalTenantContext>());
        services.AddPlatformInfrastructure(config);
        services.AddPlatformWorkerJobs(config, allowInMemoryStores: true);

        await using var sp = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateScopes = true,
            ValidateOnBuild = true
        });

        var tenantSetter = sp.GetRequiredService<ITenantSetter>();

        // Verify all 4 global templates are visible to 'app' via PostgresNotificationService.ListTemplatesAsync
        using (tenantSetter.BeginScope(tenantAVo))
        await using (var tplScope = sp.CreateAsyncScope())
        {
            var reader = tplScope.ServiceProvider.GetRequiredService<INotificationReader>();
            var allTemplates = await reader.ListTemplatesAsync();
            var sensitiveTemplates = allTemplates.Where(t => t.Code == "PLT.SECURITY.SENSITIVE_GRANT").ToList();
            Assert.Equal(4, sensitiveTemplates.Count);
            Assert.All(sensitiveTemplates, t =>
            {
                Assert.Equal("security", t.Category);
                Assert.True(t.IsMandatory);
                Assert.Equal("active", t.Status);
                Assert.Contains("{{permission}}", t.Body, StringComparison.Ordinal);
                Assert.Contains("{{roleName}}", t.Body, StringComparison.Ordinal);
                Assert.DoesNotContain("{{userName}}", t.Body, StringComparison.Ordinal);
            });

            // AdminA1Ar attempts to opt out of 'security' email notifications AND set quiet hours -> mandatory security overrides both (BR-PLT-112 & BR-PLT-113)
            var prefRes = await reader.UpsertPreferenceAsync(
                adminA1Ar,
                new UpdateNotificationPreferenceRequest("security", "email", Enabled: false, "off", new TimeOnly(0, 0), new TimeOnly(23, 59)));
            Assert.True(prefRes.IsSuccess);
        }

        // 2. Grant sensitive permission on custom role in Tenant A inside RoleService transaction
        Guid targetRoleId;
        const string confidentialReason = "SENSITIVE_INTERNAL_INVESTIGATION_REASON_991";
        {
            using var scopeA = tenantSetter.BeginScope(tenantAVo);
            await using var db = CreateDbContext(_appDataSource, sp.GetRequiredService<AsyncLocalTenantContext>());
            using var cache = new MemoryCache(new MemoryCacheOptions());
            var clock = new FixedClock(now);
            var authCtx = new AuthorizationContext(db, cache, tenantSetter, clock, NullLogger<AuthorizationContext>.Instance);
            var roleService = CreateRoleService(db, new PostgresAuditLog(), authCtx, sp.GetRequiredService<AsyncLocalTenantContext>(), clock);

            var createdRole = await roleService.CreateRoleAsync(
                tenantA, adminA1Ar, new CreateRoleRequest("custom.sec_auditor", "مدقق أمني", "Security Auditor"));
            Assert.True(createdRole.IsSuccess);
            targetRoleId = createdRole.Value.Id;

            var grantRes = await roleService.SetRolePermissionsAsync(
                tenantA,
                adminA1Ar,
                targetRoleId,
                new SetRolePermissionsRequest(
                    [
                        new RolePermissionGrantInput("platform.audit.view", "all"),
                        new RolePermissionGrantInput("platform.user.manage", "own")
                    ],
                    Reason: confidentialReason));
            Assert.True(grantRes.IsSuccess);

            // 3. Rogue-admin scenario: demote adminA2En BEFORE the outbox worker processes the event!
            var demoteRes = await roleService.AssignUserRolesAsync(
                tenantA,
                adminA1Ar,
                adminA2En,
                new AssignUserRolesRequest([new UserRoleAssignmentInput("project_manager")]));
            Assert.True(demoteRes.IsSuccess);
        }

        // 4. Inspect raw platform.outbox row in PostgreSQL: verify point-in-time snapshot AND zero PII / reason leakage
        var stagedOutbox = Assert.Single(await GetTenantOutboxRowsAsync(tenantA));
        Assert.Equal(SensitivePermissionGrantedEvent.EventTypeName, stagedOutbox.Type);
        Assert.DoesNotContain("@", stagedOutbox.Payload, StringComparison.Ordinal);
        Assert.DoesNotContain("secret-admin", stagedOutbox.Payload, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Secret Admin Two", stagedOutbox.Payload, StringComparison.Ordinal);
        Assert.DoesNotContain("مدير سري أول", stagedOutbox.Payload, StringComparison.Ordinal);
        Assert.DoesNotContain(confidentialReason, stagedOutbox.Payload, StringComparison.Ordinal);

        var deserializedPayload = JsonSerializer.Deserialize<SensitivePermissionGrantedEvent>(
            stagedOutbox.Payload,
            JsonSerializerOptions.Web);
        Assert.NotNull(deserializedPayload);
        Assert.Equal(stagedOutbox.Id, deserializedPayload!.IntentId);
        Assert.Equal(2, deserializedPayload.Recipients.Count);
        Assert.Contains(deserializedPayload.Recipients, r => r.UserId == adminA1Ar && r.Locale == "ar");
        Assert.Contains(deserializedPayload.Recipients, r => r.UserId == adminA2En && r.Locale == "en");

        // 5. Dispatch through the real PostgresOutboxRepository + OutboxDispatcher + CompositeOutboxConsumerRegistry + PostgresNotificationService
        var outboxRepo = new PostgresOutboxRepository(async ct => await _adminDataSource.OpenConnectionAsync(ct));
        var registry = sp.GetRequiredService<IOutboxConsumerRegistry>();
        var dispatcher = new OutboxDispatcher(outboxRepo, tenantSetter, registry.DeliverAsync, "live-pg-worker", new FixedClock(now));

        while (await dispatcher.ProcessBatchAsync() > 0)
        {
        }

        // Verify outbox message marked dispatched_at
        var afterDispatchOutbox = Assert.Single(await GetTenantOutboxRowsAsync(tenantA));
        Assert.NotNull(afterDispatchOutbox.DispatchedAt);
        Assert.Null(afterDispatchOutbox.DeadAt);

        // 6. Verify persisted in-app notifications & mandatory email deliveries under Tenant A RLS ('app' role)
        using (tenantSetter.BeginScope(tenantAVo))
        await using (var readScope = sp.CreateAsyncScope())
        {
            var reader = readScope.ServiceProvider.GetRequiredService<INotificationReader>();
            Assert.Equal(1L, await reader.UnreadCountAsync(adminA1Ar));
            Assert.Equal(1L, await reader.UnreadCountAsync(adminA2En));
            Assert.Equal(0L, await reader.UnreadCountAsync(deactivatedAdminA3));
            Assert.Equal(0L, await reader.UnreadCountAsync(expiredAdminA4));
            Assert.Equal(0L, await reader.UnreadCountAsync(futureAdminA5));
            Assert.Equal(0L, await reader.UnreadCountAsync(regularPmA6));
        }

        await using (var verifyNotifConnA = await _appDataSource.OpenConnectionAsync())
        {
            await using var txNotifA = await verifyNotifConnA.BeginTransactionAsync();
            await using (var setNotifA = verifyNotifConnA.CreateCommand())
            {
                setNotifA.Transaction = txNotifA;
                setNotifA.CommandText = $"SELECT set_config('app.tenant_id', '{tenantA}', true);";
                await setNotifA.ExecuteNonQueryAsync();
            }

            await using var notifCmd = verifyNotifConnA.CreateCommand();
            notifCmd.Transaction = txNotifA;
            notifCmd.CommandText = """
                SELECT recipient_id, intent_id, template_code, category, title, body, link, entity_type, entity_id, priority, dedupe_key
                FROM platform.notifications
                ORDER BY created_at, id;
                """;

            var persistedNotifications = new List<(
                Guid RecipientId,
                Guid IntentId,
                string TemplateCode,
                string Category,
                string Title,
                string Body,
                string? Link,
                string? EntityType,
                Guid? EntityId,
                string Priority,
                string? DedupeKey)>();

            await using (var nr = await notifCmd.ExecuteReaderAsync())
            {
                while (await nr.ReadAsync())
                {
                    persistedNotifications.Add((
                        nr.GetGuid(0),
                        nr.GetGuid(1),
                        nr.GetString(2),
                        nr.GetString(3),
                        nr.GetString(4),
                        nr.GetString(5),
                        nr.IsDBNull(6) ? null : nr.GetString(6),
                        nr.IsDBNull(7) ? null : nr.GetString(7),
                        nr.IsDBNull(8) ? null : nr.GetGuid(8),
                        nr.GetString(9),
                        nr.IsDBNull(10) ? null : nr.GetString(10)));
                }
            }

            Assert.Equal(2, persistedNotifications.Count);

            var n1 = Assert.Single(persistedNotifications, n => n.RecipientId == adminA1Ar);
            Assert.Equal(stagedOutbox.Id, n1.IntentId);
            Assert.Equal("PLT.SECURITY.SENSITIVE_GRANT", n1.TemplateCode);
            Assert.Equal("security", n1.Category);
            Assert.Equal("high", n1.Priority);
            Assert.Null(n1.Link);
            Assert.Equal("role", n1.EntityType);
            Assert.Equal(targetRoleId, n1.EntityId);
            Assert.Null(n1.DedupeKey);
            Assert.Equal("تم منح صلاحية حساسة", n1.Title);
            Assert.Contains("platform.audit.view, platform.user.manage", n1.Body, StringComparison.Ordinal);
            Assert.Contains("مدقق أمني", n1.Body, StringComparison.Ordinal);
            Assert.DoesNotContain("{{", n1.Body, StringComparison.Ordinal);

            // Demoted co-admin adminA2En STILL received the in-app security alert from the point-in-time snapshot!
            var n2 = Assert.Single(persistedNotifications, n => n.RecipientId == adminA2En);
            Assert.Equal(stagedOutbox.Id, n2.IntentId);
            Assert.Equal("Sensitive permission granted", n2.Title);
            Assert.Contains("platform.audit.view, platform.user.manage", n2.Body, StringComparison.Ordinal);
            Assert.Contains("Security Auditor", n2.Body, StringComparison.Ordinal);
            Assert.DoesNotContain("{{", n2.Body, StringComparison.Ordinal);

            await txNotifA.CommitAsync();
        }

        // Verify mandatory 'in_app' (delivered) and 'email' (queued immediately, bypassing opt-out & quiet hours) deliveries
        await using (var appConnA = await _appDataSource.OpenConnectionAsync())
        {
            await using var txA = await appConnA.BeginTransactionAsync();
            await using (var setA = appConnA.CreateCommand())
            {
                setA.Transaction = txA;
                setA.CommandText = $"SELECT set_config('app.tenant_id', '{tenantA}', true);";
                await setA.ExecuteNonQueryAsync();
            }

            await using var delCmd = appConnA.CreateCommand();
            delCmd.Transaction = txA;
            delCmd.CommandText = """
                SELECT n.recipient_id, d.channel, d.status
                FROM platform.notification_deliveries d
                JOIN platform.notifications n ON n.id = d.notification_id
                ORDER BY d.channel;
                """;
            var deliveries = new List<(Guid RecipientId, string Channel, string Status)>();
            await using (var r = await delCmd.ExecuteReaderAsync())
            {
                while (await r.ReadAsync())
                {
                    deliveries.Add((r.GetGuid(0), r.GetString(1), r.GetString(2)));
                }
            }

            Assert.Equal(4, deliveries.Count);
            Assert.Contains(deliveries, d => d.RecipientId == adminA1Ar && d.Channel == "in_app" && d.Status == "delivered");
            Assert.Contains(deliveries, d => d.RecipientId == adminA1Ar && d.Channel == "email" && d.Status == "queued");
            Assert.Contains(deliveries, d => d.RecipientId == adminA2En && d.Channel == "in_app" && d.Status == "delivered");
            Assert.Contains(deliveries, d => d.RecipientId == adminA2En && d.Channel == "email" && d.Status == "queued");

            await txA.CommitAsync();
        }

        // 7. Verify strict Tenant B RLS isolation: 0 notifications and 0 deliveries exist or are visible in Tenant B
        await using (var appConnB = await _appDataSource.OpenConnectionAsync())
        {
            await using var txB = await appConnB.BeginTransactionAsync();
            await using (var setB = appConnB.CreateCommand())
            {
                setB.Transaction = txB;
                setB.CommandText = $"SELECT set_config('app.tenant_id', '{tenantB}', true);";
                await setB.ExecuteNonQueryAsync();
            }

            await using var countNotifB = appConnB.CreateCommand();
            countNotifB.Transaction = txB;
            countNotifB.CommandText = "SELECT count(*) FROM platform.notifications;";
            Assert.Equal(0L, Convert.ToInt64(await countNotifB.ExecuteScalarAsync(), CultureInfo.InvariantCulture));

            await using var countDelivB = appConnB.CreateCommand();
            countDelivB.Transaction = txB;
            countDelivB.CommandText = "SELECT count(*) FROM platform.notification_deliveries;";
            Assert.Equal(0L, Convert.ToInt64(await countDelivB.ExecuteScalarAsync(), CultureInfo.InvariantCulture));

            Assert.NotEqual(adminA1Ar, adminB1);
            await txB.CommitAsync();
        }
    }

    [Fact]
    public async Task SensitiveGrant_PartialRollback_NonBlockingLaterGrant_CrashRedelivery_AndConsumerIntentIdIdempotency()
    {
        var (tenantId, admin1Id, admin2Id) = await SeedTenantWithTwoAdminsAsync("idemp", "growth");
        var tenantIdVo = TenantId.From(tenantId);
        var now = DateTimeOffset.UtcNow;

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = _appConnStr,
                ["Modules:Platform"] = "true",
                ["Platform:Jobs:Store"] = "InMemory",
                ["Identity:JwtSigningKey"] = "live-pg-idempotency-signing-key-32-bytes!!"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(config);
        services.AddLogging();
        services.AddSingleton<AsyncLocalTenantContext>();
        services.AddSingleton<ITenantContext>(sp => sp.GetRequiredService<AsyncLocalTenantContext>());
        services.AddSingleton<ITenantSetter>(sp => sp.GetRequiredService<AsyncLocalTenantContext>());
        services.AddPlatformInfrastructure(config);
        services.AddPlatformWorkerJobs(config, allowInMemoryStores: true);

        await using var sp = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateScopes = true,
            ValidateOnBuild = true
        });

        var tenantSetter = sp.GetRequiredService<ITenantSetter>();

        // Stage sensitive grant #1 via RoleService
        Guid clonedRoleId;
        using (tenantSetter.BeginScope(tenantIdVo))
        await using (var db = CreateDbContext(_appDataSource, sp.GetRequiredService<AsyncLocalTenantContext>()))
        {
            using var cache = new MemoryCache(new MemoryCacheOptions());
            var clock = new FixedClock(now);
            var authCtx = new AuthorizationContext(db, cache, tenantSetter, clock, NullLogger<AuthorizationContext>.Instance);
            var roleService = CreateRoleService(db, new PostgresAuditLog(), authCtx, sp.GetRequiredService<AsyncLocalTenantContext>(), clock);

            var custom = await roleService.CreateRoleAsync(
                tenantId, admin1Id,
                new CreateRoleRequest("custom.idemp_exec", "مكرر", "Idemp Exec", CloneFrom: "owner_executive", Reason: "Idempotency & replay test"));
            Assert.True(custom.IsSuccess);
            clonedRoleId = custom.Value.Id;
        }

        var originalOutbox = Assert.Single(await GetTenantOutboxRowsAsync(tenantId));
        var originalEventId = originalOutbox.Id;

        var outboxRepo = new PostgresOutboxRepository(async ct => await _adminDataSource.OpenConnectionAsync(ct));
        var registry = sp.GetRequiredService<IOutboxConsumerRegistry>();

        // 1. Simulate mid-enqueue failure on Recipient #2 inside PostgresNotificationService's transaction:
        //    Trigger aborts INSERT into platform.notifications ONLY for admin2Id AFTER admin1Id succeeded in the loop,
        //    proving that a failed recipient rolls back ALL recipients (zero partial commit!).
        await using (var adminConn = await _adminDataSource.OpenConnectionAsync())
        {
            await using var trigCmd = adminConn.CreateCommand();
            trigCmd.CommandText = $"""
                CREATE OR REPLACE FUNCTION platform.fail_second_recipient_for_test()
                RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF NEW.tenant_id = '{tenantId}' AND NEW.recipient_id = '{admin2Id}' THEN
                        RAISE EXCEPTION 'simulated_second_recipient_failure';
                    END IF;
                    RETURN NEW;
                END $$;

                CREATE TRIGGER trg_fail_second_recipient_for_test
                    BEFORE INSERT ON platform.notifications
                    FOR EACH ROW EXECUTE FUNCTION platform.fail_second_recipient_for_test();
                """;
            await trigCmd.ExecuteNonQueryAsync();
        }

        try
        {
            var failingDispatcher = new OutboxDispatcher(outboxRepo, tenantSetter, registry.DeliverAsync, "w-partial-fail", new FixedClock(now));
            await DrainTenantOutboxAttemptAsync(tenantId);
            await failingDispatcher.ProcessBatchAsync();

            // Verify ZERO partial notifications or deliveries committed for admin1Id or admin2Id!
            Assert.Equal(0L, await CountTenantNotificationsAsync(tenantId));
            Assert.Equal(0L, await CountTenantNotificationDeliveriesAsync(tenantId));

            // Drive remaining 4 attempts to transition this message into platform.outbox_dead (5 failures total)
            for (var attempt = 2; attempt <= 5; attempt++)
            {
                await MakeOutboxMessageDueAsync(originalEventId);
                await failingDispatcher.ProcessBatchAsync();
            }
        }
        finally
        {
            await using var adminConn = await _adminDataSource.OpenConnectionAsync();
            await using var dropCmd = adminConn.CreateCommand();
            dropCmd.CommandText = """
                DROP TRIGGER IF EXISTS trg_fail_second_recipient_for_test ON platform.notifications;
                DROP FUNCTION IF EXISTS platform.fail_second_recipient_for_test();
                """;
            await dropCmd.ExecuteNonQueryAsync();
        }

        Assert.Equal(0L, await CountTenantNotificationsAsync(tenantId));
        var deadOriginalBeforeReplay = Assert.Single(await GetTenantOutboxRowsAsync(tenantId));
        Assert.NotNull(deadOriginalBeforeReplay.DeadAt);
        Assert.Null(deadOriginalBeforeReplay.DispatchedAt);

        // 2. While event #1 is STILL in unresolved open dead-letter state, create a distinct later sensitive-grant event #2
        //    on the SAME role and prove OutboxDispatcher + PostgresOutboxRepository.ClaimBatchAsync claims & delivers #2 immediately!
        using (tenantSetter.BeginScope(tenantIdVo))
        await using (var db2 = CreateDbContext(_appDataSource, sp.GetRequiredService<AsyncLocalTenantContext>()))
        {
            using var cache2 = new MemoryCache(new MemoryCacheOptions());
            var clock2 = new FixedClock(DateTimeOffset.UtcNow);
            var authCtx2 = new AuthorizationContext(db2, cache2, tenantSetter, clock2, NullLogger<AuthorizationContext>.Instance);
            var roleService2 = CreateRoleService(db2, new PostgresAuditLog(), authCtx2, sp.GetRequiredService<AsyncLocalTenantContext>(), clock2);

            var secondSensitiveGrant = await roleService2.SetRolePermissionsAsync(
                tenantId,
                admin1Id,
                clonedRoleId,
                new SetRolePermissionsRequest(
                    [new RolePermissionGrantInput("platform.number_series.manage", "all")],
                    Reason: "Distinct later sensitive grant while earlier event is dead-lettered"));
            Assert.True(secondSensitiveGrant.IsSuccess);
        }

        var rowsBeforeReplay = await GetTenantOutboxRowsAsync(tenantId);
        Assert.Equal(2, rowsBeforeReplay.Count);
        var laterEvent = Assert.Single(rowsBeforeReplay, o => o.Id != originalEventId);
        Assert.NotEqual(originalOutbox.AggregateId, laterEvent.AggregateId);

        var healthyDispatcher = new OutboxDispatcher(outboxRepo, tenantSetter, registry.DeliverAsync, "w-healthy", new SystemClock());
        await DrainTenantOutboxAttemptAsync(tenantId);
        var laterClaimedCount = await healthyDispatcher.ProcessBatchAsync();
        Assert.True(laterClaimedCount >= 1);

        var laterAfterDispatch = Assert.Single(await GetTenantOutboxRowsAsync(tenantId), o => o.Id == laterEvent.Id);
        Assert.NotNull(laterAfterDispatch.DispatchedAt);
        Assert.Equal(2L, await CountTenantNotificationsAsync(tenantId)); // 2 admins received event #2
        Assert.Equal(4L, await CountTenantNotificationDeliveriesAsync(tenantId));
        Assert.All(await GetTenantNotificationIntentIdsAsync(tenantId), id => Assert.Equal(laterEvent.Id, id));

        // 3. Replay the dead-lettered event #1 via DeadLetterService.ReplayAsync (as role 'app' under RLS):
        //    ReplayAsync mints a NEW OutboxMessage.Id while preserving payload.IntentId == originalEventId.
        DeadLetterMutationResult replayResult;
        await using (var dlScope = sp.CreateAsyncScope())
        {
            var deadLetterService = dlScope.ServiceProvider.GetRequiredService<IDeadLetterStore>();
            var deadItems = await deadLetterService.ListAsync(
                tenantId,
                SensitivePermissionGrantedEvent.EventTypeName,
                "open",
                DateTimeOffset.UtcNow.AddDays(1),
                Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffffff"),
                10);
            var deadItem = Assert.Single(deadItems);
            Assert.Equal(originalEventId, deadItem.OriginalEventId);

            replayResult = await deadLetterService.ReplayAsync(tenantId, admin1Id, deadItem.Id, "Fixed notification DB fault");
        }

        Assert.Equal(DeadLetterResolutionState.Resolved, replayResult.State);
        Assert.NotEqual(originalEventId, replayResult.EventId); // Proves outbox.id changed on replay!

        // 4. PLT-107 consumer-side IntentId idempotency check:
        //    Note: On main (486089d), closed PLT-204's DeadLetterService.ReplayAsync leaves the superseded dead row's
        //    dispatched_at = NULL, so PostgresOutboxRepository.ClaimBatchAsync pickup of replayed dead letters is a
        //    PLT-204 concern outside PLT-107. Direct registry.DeliverAsync() intentionally bypasses ClaimBatchAsync
        //    to verify PLT-107's handler uses payload.IntentId (not envelope.EventId) and remains idempotent across
        //    repeated deliveries of the replayed message.
        var replayedOutbox = Assert.Single(await GetTenantOutboxRowsAsync(tenantId), o => o.Id == replayResult.EventId);
        Assert.Null(replayedOutbox.DeadAt);

        await registry.DeliverAsync(replayedOutbox, CancellationToken.None);

        // Both admins now have notifications for BOTH event #2 (laterEvent.Id) AND replayed event #1 (originalEventId — NOT replayResult.EventId!)
        Assert.Equal(4L, await CountTenantNotificationsAsync(tenantId));
        Assert.Equal(8L, await CountTenantNotificationDeliveriesAsync(tenantId));
        var recordedIntentIds = await GetTenantNotificationIntentIdsAsync(tenantId);
        Assert.Equal(2, recordedIntentIds.Count(id => id == originalEventId));
        Assert.Equal(2, recordedIntentIds.Count(id => id == laterEvent.Id));
        Assert.DoesNotContain(replayResult.EventId, recordedIntentIds);

        // Re-delivering the replayed envelope a second time creates zero duplicates
        await registry.DeliverAsync(replayedOutbox, CancellationToken.None);
        Assert.Equal(4L, await CountTenantNotificationsAsync(tenantId));
        Assert.Equal(8L, await CountTenantNotificationDeliveriesAsync(tenantId));

        // 5. Simulate crash-before-ack redelivery through the REAL ClaimBatchAsync + OutboxDispatcher path on laterEvent:
        //    Clear dispatched_at on laterEvent in PostgreSQL so ClaimBatchAsync reclaims and redelivers it!
        await using (var resetConn = await _adminDataSource.OpenConnectionAsync())
        {
            await using var resetCmd = resetConn.CreateCommand();
            resetCmd.CommandText = """
                UPDATE platform.outbox
                SET dispatched_at = NULL, locked_by = NULL, locked_until = NULL, next_attempt_at = now() - interval '1 second'
                WHERE id = @id;
                """;
            resetCmd.Parameters.AddWithValue("id", laterEvent.Id);
            await resetCmd.ExecuteNonQueryAsync();
        }

        var redeliveredClaimCount = await healthyDispatcher.ProcessBatchAsync();
        Assert.True(redeliveredClaimCount >= 1);
        var redeliveredRow = Assert.Single(await GetTenantOutboxRowsAsync(tenantId), o => o.Id == laterEvent.Id);
        Assert.NotNull(redeliveredRow.DispatchedAt);

        // Still strictly 4 notifications and 8 deliveries — zero duplicates created!
        Assert.Equal(4L, await CountTenantNotificationsAsync(tenantId));
        Assert.Equal(8L, await CountTenantNotificationDeliveriesAsync(tenantId));
    }

    [Fact]
    public async Task PostgresOutbox_OrdinaryPerAggregateOrdering_AndOpenDeadLetterBlocking_PreservedOnLivePostgres()
    {
        var (tenantId, _, _) = await SeedTenantWithTwoAdminsAsync("aggord", "growth");
        var outboxRepo = new PostgresOutboxRepository(async ct => await _adminDataSource.OpenConnectionAsync(ct));
        var tenantSetter = new AsyncLocalTenantContext();

        var orderedAgg = Guid.CreateVersion7();
        var m1Id = Guid.Parse("01950000-0000-7000-8000-" + Guid.NewGuid().ToString("N")[..12]);
        var m2Id = Guid.Parse("01950001-0000-7000-8000-" + Guid.NewGuid().ToString("N")[..12]); // Strictly > m1Id

        var blockedAgg = Guid.CreateVersion7();
        var deadEarlierId = Guid.Parse("01950002-0000-7000-8000-" + Guid.NewGuid().ToString("N")[..12]);
        var pendingBehindDeadId = Guid.Parse("01950003-0000-7000-8000-" + Guid.NewGuid().ToString("N")[..12]); // Strictly > deadEarlierId

        await using (var conn = await _adminDataSource.OpenConnectionAsync())
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                INSERT INTO platform.outbox
                    (id, tenant_id, aggregate_type, aggregate_id, aggregate_version, type, payload,
                     occurred_at, attempts, next_attempt_at, dispatched_at, dead_at, correlation_id)
                VALUES
                    (@m1, @tid, 'test_order', @ordAgg, 1, 'test.order.v1', '{"seq":1}'::jsonb, now() - interval '5 seconds', 0, now() - interval '1 second', NULL, NULL, @m1),
                    (@m2, @tid, 'test_order', @ordAgg, 2, 'test.order.v1', '{"seq":2}'::jsonb, now() - interval '4 seconds', 0, now() - interval '1 second', NULL, NULL, @m2),
                    (@d1, @tid, 'test_order', @blkAgg, 1, 'test.order.v1', '{"seq":1}'::jsonb, now() - interval '5 seconds', 5, now() - interval '1 second', NULL, now() - interval '1 second', @d1),
                    (@d2, @tid, 'test_order', @blkAgg, 2, 'test.order.v1', '{"seq":2}'::jsonb, now() - interval '4 seconds', 0, now() - interval '1 second', NULL, NULL, @d2);
                """;
            cmd.Parameters.AddWithValue("tid", tenantId);
            cmd.Parameters.AddWithValue("ordAgg", orderedAgg);
            cmd.Parameters.AddWithValue("m1", m1Id);
            cmd.Parameters.AddWithValue("m2", m2Id);
            cmd.Parameters.AddWithValue("blkAgg", blockedAgg);
            cmd.Parameters.AddWithValue("d1", deadEarlierId);
            cmd.Parameters.AddWithValue("d2", pendingBehindDeadId);
            await cmd.ExecuteNonQueryAsync();
        }

        // 1. Round 1 claim: ONLY m1Id can be claimed for orderedAgg (m2Id is held back until m1Id is dispatched),
        //    and pendingBehindDeadId is NOT claimed because deadEarlierId is an unresolved (dispatched_at IS NULL) dead letter!
        var deliveredIds = new List<Guid>();
        var dispatcher = new OutboxDispatcher(
            outboxRepo,
            tenantSetter,
            (msg, _) =>
            {
                if (msg.TenantId == tenantId)
                {
                    deliveredIds.Add(msg.Id);
                }
                return Task.CompletedTask;
            },
            "w-agg-order",
            new SystemClock());

        await dispatcher.ProcessBatchAsync(batchSize: 50);
        Assert.Equal([m1Id], deliveredIds);
        Assert.DoesNotContain(pendingBehindDeadId, deliveredIds);

        // 2. Round 2 claim: now that m1Id has dispatched_at IS NOT NULL, m2Id becomes eligible and is claimed & delivered;
        //    pendingBehindDeadId STILL remains blocked behind unresolved deadEarlierId!
        await dispatcher.ProcessBatchAsync(batchSize: 50);
        Assert.Equal([m1Id, m2Id], deliveredIds);
        Assert.DoesNotContain(pendingBehindDeadId, deliveredIds);

        // 3. Round 3 claim: nothing left eligible; pendingBehindDeadId still undispatched in PostgreSQL
        await dispatcher.ProcessBatchAsync(batchSize: 50);
        Assert.Equal([m1Id, m2Id], deliveredIds);

        var remainingForTenant = await GetTenantOutboxRowsAsync(tenantId);
        Assert.NotNull(remainingForTenant.Single(r => r.Id == m1Id).DispatchedAt);
        Assert.NotNull(remainingForTenant.Single(r => r.Id == m2Id).DispatchedAt);
        Assert.Null(remainingForTenant.Single(r => r.Id == pendingBehindDeadId).DispatchedAt);
    }

    private sealed record DetailedAuditRow(
        string Action,
        string EntityType,
        Guid? EntityId,
        Guid? UserId,
        string? Before,
        string After,
        string? Reason,
        Guid? CorrelationId);

    private async Task<List<DetailedAuditRow>> GetDetailedAuditRowsAsync(Guid tenantId, string entityType, Guid entityId)
    {
        var results = new List<DetailedAuditRow>();
        await using var conn = await _adminDataSource.OpenConnectionAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT action, entity_type, entity_id, user_id, before::text, COALESCE(after::text, ''), reason, correlation_id
            FROM platform.audit_log
            WHERE tenant_id = @tid AND entity_type = @etype AND entity_id = @eid
            ORDER BY at, id;
            """;
        cmd.Parameters.AddWithValue("tid", tenantId);
        cmd.Parameters.AddWithValue("etype", entityType);
        cmd.Parameters.AddWithValue("eid", entityId);

        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            results.Add(new DetailedAuditRow(
                reader.GetString(0),
                reader.GetString(1),
                reader.IsDBNull(2) ? null : reader.GetGuid(2),
                reader.IsDBNull(3) ? null : reader.GetGuid(3),
                reader.IsDBNull(4) ? null : reader.GetString(4),
                reader.GetString(5),
                reader.IsDBNull(6) ? null : reader.GetString(6),
                reader.IsDBNull(7) ? null : reader.GetGuid(7)));
        }

        return results;
    }

    private async Task<List<OutboxMessage>> GetTenantOutboxRowsAsync(Guid tenantId)
    {
        await using var db = CreateDbContext(_adminDataSource, new AsyncLocalTenantContext());
        return await db.Outbox
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(o => o.TenantId == tenantId)
            .OrderBy(o => o.OccurredAt)
            .ThenBy(o => o.Id)
            .ToListAsync();
    }

    private async Task DrainTenantOutboxAttemptAsync(Guid tenantId)
    {
        await using var conn = await _adminDataSource.OpenConnectionAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE platform.outbox SET next_attempt_at = now() - interval '1 second', locked_until = NULL WHERE tenant_id = @tid AND dispatched_at IS NULL AND dead_at IS NULL;";
        cmd.Parameters.AddWithValue("tid", tenantId);
        await cmd.ExecuteNonQueryAsync();
    }

    private async Task MakeOutboxMessageDueAsync(Guid messageId)
    {
        await using var conn = await _adminDataSource.OpenConnectionAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE platform.outbox SET next_attempt_at = now() - interval '1 second', locked_until = NULL WHERE id = @id;";
        cmd.Parameters.AddWithValue("id", messageId);
        await cmd.ExecuteNonQueryAsync();
    }

    private async Task<long> CountTenantNotificationsAsync(Guid tenantId)
    {
        await using var conn = await _adminDataSource.OpenConnectionAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT count(*) FROM platform.notifications WHERE tenant_id = @tid;";
        cmd.Parameters.AddWithValue("tid", tenantId);
        return Convert.ToInt64(await cmd.ExecuteScalarAsync(), CultureInfo.InvariantCulture);
    }

    private async Task<long> CountTenantNotificationDeliveriesAsync(Guid tenantId)
    {
        await using var conn = await _adminDataSource.OpenConnectionAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT count(*) FROM platform.notification_deliveries WHERE tenant_id = @tid;";
        cmd.Parameters.AddWithValue("tid", tenantId);
        return Convert.ToInt64(await cmd.ExecuteScalarAsync(), CultureInfo.InvariantCulture);
    }

    private async Task<List<Guid>> GetTenantNotificationIntentIdsAsync(Guid tenantId)
    {
        var ids = new List<Guid>();
        await using var conn = await _adminDataSource.OpenConnectionAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT intent_id FROM platform.notifications WHERE tenant_id = @tid;";
        cmd.Parameters.AddWithValue("tid", tenantId);
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync())
        {
            ids.Add(r.GetGuid(0));
        }

        return ids;
    }

    private async Task<long> GetTenantPermissionsVersionAsync(Guid tenantId)
    {
        await using var conn = await _adminDataSource.OpenConnectionAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT permissions_version FROM platform.tenants WHERE id = @tid;";
        cmd.Parameters.AddWithValue("tid", tenantId);
        return Convert.ToInt64(await cmd.ExecuteScalarAsync(), CultureInfo.InvariantCulture);
    }

    private async Task<long> GetTenantAuditCountAsync(Guid tenantId)
    {
        await using var conn = await _adminDataSource.OpenConnectionAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT count(*) FROM platform.audit_log WHERE tenant_id = @tid;";
        cmd.Parameters.AddWithValue("tid", tenantId);
        return Convert.ToInt64(await cmd.ExecuteScalarAsync(), CultureInfo.InvariantCulture);
    }

    private async Task<List<(string Action, string After, string? Reason)>> GetEntityAuditRowsAsync(Guid tenantId, Guid entityId)
    {
        var results = new List<(string Action, string After, string? Reason)>();
        await using var conn = await _adminDataSource.OpenConnectionAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT action, COALESCE(after::text, ''), reason
            FROM platform.audit_log
            WHERE tenant_id = @tid AND entity_id = @eid
            ORDER BY at, id;
            """;
        cmd.Parameters.AddWithValue("tid", tenantId);
        cmd.Parameters.AddWithValue("eid", entityId);

        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            results.Add((
                reader.GetString(0),
                reader.GetString(1),
                reader.IsDBNull(2) ? null : reader.GetString(2)));
        }

        return results;
    }

    private sealed class FixedClock(DateTimeOffset utcNow) : IClock
    {
        public DateTimeOffset UtcNow => utcNow;
    }

    private sealed class ThrowingAuditLog : IAuditLog
    {
        public Task WriteAsync(DbConnection connection, DbTransaction transaction, AuditEntry entry, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Simulated audit log failure.");
    }
}
