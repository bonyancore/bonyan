using System.Data.Common;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Kernel.Users;
using Construction.Persistence;
using Construction.Persistence.Interceptors;
using Construction.Platform.Contracts;
using Construction.Platform.Contracts.Identity;
using Construction.Platform.Core.Domain.Identity;
using Construction.Platform.Core.Domain.Tenancy;
using Construction.Platform.Infrastructure.Audit;
using Construction.Platform.Infrastructure.Identity;
using Construction.Platform.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;

namespace Construction.Platform.Domain.Tests.Infrastructure.Identity;

/// <summary>
/// Live PostgreSQL 17 integration tests for PLT-108 Project Membership:
/// - Schema, partial index (ended_on IS NULL), unique constraint, and cross-schema composite FK to core.projects(tenant_id, id)
/// - App role privileges (SELECT/INSERT/UPDATE; no DELETE)
/// - PostgreSQL RLS tenant isolation on platform.project_members
/// - Full membership lifecycle: add, duplicate 409 (active &amp; ended), update (omitted vs explicit null),
///   immediate DELETE revocation (ended_on = tenantToday.AddDays(-1)), reactivation via PATCH endedOn: null
/// - Transactional permissions_version increment, atomic audit_log writes, and post-commit cache invalidation
/// - Idempotent creator seeding (SeedProjectCreatorAsync)
/// </summary>
public sealed class LivePostgreSqlProjectMembershipTests : IAsyncLifetime
{
    private PostgreSqlContainer? _container;
    private string _adminConnStr = default!;
    private string _appConnStr = default!;
    private NpgsqlDataSource _adminDataSource = default!;
    private NpgsqlDataSource _appDataSource = default!;
    private string? _localTempDbName;
    private string? _localServerConnStr;

    private sealed class MutableClock(DateTimeOffset utcNow) : IClock
    {
        public DateTimeOffset UtcNow { get; set; } = utcNow;
    }

    private sealed class FixedUserContext(Guid? userId) : IUserContext
    {
        public Guid? UserId { get; } = userId;
        public bool IsAuthenticated => UserId.HasValue;
    }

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
                    .WithDatabase("bonyan_plt108_test")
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

        // Provision 'app' role (NOSUPERUSER NOBYPASSRLS), citext extension, and minimal core.projects table
        // matching COR-102's (tenant_id, id) unique key so Platform's AddProjectMembers migration attaches the real composite FK.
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

                CREATE SCHEMA IF NOT EXISTS core;
                CREATE TABLE IF NOT EXISTS core.projects (
                    id uuid NOT NULL PRIMARY KEY,
                    tenant_id uuid NOT NULL,
                    CONSTRAINT ak_projects_tenant_id_id UNIQUE (tenant_id, id)
                );
                """;
            await cmd.ExecuteNonQueryAsync();
            NpgsqlConnection.ClearPool(conn);
        }

        var builder = new NpgsqlConnectionStringBuilder(_adminConnStr)
        {
            Username = "app",
            Password = "app_dev_pw"
        };
        _appConnStr = builder.ConnectionString;

        _adminDataSource = new NpgsqlDataSourceBuilder(_adminConnStr).Build();
        _appDataSource = new NpgsqlDataSourceBuilder(_appConnStr).Build();

        // Apply all Platform EF Core migrations (including 20261203120000_AddProjectMembers)
        await using (var migrateDb = CreateDbContext(_adminDataSource, new AsyncLocalTenantContext()))
        {
            await migrateDb.Database.MigrateAsync();
        }

        // Ensure app role has runtime grants on prerequisite tables
        await using (var conn = await _adminDataSource.OpenConnectionAsync())
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                GRANT USAGE ON SCHEMA platform TO app;
                GRANT SELECT, INSERT, UPDATE ON TABLE platform.tenants TO app;
                GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE platform.users TO app;
                GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE platform.roles TO app;
                GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE platform.role_permissions TO app;
                GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE platform.user_roles TO app;
                GRANT SELECT ON TABLE platform.permissions TO app;
                GRANT SELECT, INSERT ON TABLE platform.audit_log TO app;
                """;
            await cmd.ExecuteNonQueryAsync();
        }
    }

    private async Task InitializeOnExistingPostgresAsync(string serverConnStr)
    {
        _localServerConnStr = serverConnStr;
        _localTempDbName = ValidateTempDbName("bonyan_plt108_" + Guid.NewGuid().ToString("N")[..12]);

        await using (var conn = new NpgsqlConnection(serverConnStr))
        {
            await conn.OpenAsync();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = string.Concat("CREATE DATABASE \"", _localTempDbName, "\";");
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
        if (_appDataSource is not null) await _appDataSource.DisposeAsync();
        if (_adminDataSource is not null) await _adminDataSource.DisposeAsync();
        if (_container is not null) await _container.DisposeAsync();

        if (!string.IsNullOrEmpty(_localTempDbName) && !string.IsNullOrEmpty(_localServerConnStr))
        {
            var safeDbName = ValidateTempDbName(_localTempDbName);
            NpgsqlConnection.ClearAllPools();
            await using var conn = new NpgsqlConnection(_localServerConnStr);
            await conn.OpenAsync();
            await using (var terminateCmd = conn.CreateCommand())
            {
                terminateCmd.CommandText = """
                    SELECT pg_terminate_backend(pid)
                    FROM pg_stat_activity
                    WHERE datname = @dbName AND pid <> pg_backend_pid();
                    """;
                terminateCmd.Parameters.AddWithValue("dbName", safeDbName);
                await terminateCmd.ExecuteNonQueryAsync();
            }

            await using var dropCmd = conn.CreateCommand();
            dropCmd.CommandText = string.Concat("DROP DATABASE IF EXISTS \"", safeDbName, "\";");
            await dropCmd.ExecuteNonQueryAsync();
        }
    }

    private static string ValidateTempDbName(string name)
    {
        if (string.IsNullOrEmpty(name) || !name.All(c => (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_'))
        {
            throw new InvalidOperationException($"Unsafe temporary database identifier: '{name}'.");
        }

        return name;
    }

    private static PlatformDbContext CreateDbContext(NpgsqlDataSource ds, ITenantContext tenantContext)
    {
        var options = new DbContextOptionsBuilder<PlatformDbContext>()
            .UseNpgsql(ds, n => n.MigrationsHistoryTable("__ef_migrations_history", PlatformDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .AddInterceptors(
                new TenantSessionInterceptor(tenantContext),
                new TenantTransactionInterceptor(tenantContext))
            .Options;

        return new PlatformDbContext(options, tenantContext);
    }

    [Fact]
    public async Task Migration_CreatesSchemaConstraintsPartialIndexRlsAndAppPrivileges()
    {
        await using var conn = await _adminDataSource.OpenConnectionAsync();

        // 1. Cross-schema composite FK to core.projects(tenant_id, id) exists
        await using (var fkCmd = conn.CreateCommand())
        {
            fkCmd.CommandText = """
                SELECT COUNT(*) FROM pg_constraint c
                JOIN pg_class t ON t.oid = c.conrelid
                JOIN pg_namespace n ON n.oid = t.relnamespace
                WHERE n.nspname = 'platform'
                  AND t.relname = 'project_members'
                  AND c.conname = 'fk_project_members_projects_tenant_id_project_id';
                """;
            Assert.Equal(1L, (long)(await fkCmd.ExecuteScalarAsync())!);
        }

        // 2. Partial hot-path index (ended_on IS NULL) and snapshot-aligned FK index exist
        await using (var idxCmd = conn.CreateCommand())
        {
            idxCmd.CommandText = """
                SELECT indexdef FROM pg_indexes
                WHERE schemaname = 'platform'
                  AND tablename = 'project_members'
                  AND indexname = 'ix_project_members_tenant_user_active';
                """;
            var indexDef = (string?)await idxCmd.ExecuteScalarAsync();
            Assert.NotNull(indexDef);
            Assert.Contains("ended_on IS NULL", indexDef, StringComparison.OrdinalIgnoreCase);
        }

        await using (var addedByIdxCmd = conn.CreateCommand())
        {
            addedByIdxCmd.CommandText = """
                SELECT COUNT(*) FROM pg_indexes
                WHERE schemaname = 'platform'
                  AND tablename = 'project_members'
                  AND indexname = 'ix_project_members_tenant_id_added_by';
                """;
            Assert.Equal(1L, (long)(await addedByIdxCmd.ExecuteScalarAsync())!);
        }

        // 3. App role has SELECT, INSERT, UPDATE — and NO DELETE
        await using (var privCmd = conn.CreateCommand())
        {
            privCmd.CommandText = """
                SELECT
                    has_table_privilege('app', 'platform.project_members', 'SELECT'),
                    has_table_privilege('app', 'platform.project_members', 'INSERT'),
                    has_table_privilege('app', 'platform.project_members', 'UPDATE'),
                    has_table_privilege('app', 'platform.project_members', 'DELETE');
                """;
            await using var r = await privCmd.ExecuteReaderAsync();
            Assert.True(await r.ReadAsync());
            Assert.True(r.GetBoolean(0));
            Assert.True(r.GetBoolean(1));
            Assert.True(r.GetBoolean(2));
            Assert.False(r.GetBoolean(3));
        }
    }

    [Fact]
    public async Task FullLifecycle_ImmediateDelete_Reactivation_Audit_VersionBump_Rls_AndCrossTenantFkRejection()
    {
        var nowUtc = new DateTimeOffset(2026, 12, 3, 22, 30, 0, TimeSpan.Zero); // Cairo = 2026-12-04
        var clock = new MutableClock(nowUtc);
        var cairoToday = TenantTimeZoneHelper.GetTenantToday(clock, "Africa/Cairo");
        var expectedDeleteDate = cairoToday.AddDays(-1); // 2026-12-03

        var tenantA = Ids.New();
        var tenantB = Ids.New();
        var projectA = Ids.New();
        var projectB = Ids.New();
        var actorA = Ids.New();
        var memberA = Ids.New();
        var userB = Ids.New();

        // Seed two tenants, users, roles, and core.projects rows
        await SeedFixtureDataAsync(tenantA, projectA, actorA, memberA, nowUtc);
        await SeedFixtureDataAsync(tenantB, projectB, userB, null, nowUtc);

        var tenantCtx = new AsyncLocalTenantContext();
        await using var db = CreateDbContext(_appDataSource, tenantCtx);
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var authCtx = new AuthorizationContext(db, cache, tenantCtx, clock, NullLogger<AuthorizationContext>.Instance);
        var auditLog = new PostgresAuditLog(
            Options.Create(new AuditOptions()),
            clock);
        var service = new ProjectMembershipService(db, auditLog, authCtx, tenantCtx, clock);

        // 0. Cross-tenant project reference is rejected by composite FK => 404 platform.not_found
        var crossTenantProject = await service.AddMemberAsync(
            tenantA, projectB, actorA, new AddProjectMemberRequest(memberA));
        Assert.True(crossTenantProject.IsFailure);
        Assert.Equal(PlatformErrorCodes.NotFound, crossTenantProject.Error.Code);

        // 1. Add memberA to projectA
        var v0 = await GetPermissionsVersionAsync(tenantA);
        var added = await service.AddMemberAsync(
            tenantA,
            projectA,
            actorA,
            new AddProjectMemberRequest(
                UserId: memberA,
                RoleCodes: ["site_engineer"],
                Limits: new Dictionary<string, ProjectMemberLimitDto>
                {
                    ["procurement.purchase_order"] = new(250000m, "egp")
                },
                CanSeeCosts: false));

        Assert.True(added.IsSuccess);
        Assert.Equal(["site_engineer"], added.Value.RoleCodes);
        Assert.Equal(false, added.Value.CanSeeCosts);
        Assert.True(added.Value.IsActive);
        Assert.Equal(v0 + 1, await GetPermissionsVersionAsync(tenantA));

        // 2. Duplicate AddMemberAsync => 409 platform.member_exists
        var dupActive = await service.AddMemberAsync(
            tenantA, projectA, actorA, new AddProjectMemberRequest(memberA));
        Assert.True(dupActive.IsFailure);
        Assert.Equal(PlatformErrorCodes.MemberExists, dupActive.Error.Code);

        // 3. RLS isolation: Tenant B cannot see Tenant A's memberships
        var tenantBMembers = await service.ListMembersAsync(tenantB, projectA, includeEnded: true);
        Assert.Empty(tenantBMembers);

        // 4. PATCH with omitted endedOn preserves endedOn (null) and updates limits
        var updated = await service.UpdateMemberAsync(
            tenantA, projectA, memberA, actorA,
            new UpdateProjectMemberRequest
            {
                HasRoleCodes = true,
                RoleCodes = ["project_manager"],
                HasLimits = true,
                Limits = new Dictionary<string, ProjectMemberLimitDto>
                {
                    ["procurement.purchase_order"] = new(500000m, "EGP")
                }
            });
        Assert.True(updated.IsSuccess);
        Assert.Equal(["project_manager"], updated.Value.RoleCodes);
        Assert.Equal(500000m, updated.Value.Limits["procurement.purchase_order"].MaxAmount);
        Assert.Null(updated.Value.EndedOn);
        Assert.Equal(v0 + 2, await GetPermissionsVersionAsync(tenantA));

        // 5. DELETE => soft-end with ended_on = tenantToday.AddDays(-1) (immediate revocation!)
        var ended = await service.EndMemberAsync(tenantA, projectA, memberA, actorA);
        Assert.True(ended.IsSuccess);
        Assert.Equal(v0 + 3, await GetPermissionsVersionAsync(tenantA));

        // 5b. Idempotent second DELETE on an already-ended membership:
        // does NOT overwrite historical ended_on, does NOT bump permissions_version, does NOT add redundant audit row
        var auditCountBeforeSecondDelete = await CountProjectMemberAuditsAsync(tenantA);
        clock.UtcNow = clock.UtcNow.AddDays(5); // advance clock 5 days so yesterday would differ if overwritten
        var secondDelete = await service.EndMemberAsync(tenantA, projectA, memberA, actorA);
        Assert.True(secondDelete.IsSuccess);
        Assert.Equal(v0 + 3, await GetPermissionsVersionAsync(tenantA));
        Assert.Equal(auditCountBeforeSecondDelete, await CountProjectMemberAuditsAsync(tenantA));
        var afterSecondDelete = await service.ListMembersAsync(tenantA, projectA, includeEnded: true);
        Assert.Equal(expectedDeleteDate, afterSecondDelete[0].EndedOn);
        clock.UtcNow = nowUtc; // restore clock for subsequent assertions

        // Active list excludes ended member; includeEnded=true still shows history with ended_on == yesterday
        Assert.Empty(await service.ListMembersAsync(tenantA, projectA, includeEnded: false));
        var withEnded = await service.ListMembersAsync(tenantA, projectA, includeEnded: true);
        Assert.Single(withEnded);
        Assert.Equal(expectedDeleteDate, withEnded[0].EndedOn);
        Assert.False(withEnded[0].IsActive);

        // Immediate access denial via IProjectContext
        tenantCtx.SetTenant(TenantId.From(tenantA));
        var memberProjectCtx = new ProjectContext(
            db, authCtx, tenantCtx, tenantCtx,
            new FixedUserContext(memberA), clock);
        var postDeleteAccess = await memberProjectCtx.EnsureAccessAsync(projectA, isWrite: false);
        Assert.True(postDeleteAccess.IsFailure);
        Assert.Equal(PlatformErrorCodes.NotFound, postDeleteAccess.Error.Code);

        // Duplicate POST for an ENDED membership still returns 409 platform.member_exists
        var dupEnded = await service.AddMemberAsync(
            tenantA, projectA, actorA, new AddProjectMemberRequest(memberA));
        Assert.True(dupEnded.IsFailure);
        Assert.Equal(PlatformErrorCodes.MemberExists, dupEnded.Error.Code);

        // 6. PATCH with omitted endedOn keeps membership ended
        var stillEnded = await service.UpdateMemberAsync(
            tenantA, projectA, memberA, actorA,
            new UpdateProjectMemberRequest { HasCanSeeCosts = true, CanSeeCosts = true });
        Assert.True(stillEnded.IsSuccess);
        Assert.Equal(expectedDeleteDate, stillEnded.Value.EndedOn);
        Assert.False(stillEnded.Value.IsActive);

        // 7. Reactivation via PATCH with explicit endedOn: null
        var reactivated = await service.UpdateMemberAsync(
            tenantA, projectA, memberA, actorA,
            new UpdateProjectMemberRequest { HasEndedOn = true, EndedOn = null });
        Assert.True(reactivated.IsSuccess);
        Assert.Null(reactivated.Value.EndedOn);
        Assert.True(reactivated.Value.IsActive);

        // Fresh request-scoped IProjectContext sees reactivated membership immediately
        var reactivatedProjectCtx = new ProjectContext(
            db, authCtx, tenantCtx, tenantCtx,
            new FixedUserContext(memberA), clock);
        Assert.True((await reactivatedProjectCtx.EnsureAccessAsync(projectA, isWrite: true)).IsSuccess);

        // 8. Creator seeding idempotency
        await service.SeedProjectCreatorAsync(tenantA, projectA, actorA);
        await service.SeedProjectCreatorAsync(tenantA, projectA, actorA); // duplicate call => no-op
        var finalMembers = await service.ListMembersAsync(tenantA, projectA, includeEnded: false);
        Assert.Equal(2, finalMembers.Count);
        Assert.Contains(finalMembers, m => m.UserId == actorA && m.RoleCodes.SequenceEqual(["project_manager"]));

        // 9. Verify audit_log captured create, update, delete, reactivate for project_member
        await using var conn = await _adminDataSource.OpenConnectionAsync();
        await using var auditCmd = conn.CreateCommand();
        auditCmd.CommandText = """
            SELECT action FROM platform.audit_log
            WHERE tenant_id = @tid AND entity_type = 'project_member'
            ORDER BY chain_seq;
            """;
        auditCmd.Parameters.AddWithValue("tid", tenantA);
        var actions = new List<string>();
        await using (var reader = await auditCmd.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
            {
                actions.Add(reader.GetString(0));
            }
        }

        Assert.Contains("create", actions);
        Assert.Contains("update", actions);
        Assert.Contains("delete", actions);
        Assert.Contains("reactivate", actions);
    }

    private async Task<long> GetPermissionsVersionAsync(Guid tenantId)
    {
        await using var conn = await _adminDataSource.OpenConnectionAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT permissions_version FROM platform.tenants WHERE id = @id;";
        cmd.Parameters.AddWithValue("id", tenantId);
        return (long)(await cmd.ExecuteScalarAsync())!;
    }

    private async Task<long> CountProjectMemberAuditsAsync(Guid tenantId)
    {
        await using var conn = await _adminDataSource.OpenConnectionAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM platform.audit_log WHERE tenant_id = @tid AND entity_type = 'project_member';";
        cmd.Parameters.AddWithValue("tid", tenantId);
        return (long)(await cmd.ExecuteScalarAsync())!;
    }

    private async Task SeedFixtureDataAsync(
        Guid tenantId,
        Guid projectId,
        Guid user1,
        Guid? user2,
        DateTimeOffset nowUtc)
    {
        var tenantIdVo = TenantId.From(tenantId);
        var tenantCtx = new AsyncLocalTenantContext();
        tenantCtx.SetTenant(tenantIdVo);

        await using var db = CreateDbContext(_adminDataSource, tenantCtx);
        db.Tenants.Add(Tenant.Create(tenantId, "pg108-" + tenantId.ToString("N")[^12..], "شركة", "PG Co", "growth"));
        await db.SaveChangesAsync();

        var u1 = User.Create(user1, tenantIdVo, $"u1-{user1:N}@acme.test", "مستخدم 1", "User 1");
        u1.SetPassword("hashed", nowUtc);
        db.Users.Add(u1);

        if (user2.HasValue)
        {
            var u2 = User.Create(user2.Value, tenantIdVo, $"u2-{user2:N}@acme.test", "مستخدم 2", "User 2");
            u2.SetPassword("hashed", nowUtc);
            db.Users.Add(u2);
        }

        db.Roles.Add(Role.CreateSystem(Ids.New(), tenantIdVo, "project_manager", "مدير مشروع", "PM", "PM", Role.AudienceInternal, true, nowUtc));
        db.Roles.Add(Role.CreateSystem(Ids.New(), tenantIdVo, "site_engineer", "مهندس موقع", "SE", "SE", Role.AudienceInternal, true, nowUtc));
        await db.SaveChangesAsync();

        await using var conn = await _adminDataSource.OpenConnectionAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "INSERT INTO core.projects (id, tenant_id) VALUES (@pid, @tid);";
        cmd.Parameters.AddWithValue("pid", projectId);
        cmd.Parameters.AddWithValue("tid", tenantId);
        await cmd.ExecuteNonQueryAsync();
    }
}
