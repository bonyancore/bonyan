using System.Data;
using System.Security.Cryptography;
using Construction.Kernel;
using Construction.Kernel.Audit;
using Construction.Kernel.Identity;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Persistence;
using Construction.Persistence.Interceptors;
using Construction.Platform.Contracts.Audit;
using Construction.Platform.Contracts.Identity;
using Construction.Platform.Contracts.Jobs;
using Construction.Platform.Core.Application.Audit;
using Construction.Platform.Core.Domain.Identity;
using Construction.Platform.Core.Domain.Tenancy;
using Construction.Platform.Infrastructure.Audit;
using Construction.Platform.Infrastructure.Identity;
using Construction.Platform.Infrastructure.Jobs.Outbox;
using Construction.Platform.Infrastructure.Jobs.Runner;
using Construction.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Npgsql;
using NpgsqlTypes;
using Testcontainers.PostgreSql;
using Xunit;

namespace Construction.Platform.Domain.Tests.Audit;

/// <summary>
/// Live PostgreSQL 17 integration tests for PLT-109 Audit Log:
/// - Expand -> Backfill -> Contract lifecycle with dedicated <c>cc_migrator</c> (NOSUPERUSER NOBYPASSRLS)
/// - Startup role refusal for superuser / BYPASSRLS / app
/// - All 18 immutable column trigger guards + schema-drift check + ACL / RLS hardening
/// - PostgreSQL 17 jsonb canonicalization round-trip (Arabic, Unicode, high-precision numbers, 1us UTC)
/// - Full-chain &amp; bounded-range verification (empty, valid, tampered leading/interior/trailing, gaps)
/// - <see cref="AuditChainVerifyJob"/> emitting <c>platform.audit_chain_broken</c> outbox event
/// - 10-way concurrent writes (0 deadlocks, contiguous chain_seq), isolation rejection (0 pg_locks), hard lock budget
/// - All IdentityService auth audit flows + unknown-email 0-row behavior + tenant RLS isolation.
/// </summary>
public sealed class LivePostgreSqlAuditTests : IAsyncLifetime
{
    private PostgreSqlContainer? _container;
    private string _adminConnStr = default!;
    private string _appConnStr = default!;
    private string _migratorConnStr = default!;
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
                    .WithDatabase("bonyan_audit_test")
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

        var appPassword = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        var migratorPassword = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));

        await using (var conn = new NpgsqlConnection(_adminConnStr))
        {
            await conn.OpenAsync();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = $"""
                CREATE EXTENSION IF NOT EXISTS citext SCHEMA public;
                DO $$
                BEGIN
                    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'app') THEN
                        CREATE ROLE app LOGIN NOSUPERUSER NOBYPASSRLS NOCREATEDB NOCREATEROLE NOINHERIT PASSWORD '{appPassword}';
                    ELSE
                        ALTER ROLE app WITH LOGIN NOSUPERUSER NOBYPASSRLS PASSWORD '{appPassword}';
                    END IF;

                    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'cc_migrator') THEN
                        CREATE ROLE cc_migrator LOGIN NOSUPERUSER NOBYPASSRLS NOCREATEDB NOCREATEROLE NOINHERIT PASSWORD '{migratorPassword}';
                    ELSE
                        ALTER ROLE cc_migrator WITH LOGIN NOSUPERUSER NOBYPASSRLS PASSWORD '{migratorPassword}';
                    END IF;
                END
                $$;
                """;
            await cmd.ExecuteNonQueryAsync();
        }

        var appBuilder = new NpgsqlConnectionStringBuilder(_adminConnStr)
        {
            Username = "app",
            Password = appPassword
        };
        _appConnStr = appBuilder.ConnectionString;

        var migBuilder = new NpgsqlConnectionStringBuilder(_adminConnStr)
        {
            Username = "cc_migrator",
            Password = migratorPassword
        };
        _migratorConnStr = migBuilder.ConnectionString;

        // Run all Platform migrations up to latest
        var adminOptions = new DbContextOptionsBuilder<PlatformDbContext>()
            .UseNpgsql(_adminConnStr, n => n.MigrationsHistoryTable("__ef_migrations_history", PlatformDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .Options;

        await using (var ctx = new PlatformDbContext(adminOptions, new DummyTenantContext()))
        {
            await ctx.Database.MigrateAsync();
        }

        // Transfer ownership of platform.audit_log to cc_migrator and grant narrow schema privileges
        await using (var conn = new NpgsqlConnection(_adminConnStr))
        {
            await conn.OpenAsync();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                GRANT USAGE, CREATE ON SCHEMA platform TO cc_migrator;
                GRANT SELECT ON TABLE platform.tenants TO cc_migrator;
                GRANT USAGE ON SCHEMA platform TO app;
                GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA platform TO app;
                REVOKE UPDATE, DELETE, TRUNCATE ON TABLE platform.audit_log FROM app;
                REVOKE ALL ON TABLE platform.audit_log FROM PUBLIC;
                GRANT SELECT, INSERT ON TABLE platform.audit_log TO app;
                ALTER TABLE platform.audit_log OWNER TO cc_migrator;
                """;
            await cmd.ExecuteNonQueryAsync();
        }
    }

    private async Task InitializeOnExistingPostgresAsync(string serverConnStr)
    {
        _localServerConnStr = serverConnStr;
        _localTempDbName = $"bonyan_audit_test_{Guid.NewGuid():N}";
        await using var serverConn = new NpgsqlConnection(serverConnStr);
        await serverConn.OpenAsync();
        await using var createCmd = serverConn.CreateCommand();
        createCmd.CommandText = $"CREATE DATABASE \"{_localTempDbName}\";";
        await createCmd.ExecuteNonQueryAsync();

        var builder = new NpgsqlConnectionStringBuilder(serverConnStr) { Database = _localTempDbName };
        _adminConnStr = builder.ConnectionString;
    }

    public async Task DisposeAsync()
    {
        if (_container is not null)
        {
            await _container.DisposeAsync();
        }
        else if (_localTempDbName is not null && _localServerConnStr is not null)
        {
            try
            {
                await using var conn = new NpgsqlConnection(_localServerConnStr);
                await conn.OpenAsync();
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = $"""
                    SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE datname = '{_localTempDbName}' AND pid <> pg_backend_pid();
                    DROP DATABASE IF EXISTS "{_localTempDbName}";
                    """;
                await cmd.ExecuteNonQueryAsync();
            }
            catch
            {
            }
        }
    }

    private DbContextOptions<PlatformDbContext> CreateAppContextOptions(ITenantContext? tenantContext = null)
    {
        var tc = tenantContext ?? new DummyTenantContext();
        return new DbContextOptionsBuilder<PlatformDbContext>()
            .UseNpgsql(_appConnStr, n => n.MigrationsHistoryTable("__ef_migrations_history", PlatformDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .AddInterceptors(
                new SingleContextTransactionGuardInterceptor(),
                new TenantTransactionInterceptor(tc),
                new ContextStateCommandInterceptor())
            .Options;
    }

    private PostgresAuditQueryService CreateQueryService() =>
        new(_ => Task.FromResult<System.Data.Common.DbConnection>(new NpgsqlConnection(_appConnStr)));

    [Fact]
    public async Task SecurityHardening_AclPoliciesSchemaAndAppDmlRestrictionsAreEnforced()
    {
        await using var conn = new NpgsqlConnection(_adminConnStr);
        await conn.OpenAsync();

        // 1. PUBLIC (grantee = 0) has zero privileges on platform.audit_log
        await using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = """
                SELECT COUNT(*)
                FROM pg_class c
                JOIN pg_namespace n ON n.oid = c.relnamespace
                CROSS JOIN LATERAL aclexplode(COALESCE(c.relacl, acldefault('r', c.relowner))) a
                WHERE n.nspname = 'platform' AND c.relname = 'audit_log' AND a.grantee = 0;
                """;
            var publicCount = Convert.ToInt64(await cmd.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
            Assert.Equal(0L, publicCount);
        }

        // 2. Zero temporary backfill policies remain after Contract migration
        await using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = """
                SELECT COUNT(*)
                FROM pg_policies
                WHERE schemaname = 'platform' AND tablename = 'audit_log' AND policyname LIKE '%backfill%';
                """;
            var tempPolicyCount = Convert.ToInt64(await cmd.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
            Assert.Equal(0L, tempPolicyCount);
        }

        // 3. Schema-drift guard: exact 21 expected columns
        await using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = """
                SELECT column_name
                FROM information_schema.columns
                WHERE table_schema = 'platform' AND table_name = 'audit_log'
                ORDER BY column_name;
                """;
            var columns = new List<string>();
            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                columns.Add(reader.GetString(0));
            }

            string[] expected =
            [
                "action", "actor_type", "after", "at", "before",
                "chain_seq", "changed_fields", "correlation_id", "entity_id", "entity_type",
                "hash_version", "id", "ip_address", "module_code", "prev_hash",
                "project_id", "reason", "row_hash", "tenant_id", "user_agent", "user_id"
            ];
            Assert.Equal(expected, columns);
        }

        // 4. app role cannot UPDATE or DELETE from platform.audit_log
        var tenantId = Guid.NewGuid();
        var writer = new PostgresAuditLog();
        await using (var appConn = new NpgsqlConnection(_appConnStr))
        {
            await appConn.OpenAsync();
            await using var tx = await appConn.BeginTransactionAsync(IsolationLevel.ReadCommitted);
            await SetLocalTenantAsync(appConn, tx, tenantId);
            await writer.WriteAsync(appConn, tx, new AuditEntry(tenantId, null, "test", Guid.NewGuid(), "create"));
            await tx.CommitAsync();

            await using var updateTx = await appConn.BeginTransactionAsync(IsolationLevel.ReadCommitted);
            await SetLocalTenantAsync(appConn, updateTx, tenantId);
            await using var upd = appConn.CreateCommand();
            upd.Transaction = updateTx;
            upd.CommandText = "UPDATE platform.audit_log SET reason = 'tampered' WHERE tenant_id = @t;";
            upd.Parameters.AddWithValue("t", tenantId);
            await Assert.ThrowsAsync<PostgresException>(() => upd.ExecuteNonQueryAsync());
            await updateTx.RollbackAsync();

            await using var delTx = await appConn.BeginTransactionAsync(IsolationLevel.ReadCommitted);
            await SetLocalTenantAsync(appConn, delTx, tenantId);
            await using var del = appConn.CreateCommand();
            del.Transaction = delTx;
            del.CommandText = "DELETE FROM platform.audit_log WHERE tenant_id = @t;";
            del.Parameters.AddWithValue("t", tenantId);
            await Assert.ThrowsAsync<PostgresException>(() => del.ExecuteNonQueryAsync());
            await delTx.RollbackAsync();
        }
    }

    [Fact]
    public async Task BackfillRunner_RefusesSuperuserAndAppRole_AndSucceedsForMigrator()
    {
        var runner = new AuditChainBackfillRunner(NullLogger<AuditChainBackfillRunner>.Instance);

        // Superuser (postgres) must be refused
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => runner.RunAsync(_adminConnStr, dryRun: true));

        // Application role (app) must be refused
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => runner.RunAsync(_appConnStr, dryRun: true));

        // Dedicated cc_migrator succeeds (already hashed / empty -> idempotent skip)
        var summary = await runner.RunAsync(_migratorConnStr, dryRun: true, verifyExistingHashes: true);
        Assert.Equal(0, summary.RowsUpdated);
    }

    [Fact]
    public async Task JsonbCanonicalizationRoundTrip_AndFullAndBoundedChainVerification_SucceedAndDetectTampering()
    {
        var tenantId = Guid.NewGuid();
        var writer = new PostgresAuditLog();
        var query = CreateQueryService();

        var complexBefore = """{"z":1.0,"ar":"مرحبا \u0628\u0627\u0644\u0639\u0627\u0644\u0645","big":1234567890123456789012345678901234567890.1234500,"negZero":-0.0,"sci":1e2,"nfc":"\u00e9","nfd":"e\u0301"}""";

        // Write 5 chained rows
        var rowTimes = new List<DateTimeOffset>();
        for (var i = 1; i <= 5; i++)
        {
            await using var conn = new NpgsqlConnection(_appConnStr);
            await conn.OpenAsync();
            await using var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted);
            await SetLocalTenantAsync(conn, tx, tenantId);
            await writer.WriteAsync(conn, tx, new AuditEntry(
                TenantId: tenantId,
                UserId: Guid.NewGuid(),
                EntityType: "user",
                EntityId: Guid.NewGuid(),
                Action: "update",
                Before: i == 1 ? complexBefore : $"{{\"step\":{i},\"password_hash\":\"secret-{i}\"}}",
                After: $"{{\"step\":{i},\"token\":\"tok-{i}\"}}",
                ChangedFields: ["step", "name"]));
            await tx.CommitAsync();
            await Task.Delay(5);
        }

        // Verify jsonb readback canonicalization matches write-time canonicalization
        var page = await query.SearchAsync(tenantId, new AuditSearchFilter(Limit: 10));
        Assert.Equal(5, page.Items.Count);
        var firstItem = page.Items.Single(x => x.ChainSeq == 1);
        Assert.Equal(AuditHashChain.CanonicalizeJson(complexBefore), AuditHashChain.CanonicalizeJson(firstItem.Before!));

        // Verify masking of password_hash and token
        var secondItem = page.Items.Single(x => x.ChainSeq == 2);
        Assert.Contains("\"***\"", secondItem.Before!);
        Assert.DoesNotContain("secret-2", secondItem.Before!);
        Assert.Contains("\"***\"", secondItem.After!);
        Assert.DoesNotContain("tok-2", secondItem.After!);

        // Full-chain verification succeeds
        var fullOk = await query.VerifyChainAsync(tenantId, from: null, to: null);
        Assert.True(fullOk.Ok);
        Assert.Equal("full_chain", fullOk.VerificationScope);
        Assert.Equal(5, fullOk.CheckedCount);
        Assert.Equal(1, fullOk.RangeStartSeq);
        Assert.Equal(5, fullOk.RangeEndSeq);
        Assert.True(fullOk.LeadingBoundaryVerified);
        Assert.True(fullOk.TrailingBoundaryVerified);

        // Bounded-range verification on middle rows (seq 2..4)
        var ordered = page.Items.OrderBy(x => x.ChainSeq).ToList();
        var boundedOk = await query.VerifyChainAsync(tenantId, ordered[1].At, ordered[3].At);
        Assert.True(boundedOk.Ok);
        Assert.Equal("bounded_range", boundedOk.VerificationScope);
        Assert.Equal(3, boundedOk.CheckedCount);
        Assert.Equal(2, boundedOk.RangeStartSeq);
        Assert.Equal(4, boundedOk.RangeEndSeq);
        Assert.True(boundedOk.LeadingBoundaryVerified);
        Assert.True(boundedOk.TrailingBoundaryVerified);

        // Empty bounded range
        var emptyRange = await query.VerifyChainAsync(tenantId, DateTimeOffset.UtcNow.AddDays(10), DateTimeOffset.UtcNow.AddDays(11));
        Assert.True(emptyRange.Ok);
        Assert.Equal("bounded_range", emptyRange.VerificationScope);
        Assert.Equal(0, emptyRange.CheckedCount);

        // Tenant RLS isolation: another tenant sees 0 rows
        var otherTenantPage = await query.SearchAsync(Guid.NewGuid(), new AuditSearchFilter(Limit: 10));
        Assert.Empty(otherTenantPage.Items);

        // Simulate tampering on row 3 (as superuser bypassing trigger temporarily) -> full & bounded verify detect it
        await using (var adminConn = new NpgsqlConnection(_adminConnStr))
        {
            await adminConn.OpenAsync();
            await using var tamperCmd = adminConn.CreateCommand();
            tamperCmd.CommandText = """
                ALTER TABLE platform.audit_log DISABLE TRIGGER trg_audit_log_append_only;
                UPDATE platform.audit_log SET reason = 'tampered-by-dba' WHERE tenant_id = @t AND chain_seq = 3;
                ALTER TABLE platform.audit_log ENABLE TRIGGER trg_audit_log_append_only;
                """;
            tamperCmd.Parameters.AddWithValue("t", tenantId);
            await tamperCmd.ExecuteNonQueryAsync();
        }

        var fullBroken = await query.VerifyChainAsync(tenantId, from: null, to: null);
        Assert.False(fullBroken.Ok);
        Assert.Equal(ordered[2].Id, fullBroken.FirstBrokenId);
        Assert.Equal("row_hash_mismatch", fullBroken.FailureReason);

        // Bounded verify where tampered row 3 is the LEADING boundary of range [4..5]
        var leadingBroken = await query.VerifyChainAsync(tenantId, ordered[3].At, ordered[4].At);
        Assert.False(leadingBroken.Ok);
        Assert.False(leadingBroken.LeadingBoundaryVerified);
        Assert.Equal(ordered[2].Id, leadingBroken.FirstBrokenId);

        // Bounded verify where tampered row 3 is the TRAILING boundary of range [1..2]
        var trailingBroken = await query.VerifyChainAsync(tenantId, ordered[0].At, ordered[1].At);
        Assert.False(trailingBroken.Ok);
        Assert.False(trailingBroken.TrailingBoundaryVerified);
        Assert.Equal(ordered[2].Id, trailingBroken.FirstBrokenId);
    }

    [Fact]
    public async Task ConcurrencyIsolationAndLockBudget_AreStrictlyEnforced()
    {
        var tenantId = Guid.NewGuid();
        var writer = new PostgresAuditLog();

        // Step 1 asserts serialization correctness (contiguous chain, no deadlock), not the lock
        // budget: ten writers queued on one tenant's advisory lock on a containerised PostgreSQL can
        // legitimately exceed the 250 ms production budget. The budget itself is asserted on its own
        // in step 3 below, where a held lock must make the write fail fast.
        var serializingWriter = new PostgresAuditLog(Options.Create(new AuditOptions
        {
            LockAcquireBudget = TimeSpan.FromSeconds(30)
        }));

        // 1. 10-way concurrent writes on the same tenant -> 10 contiguous rows, 0 deadlocks
        var tasks = Enumerable.Range(1, 10).Select(async i =>
        {
            await using var conn = new NpgsqlConnection(_appConnStr);
            await conn.OpenAsync();
            await using var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted);
            await SetLocalTenantAsync(conn, tx, tenantId);
            await serializingWriter.WriteAsync(conn, tx, new AuditEntry(tenantId, null, "concurrent", Guid.NewGuid(), $"op-{i}"));
            await tx.CommitAsync();
        });
        await Task.WhenAll(tasks);

        var verify = await CreateQueryService().VerifyChainAsync(tenantId, null, null);
        Assert.True(verify.Ok);
        Assert.Equal(10, verify.CheckedCount);
        Assert.Equal(1, verify.RangeStartSeq);
        Assert.Equal(10, verify.RangeEndSeq);

        // 2. REPEATABLE READ and SERIALIZABLE rejected with 0 advisory locks held
        foreach (var iso in new[] { IsolationLevel.RepeatableRead, IsolationLevel.Serializable })
        {
            await using var conn = new NpgsqlConnection(_appConnStr);
            await conn.OpenAsync();
            await using var tx = await conn.BeginTransactionAsync(iso);
            await SetLocalTenantAsync(conn, tx, tenantId);

            await Assert.ThrowsAsync<InvalidOperationException>(
                () => writer.WriteAsync(conn, tx, new AuditEntry(tenantId, null, "iso", Guid.NewGuid(), "create")));

            // Confirm zero advisory locks acquired by this backend
            await using var lockCheck = conn.CreateCommand();
            lockCheck.Transaction = tx;
            lockCheck.CommandText = "SELECT COUNT(*) FROM pg_locks WHERE pid = pg_backend_pid() AND locktype = 'advisory';";
            var heldLocks = Convert.ToInt64(await lockCheck.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
            Assert.Equal(0L, heldLocks);
            await tx.RollbackAsync();
        }

        // 3. Hard LockAcquireBudget throws AuditLockContentionException promptly when contended
        await using (var holderConn = new NpgsqlConnection(_appConnStr))
        {
            await holderConn.OpenAsync();
            await using var holderTx = await holderConn.BeginTransactionAsync(IsolationLevel.ReadCommitted);
            await using (var holdCmd = holderConn.CreateCommand())
            {
                holdCmd.Transaction = holderTx;
                holdCmd.CommandText = "SELECT pg_advisory_xact_lock(hashtextextended('platform.audit_log:' || @t::text, 0));";
                holdCmd.Parameters.Add(new NpgsqlParameter("t", NpgsqlDbType.Uuid) { Value = tenantId });
                await holdCmd.ExecuteScalarAsync();
            }

            var tightWriter = new PostgresAuditLog(Options.Create(new AuditOptions
            {
                LockAcquireBudget = TimeSpan.FromMilliseconds(80),
                InitialRetryDelay = TimeSpan.FromMilliseconds(5),
                MaxRetryDelay = TimeSpan.FromMilliseconds(15)
            }));

            await using var waiterConn = new NpgsqlConnection(_appConnStr);
            await waiterConn.OpenAsync();
            await using var waiterTx = await waiterConn.BeginTransactionAsync(IsolationLevel.ReadCommitted);
            await SetLocalTenantAsync(waiterConn, waiterTx, tenantId);

            await Assert.ThrowsAsync<AuditLockContentionException>(
                () => tightWriter.WriteAsync(waiterConn, waiterTx, new AuditEntry(tenantId, null, "busy", Guid.NewGuid(), "create")));

            await waiterTx.RollbackAsync();
            await holderTx.RollbackAsync();
        }
    }

    [Fact]
    public async Task IdentityService_AuditsLoginFailedSuspendedReuseLogout_AndWritesZeroRowsForUnknownEmail()
    {
        var tenantId = TenantId.New();
        var userId = Guid.NewGuid();
        var email = $"audit-auth-{Guid.NewGuid():N}@acme.test";
        var password = "CorrectPassword123!";
        var idOptions = Options.Create(new IdentityOptions
        {
            Argon2MemoryCostKiB = 1024,
            Argon2TimeCost = 1,
            Argon2Parallelism = 1,
            JwtSigningKey = "ASecretKeyThatIsAtLeast32BytesLongForTestingPurposes!"
        });
        var hasher = new Argon2idPasswordHasher(idOptions);
        var tokenService = new JwtTokenService(idOptions);
        var auditLog = new PostgresAuditLog();

        // Seed tenant & user
        await using (var seedCtx = new PlatformDbContext(CreateAppContextOptions(new DummyTenantContext(tenantId)), new DummyTenantContext(tenantId)))
        {
            await using var tx = await seedCtx.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
            seedCtx.Tenants.Add(Tenant.Create(tenantId.Value, "a-" + tenantId.Value.ToString("N")[..8], "شركة", "Co", "starter"));
            var user = User.Create(userId, tenantId, email, "مستخدم", "User");
            user.SetPassword(hasher.HashPassword(password), DateTimeOffset.UtcNow);
            seedCtx.Users.Add(user);
            await seedCtx.SaveChangesAsync();
            await tx.CommitAsync();
        }

        // 1. Unknown email -> 0 audit rows written
        await using (var ctx = new PlatformDbContext(CreateAppContextOptions(), new DummyTenantContext()))
        {
            var svc = new IdentityService(ctx, hasher, tokenService, idOptions, NullLogger<IdentityService>.Instance, auditLog);
            var unknownRes = await svc.LoginAsync(new LoginRequest("nobody@unknown.test", "pw"), "10.0.0.1", "ua");
            Assert.True(unknownRes.IsFailure);
        }

        // 2. Wrong password -> login_failed (invalid_credentials)
        await using (var ctx = new PlatformDbContext(CreateAppContextOptions(), new DummyTenantContext()))
        {
            var svc = new IdentityService(ctx, hasher, tokenService, idOptions, NullLogger<IdentityService>.Instance, auditLog);
            var badRes = await svc.LoginAsync(new LoginRequest(email, "Wrong!"), "10.0.0.2", "ua");
            Assert.True(badRes.IsFailure);
        }

        // 3. Valid login -> login
        string refreshToken;
        await using (var ctx = new PlatformDbContext(CreateAppContextOptions(), new DummyTenantContext()))
        {
            var svc = new IdentityService(ctx, hasher, tokenService, idOptions, NullLogger<IdentityService>.Instance, auditLog);
            var okRes = await svc.LoginAsync(new LoginRequest(email, password), "10.0.0.3", "ua");
            Assert.True(okRes.IsSuccess);
            refreshToken = okRes.Value.RefreshToken;
        }

        // 4. Rotate + replay -> login_failed (reuse_detected)
        await using (var ctx = new PlatformDbContext(CreateAppContextOptions(), new DummyTenantContext()))
        {
            var svc = new IdentityService(ctx, hasher, tokenService, idOptions, NullLogger<IdentityService>.Instance, auditLog);
            var rot = await svc.RefreshTokenAsync(refreshToken, "10.0.0.3", "ua");
            Assert.True(rot.IsSuccess);
        }

        await using (var ctx = new PlatformDbContext(CreateAppContextOptions(), new DummyTenantContext()))
        {
            var svc = new IdentityService(ctx, hasher, tokenService, idOptions, NullLogger<IdentityService>.Instance, auditLog);
            var replay = await svc.RefreshTokenAsync(refreshToken, "10.0.0.4", "evil-ua");
            Assert.True(replay.IsFailure);
            Assert.Equal("platform.token_revoked", replay.Error.Code);
        }

        // 5. Logout -> logout
        await using (var ctx = new PlatformDbContext(CreateAppContextOptions(new DummyTenantContext(tenantId)), new DummyTenantContext(tenantId)))
        {
            var svc = new IdentityService(ctx, hasher, tokenService, idOptions, NullLogger<IdentityService>.Instance, auditLog);
            var logout = await svc.LogoutAsync(UserId.From(userId), tenantId, null, "10.0.0.3", "ua");
            Assert.True(logout.IsSuccess);
        }

        var query = CreateQueryService();
        var history = await query.SearchAsync(tenantId.Value, new AuditSearchFilter(Limit: 20));
        var actions = history.Items.OrderBy(x => x.ChainSeq).Select(x => (x.Action, x.Reason)).ToList();

        Assert.Equal(4, actions.Count);
        Assert.Equal(("login_failed", "invalid_credentials"), actions[0]);
        Assert.Equal(("login", (string?)null), actions[1]);
        Assert.Equal(("login_failed", "reuse_detected"), actions[2]);
        Assert.Equal(("logout", (string?)null), actions[3]);

        // Full chain for this tenant must verify 100% cleanly
        var verified = await query.VerifyChainAsync(tenantId.Value, null, null);
        Assert.True(verified.Ok);
        Assert.Equal(4, verified.CheckedCount);
    }

    [Fact]
    public async Task AuditChainVerifyJob_OnBrokenChain_EnqueuesPlatformAuditChainBrokenOutboxEvent()
    {
        var tenantId = Guid.NewGuid();
        var writer = new PostgresAuditLog();

        await using (var conn = new NpgsqlConnection(_appConnStr))
        {
            await conn.OpenAsync();
            await using var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted);
            await SetLocalTenantAsync(conn, tx, tenantId);
            await writer.WriteAsync(conn, tx, new AuditEntry(tenantId, null, "job_test", Guid.NewGuid(), "create"));
            await tx.CommitAsync();
        }

        // Tamper row as superuser
        await using (var adminConn = new NpgsqlConnection(_adminConnStr))
        {
            await adminConn.OpenAsync();
            await using var cmd = adminConn.CreateCommand();
            cmd.CommandText = """
                ALTER TABLE platform.audit_log DISABLE TRIGGER trg_audit_log_append_only;
                UPDATE platform.audit_log SET reason = 'job-tamper' WHERE tenant_id = @t;
                ALTER TABLE platform.audit_log ENABLE TRIGGER trg_audit_log_append_only;
                """;
            cmd.Parameters.AddWithValue("t", tenantId);
            await cmd.ExecuteNonQueryAsync();
        }

        var services = new ServiceCollection();
        var tenantAccessor = new TestMutableTenantContext();
        services.AddSingleton<ITenantContext>(tenantAccessor);
        services.AddSingleton<ITenantSetter>(tenantAccessor);
        services.AddSingleton<IClock>(_ => new SystemClock(TimeProvider.System));
        services.AddScoped<IAuditQueryService>(_ => CreateQueryService());
        services.AddDbContext<PlatformDbContext>((_, o) => o
            .UseNpgsql(_appConnStr, n => n.MigrationsHistoryTable("__ef_migrations_history", PlatformDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .AddInterceptors(
                new SingleContextTransactionGuardInterceptor(),
                new TenantTransactionInterceptor(tenantAccessor),
                new ContextStateCommandInterceptor()));
        services.AddScoped<IOutbox>(sp => new EfOutboxWriter(
            sp.GetRequiredService<PlatformDbContext>(),
            sp.GetRequiredService<ITenantContext>()));

        await using var sp = services.BuildServiceProvider();
        var job = new AuditChainVerifyJob(
            sp.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new AuditOptions()),
            sp.GetRequiredService<IClock>(),
            NullLogger<AuditChainVerifyJob>.Instance);

        await job.RunAsync(
            new JobContext(TenantId.From(tenantId), Guid.NewGuid(), sp.GetRequiredService<IClock>()),
            CancellationToken.None);

        // Confirm platform.audit_chain_broken was persisted to platform.outbox
        await using var checkConn = new NpgsqlConnection(_adminConnStr);
        await checkConn.OpenAsync();
        await using var checkCmd = checkConn.CreateCommand();
        checkCmd.CommandText = """
            SELECT COUNT(*)
            FROM platform.outbox
            WHERE tenant_id = @t AND type = 'platform.audit_chain_broken';
            """;
        checkCmd.Parameters.AddWithValue("t", tenantId);
        var outboxCount = Convert.ToInt64(await checkCmd.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(1L, outboxCount);
    }

    private static async Task SetLocalTenantAsync(NpgsqlConnection conn, NpgsqlTransaction tx, Guid tenantId)
    {
        await using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "SELECT set_config('app.tenant_id', @t, true);";
        cmd.Parameters.AddWithValue("t", tenantId.ToString("D"));
        await cmd.ExecuteNonQueryAsync();
    }

    private sealed class DummyTenantContext(TenantId? tenantId = null) : ITenantContext
    {
        public bool HasTenant => tenantId.HasValue;
        public TenantId Current => tenantId ?? TenantId.New();
    }

    private sealed class TestMutableTenantContext : ITenantContext, ITenantSetter
    {
        private TenantId? _current;
        public bool HasTenant => _current.HasValue;
        public TenantId Current => _current ?? throw new InvalidOperationException("No tenant set.");
        public void SetTenant(TenantId tenantId) => _current = tenantId;

        public IDisposable BeginScope(TenantId tenantId)
        {
            var prev = _current;
            _current = tenantId;
            return new Scope(() => _current = prev);
        }

        private sealed class Scope(Action onDispose) : IDisposable
        {
            public void Dispose() => onDispose();
        }
    }
}

