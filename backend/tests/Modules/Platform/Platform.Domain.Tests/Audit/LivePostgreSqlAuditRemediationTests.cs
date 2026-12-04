using System.Collections.Concurrent;
using System.Data;
using System.Security.Cryptography;
using Construction.Kernel;
using Construction.Kernel.Audit;
using Construction.Kernel.Identity;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;
using Construction.Kernel.Users;
using Construction.Messaging;
using Construction.Persistence;
using Construction.Persistence.Interceptors;
using Construction.Platform.Contracts.Audit;
using Construction.Platform.Contracts.Identity;
using Construction.Platform.Core.Application.Audit;
using Construction.Platform.Core.Domain.Identity;
using Construction.Platform.Core.Domain.Tenancy;
using Construction.Platform.Infrastructure.Audit;
using Construction.Platform.Infrastructure.Identity;
using Construction.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Npgsql;
using NpgsqlTypes;
using Testcontainers.PostgreSql;
using Xunit;

namespace Construction.Platform.Domain.Tests.Audit;

/// <summary>
/// Live PostgreSQL 17 integration tests covering the PLT-109 remediation matrix:
/// - True Expand -> Backfill -> Contract lifecycle with cc_migrator under FORCE RLS
/// - Individual verification of all 18 immutable non-chain columns in guard_audit_log()
/// - Bidirectional pg_has_role membership rejection &amp; Contract fail-closed
/// - Writer / Backfill / Verifier continuous chain consistency
/// - Bounded verification edge cases (deleted first/last/interior, missing leading, outside-range gap)
/// - Auth audit flows (account_locked on 5th + already-locked, tenant_suspended, unknown-email telemetry)
/// - Relational transaction lifecycle (audit failure, rollback, commit block, terminal block, UseTransaction, TransactionStarted reuse, exception preservation)
/// - Deterministic barrier RoleService + PostgresAuditLog deadlock regression test (0 40P01).
/// </summary>
public sealed class LivePostgreSqlAuditRemediationTests : IAsyncLifetime
{
    private PostgreSqlContainer? _container;
    private string _adminConnStr = default!;
    private string _appConnStr = default!;
    private string _migratorConnStr = default!;
    private string _appPassword = default!;
    private string _migratorPassword = default!;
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
                    .WithDatabase("bonyan_audit_rem_test")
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

        _appPassword = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        _migratorPassword = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));

        await ProvisionRolesAsync(_adminConnStr, _appPassword, _migratorPassword);

        _appConnStr = new NpgsqlConnectionStringBuilder(_adminConnStr) { Username = "app", Password = _appPassword }.ConnectionString;
        _migratorConnStr = new NpgsqlConnectionStringBuilder(_adminConnStr) { Username = "cc_migrator", Password = _migratorPassword }.ConnectionString;

        await using (var ctx = new PlatformDbContext(CreateAdminOptions(_adminConnStr), new DummyTenantContext()))
        {
            await ctx.Database.MigrateAsync();
        }

        await GrantRuntimeAndMigratorPrivilegesAsync(_adminConnStr);
    }

    private async Task InitializeOnExistingPostgresAsync(string serverConnStr)
    {
        _localServerConnStr = serverConnStr;
        _localTempDbName = $"bonyan_audit_rem_{Guid.NewGuid():N}";
        await using var serverConn = new NpgsqlConnection(serverConnStr);
        await serverConn.OpenAsync();
        await using var createCmd = serverConn.CreateCommand();
        createCmd.CommandText = $"CREATE DATABASE \"{_localTempDbName}\";";
        await createCmd.ExecuteNonQueryAsync();
        _adminConnStr = new NpgsqlConnectionStringBuilder(serverConnStr) { Database = _localTempDbName }.ConnectionString;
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

    [Fact]
    public async Task ExpandBackfillContract_All18ImmutableColumns_RoleMembershipGuards_AndWriterBackfillVerifierConsistency()
    {
        // Spin up a fresh isolated database on the same PG 17 server to test the TRUE Expand -> Backfill -> Contract lifecycle.
        var freshDbName = $"bonyan_ebc_{Guid.NewGuid():N}";
        var serverAdminConn = new NpgsqlConnectionStringBuilder(_adminConnStr) { Database = "postgres" }.ConnectionString;
        await using (var srv = new NpgsqlConnection(serverAdminConn))
        {
            await srv.OpenAsync();
            await using var cmd = srv.CreateCommand();
            cmd.CommandText = $"CREATE DATABASE \"{freshDbName}\";";
            await cmd.ExecuteNonQueryAsync();
        }

        try
        {
            var freshAdminConn = new NpgsqlConnectionStringBuilder(_adminConnStr) { Database = freshDbName }.ConnectionString;
            var freshMigratorConn = new NpgsqlConnectionStringBuilder(freshAdminConn) { Username = "cc_migrator", Password = _migratorPassword }.ConnectionString;
            var freshAppConn = new NpgsqlConnectionStringBuilder(freshAdminConn) { Username = "app", Password = _appPassword }.ConnectionString;

            await using (var conn = new NpgsqlConnection(freshAdminConn))
            {
                await conn.OpenAsync();
                await using var ext = conn.CreateCommand();
                ext.CommandText = "CREATE EXTENSION IF NOT EXISTS citext SCHEMA public;";
                await ext.ExecuteNonQueryAsync();
            }

            // 1. Migrate ONLY up to pre-PLT-109 schema (20261201100000_AddProcurementPermissions)
            await using (var preCtx = new PlatformDbContext(CreateAdminOptions(freshAdminConn), new DummyTenantContext()))
            {
                var migrator = preCtx.GetService<IMigrator>();
                await migrator.MigrateAsync("20261201100000_AddProcurementPermissions");
            }

            // 2. Seed 2 tenants via EF + legacy unhashed audit rows (tenantA: 3 rows, tenantB: 2 rows)
            var tenantA = Guid.NewGuid();
            var tenantB = Guid.NewGuid();
            var legacyA1 = Guid.CreateVersion7();
            var legacyA2 = Guid.CreateVersion7();
            var legacyA3 = Guid.CreateVersion7();
            var legacyB1 = Guid.CreateVersion7();
            var legacyB2 = Guid.CreateVersion7();
            var baseTime = new DateTimeOffset(2026, 11, 1, 10, 0, 0, TimeSpan.Zero);

            await using (var seedTenantCtx = new PlatformDbContext(CreateAdminOptions(freshAdminConn), new DummyTenantContext()))
            {
                seedTenantCtx.Tenants.Add(Tenant.Create(tenantA, "legacy-a", "أ", "Legacy A", "starter"));
                seedTenantCtx.Tenants.Add(Tenant.Create(tenantB, "legacy-b", "ب", "Legacy B", "starter"));
                await seedTenantCtx.SaveChangesAsync();
            }

            await using (var conn = new NpgsqlConnection(freshAdminConn))
            {
                await conn.OpenAsync();
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = """
                    INSERT INTO platform.audit_log (id, tenant_id, at, user_id, entity_type, entity_id, action, before, after, reason, ip_address, correlation_id)
                    VALUES
                        (@a1, @ta, @t1, NULL, 'role', @a1, 'create', '{"k":1.0}'::jsonb, '{"v":"أ"}'::jsonb, 'legacy-1', '127.0.0.1', @a1),
                        (@a2, @ta, @t2, NULL, 'role', @a2, 'update', '{"k":1}'::jsonb,   '{"v":"ب"}'::jsonb, 'legacy-2', '127.0.0.1', @a2),
                        (@a3, @ta, @t3, NULL, 'role', @a3, 'update', '{"k":2}'::jsonb,   '{"v":"ج"}'::jsonb, 'legacy-3', '127.0.0.1', @a3),
                        (@b1, @tb, @t1, NULL, 'user', @b1, 'login',  NULL,               '{"ok":true}'::jsonb, 'b-1',    '10.0.0.1',  @b1),
                        (@b2, @tb, @t2, NULL, 'user', @b2, 'logout', NULL,               NULL,                 'b-2',    '10.0.0.1',  @b2);

                    -- Hand off ownership of platform.audit_log + narrow schema/table privileges to cc_migrator
                    GRANT USAGE, CREATE ON SCHEMA platform TO cc_migrator;
                    GRANT SELECT ON TABLE platform.tenants TO cc_migrator;
                    GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE platform.__ef_migrations_history TO cc_migrator;
                    -- The migrations applied after this point seed the RBAC catalog, so the least-privilege
                    -- migration role needs write access to those tables exactly as it has in production.
                    GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE platform.roles TO cc_migrator;
                    GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE platform.permissions TO cc_migrator;
                    GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE platform.role_permissions TO cc_migrator;
                    GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE platform.user_roles TO cc_migrator;
                    ALTER TABLE platform.audit_log OWNER TO cc_migrator;
                    ALTER FUNCTION platform.guard_audit_log() OWNER TO cc_migrator;
                    GRANT USAGE ON SCHEMA platform TO app;
                    GRANT SELECT, INSERT ON TABLE platform.audit_log TO app;
                    REVOKE UPDATE, DELETE, TRUNCATE ON TABLE platform.audit_log FROM app;
                    REVOKE ALL ON TABLE platform.audit_log FROM PUBLIC;
                    """;
                cmd.Parameters.AddWithValue("ta", tenantA);
                cmd.Parameters.AddWithValue("tb", tenantB);
                cmd.Parameters.AddWithValue("a1", legacyA1);
                cmd.Parameters.AddWithValue("a2", legacyA2);
                cmd.Parameters.AddWithValue("a3", legacyA3);
                cmd.Parameters.AddWithValue("b1", legacyB1);
                cmd.Parameters.AddWithValue("b2", legacyB2);
                cmd.Parameters.AddWithValue("t1", baseTime);
                cmd.Parameters.AddWithValue("t2", baseTime.AddSeconds(10));
                cmd.Parameters.AddWithValue("t3", baseTime.AddSeconds(20));
                await cmd.ExecuteNonQueryAsync();
            }

            // 3. Apply Migration 1 ONLY (Expand) as cc_migrator
            await using (var migCtx = new PlatformDbContext(CreateAdminOptions(freshMigratorConn), new DummyTenantContext()))
            {
                var migrator = migCtx.GetService<IMigrator>();
                await migrator.MigrateAsync("20261202010000_AddAuditLogHashChainColumns");
            }

            // 4. Test ALL 18 immutable non-chain columns individually as cc_migrator during Expand window
            var validHash = new byte[32];
            validHash[0] = 0xAB;
            (string Column, string SetExpr)[] immutableColumnAttacks =
            [
                ("id", "id = gen_random_uuid()"),
                ("tenant_id", $"tenant_id = '{tenantB}'::uuid"),
                ("at", "at = at + interval '1 second'"),
                ("user_id", $"user_id = '{Guid.NewGuid()}'::uuid"),
                ("entity_type", "entity_type = 'tampered'"),
                ("entity_id", $"entity_id = '{Guid.NewGuid()}'::uuid"),
                ("action", "action = 'tampered'"),
                ("before", "before = '{\"tampered\":true}'::jsonb"),
                ("after", "after = '{\"tampered\":true}'::jsonb"),
                ("reason", "reason = 'tampered'"),
                ("ip_address", "ip_address = '9.9.9.9'"),
                ("correlation_id", $"correlation_id = '{Guid.NewGuid()}'::uuid"),
                ("module_code", "module_code = 'procurement'"),
                ("project_id", $"project_id = '{Guid.NewGuid()}'::uuid"),
                ("actor_type", "actor_type = 'system'"),
                ("changed_fields", "changed_fields = ARRAY['tampered']"),
                ("user_agent", "user_agent = 'tampered-ua'"),
                ("hash_version", "hash_version = 2")
            ];
            Assert.Equal(18, immutableColumnAttacks.Length);

            foreach (var (col, setExpr) in immutableColumnAttacks)
            {
                await using var migConn = new NpgsqlConnection(freshMigratorConn);
                await migConn.OpenAsync();
                await using var tx = await migConn.BeginTransactionAsync(IsolationLevel.ReadCommitted);
                await SetLocalTenantAsync(migConn, tx, tenantA);

                await using var attackCmd = migConn.CreateCommand();
                attackCmd.Transaction = tx;
                attackCmd.CommandText = $"""
                    UPDATE platform.audit_log
                    SET chain_seq = 1, prev_hash = NULL, row_hash = @h, {setExpr}
                    WHERE id = @id AND tenant_id = @t;
                    """;
                attackCmd.Parameters.Add(new NpgsqlParameter("h", NpgsqlDbType.Bytea) { Value = validHash });
                attackCmd.Parameters.AddWithValue("id", legacyA1);
                attackCmd.Parameters.AddWithValue("t", tenantA);

                var pgEx = await Assert.ThrowsAsync<PostgresException>(() => attackCmd.ExecuteNonQueryAsync());
                Assert.True(
                    pgEx.MessageText.Contains("append-only", StringComparison.OrdinalIgnoreCase)
                    || pgEx.SqlState == "42501", // RLS WITH CHECK when tenant_id changed
                    $"Immutable column '{col}' was not rejected as expected: {pgEx.MessageText}");

                await tx.RollbackAsync();
            }

            // 5. Test bidirectional role-membership guard in AuditChainBackfillRunner
            var runner = new AuditChainBackfillRunner(NullLogger<AuditChainBackfillRunner>.Instance);
            await using (var adminConn = new NpgsqlConnection(freshAdminConn))
            {
                await adminConn.OpenAsync();
                await using (var g1 = adminConn.CreateCommand())
                {
                    g1.CommandText = "GRANT app TO cc_migrator;";
                    await g1.ExecuteNonQueryAsync();
                }

                await Assert.ThrowsAsync<InvalidOperationException>(() => runner.RunAsync(freshMigratorConn, dryRun: true));

                await using (var r1 = adminConn.CreateCommand())
                {
                    r1.CommandText = "REVOKE app FROM cc_migrator; GRANT cc_migrator TO app;";
                    await r1.ExecuteNonQueryAsync();
                }

                await Assert.ThrowsAsync<InvalidOperationException>(() => runner.RunAsync(freshMigratorConn, dryRun: true));

                await using (var r2 = adminConn.CreateCommand())
                {
                    r2.CommandText = "REVOKE cc_migrator FROM app;";
                    await r2.ExecuteNonQueryAsync();
                }
            }

            // 6. Verify Contract Migration 2 FAILS CLOSED while unhashed rows remain
            await using (var contractFailCtx = new PlatformDbContext(CreateAdminOptions(freshMigratorConn), new DummyTenantContext()))
            {
                var migrator = contractFailCtx.GetService<IMigrator>();
                var contractEx = await Assert.ThrowsAsync<PostgresException>(
                    () => migrator.MigrateAsync("20261202020000_EnforceAuditLogHashChainConstraints"));
                Assert.Contains("unhashed", contractEx.MessageText, StringComparison.OrdinalIgnoreCase);
            }

            // 7. Dry-run backfill -> Real backfill -> Idempotent rerun
            var dryRunSummary = await runner.RunAsync(freshMigratorConn, dryRun: true);
            Assert.Equal(2, dryRunSummary.TenantsScanned);
            Assert.Equal(5, dryRunSummary.RowsUpdated);
            Assert.True(dryRunSummary.DryRun);

            var realSummary = await runner.RunAsync(freshMigratorConn, dryRun: false);
            Assert.Equal(2, realSummary.TenantsScanned);
            Assert.Equal(2, realSummary.TenantsBackfilled);
            Assert.Equal(5, realSummary.RowsUpdated);

            var idempotentSummary = await runner.RunAsync(freshMigratorConn, dryRun: false, verifyExistingHashes: true);
            Assert.Equal(2, idempotentSummary.TenantsScanned);
            Assert.Equal(2, idempotentSummary.TenantsSkippedAlreadyValid);
            Assert.Equal(0, idempotentSummary.RowsUpdated);

            // 8. Apply Contract Migration 2 as cc_migrator -> succeeds!
            await using (var contractCtx = new PlatformDbContext(CreateAdminOptions(freshMigratorConn), new DummyTenantContext()))
            {
                var migrator = contractCtx.GetService<IMigrator>();
                await migrator.MigrateAsync("20261202020000_EnforceAuditLogHashChainConstraints");
            }

            // 9. Writer / Backfill / Verifier continuous chain consistency
            var liveWriter = new PostgresAuditLog();
            for (var i = 0; i < 2; i++)
            {
                await using var appConn = new NpgsqlConnection(freshAppConn);
                await appConn.OpenAsync();
                await using var tx = await appConn.BeginTransactionAsync(IsolationLevel.ReadCommitted);
                await SetLocalTenantAsync(appConn, tx, tenantA);
                await liveWriter.WriteAsync(appConn, tx, new AuditEntry(tenantA, null, "role", Guid.NewGuid(), $"live-{i}"));
                await tx.CommitAsync();
                await Task.Delay(5);
            }

            var freshQuery = new PostgresAuditQueryService(_ => Task.FromResult<System.Data.Common.DbConnection>(new NpgsqlConnection(freshAppConn)));

            // Full chain for tenantA (3 backfilled + 2 live = 5) and tenantB (2 backfilled)
            var fullA = await freshQuery.VerifyChainAsync(tenantA, null, null);
            Assert.True(fullA.Ok);
            Assert.Equal(5, fullA.CheckedCount);
            Assert.Equal(1, fullA.RangeStartSeq);
            Assert.Equal(5, fullA.RangeEndSeq);

            var fullB = await freshQuery.VerifyChainAsync(tenantB, null, null);
            Assert.True(fullB.Ok);
            Assert.Equal(2, fullB.CheckedCount);

            // Bounded verification spanning legacy row 2 through live row 4
            var pageA = await freshQuery.SearchAsync(tenantA, new AuditSearchFilter(Limit: 10));
            var orderedA = pageA.Items.OrderBy(x => x.ChainSeq).ToList();
            var crossBoundary = await freshQuery.VerifyChainAsync(tenantA, orderedA[1].At, orderedA[3].At);
            Assert.True(crossBoundary.Ok);
            Assert.Equal("bounded_range", crossBoundary.VerificationScope);
            Assert.Equal(3, crossBoundary.CheckedCount);
            Assert.Equal(2, crossBoundary.RangeStartSeq);
            Assert.Equal(4, crossBoundary.RangeEndSeq);
            Assert.True(crossBoundary.LeadingBoundaryVerified);
            Assert.True(crossBoundary.TrailingBoundaryVerified);
        }
        finally
        {
            try
            {
                await using var srv = new NpgsqlConnection(serverAdminConn);
                await srv.OpenAsync();
                await using var drop = srv.CreateCommand();
                drop.CommandText = $"""
                    SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE datname = '{freshDbName}' AND pid <> pg_backend_pid();
                    DROP DATABASE IF EXISTS "{freshDbName}";
                    """;
                await drop.ExecuteNonQueryAsync();
            }
            catch
            {
            }
        }
    }

    [Fact]
    public async Task BoundedVerificationEdgeCases_DetectsDeletedFirstLastInterior_MissingLeading_AndOutsideRangeGap()
    {
        var tenantId = Guid.NewGuid();
        var writer = new PostgresAuditLog();
        var query = CreateQueryService();

        for (var i = 1; i <= 6; i++)
        {
            await using var conn = new NpgsqlConnection(_appConnStr);
            await conn.OpenAsync();
            await using var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted);
            await SetLocalTenantAsync(conn, tx, tenantId);
            await writer.WriteAsync(conn, tx, new AuditEntry(tenantId, null, "edge", Guid.NewGuid(), $"step-{i}"));
            await tx.CommitAsync();
            await Task.Delay(5);
        }

        var rows = (await query.SearchAsync(tenantId, new AuditSearchFilter(Limit: 10)))
            .Items.OrderBy(x => x.ChainSeq).ToList();
        Assert.Equal(6, rows.Count);

        // 1. Valid interior range [3..4]
        var validInterior = await query.VerifyChainAsync(tenantId, rows[2].At, rows[3].At);
        Assert.True(validInterior.Ok);
        Assert.True(validInterior.LeadingBoundaryVerified);
        Assert.True(validInterior.TrailingBoundaryVerified);

        // 2. Delete row 1 (outside range [3..4]) -> bounded [3..4] still sees intact leading boundary (row 2),
        //    while full-chain verification detects genesis_seq_mismatch!
        await DeleteAuditRowAsSuperuserAsync(tenantId, 1);
        var outsideGapBounded = await query.VerifyChainAsync(tenantId, rows[2].At, rows[3].At);
        Assert.True(outsideGapBounded.Ok);
        Assert.True(outsideGapBounded.LeadingBoundaryVerified);

        var deletedFirstFull = await query.VerifyChainAsync(tenantId, null, null);
        Assert.False(deletedFirstFull.Ok);
        Assert.StartsWith("genesis_seq_mismatch", deletedFirstFull.FailureReason);

        // 3. Delete row 2 (leading boundary of [3..4]) -> bounded [3..4] detects leading_boundary_missing
        await DeleteAuditRowAsSuperuserAsync(tenantId, 2);
        var missingLeading = await query.VerifyChainAsync(tenantId, rows[2].At, rows[3].At);
        Assert.False(missingLeading.Ok);
        Assert.False(missingLeading.LeadingBoundaryVerified);
        Assert.Equal("leading_boundary_missing", missingLeading.FailureReason);

        // 4. Delete row 5 (trailing boundary before row 6) -> bounded [3..4] (if leading existed) or [4..6] detects gap
        await DeleteAuditRowAsSuperuserAsync(tenantId, 5);
        var deletedInterior = await query.VerifyChainAsync(tenantId, rows[3].At, rows[5].At);
        Assert.False(deletedInterior.Ok);
        Assert.StartsWith("chain_seq_gap", deletedInterior.FailureReason);

        // 5. Delete last row (row 6) -> verify on a fresh tenant where seq 1..3 exist and seq 3 is deleted while seq 1..2 intact
        var tenant2 = Guid.NewGuid();
        for (var i = 1; i <= 4; i++)
        {
            await using var conn = new NpgsqlConnection(_appConnStr);
            await conn.OpenAsync();
            await using var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted);
            await SetLocalTenantAsync(conn, tx, tenant2);
            await writer.WriteAsync(conn, tx, new AuditEntry(tenant2, null, "edge2", Guid.NewGuid(), $"s-{i}"));
            await tx.CommitAsync();
            await Task.Delay(5);
        }

        var rows2 = (await query.SearchAsync(tenant2, new AuditSearchFilter(Limit: 10)))
            .Items.OrderBy(x => x.ChainSeq).ToList();
        await DeleteAuditRowAsSuperuserAsync(tenant2, 3); // gap right after [1..2] while row 4 exists -> trailing_boundary_gap
        var trailingGap = await query.VerifyChainAsync(tenant2, rows2[0].At, rows2[1].At);
        Assert.False(trailingGap.Ok);
        Assert.False(trailingGap.TrailingBoundaryVerified);
        Assert.StartsWith("trailing_boundary_gap", trailingGap.FailureReason);
    }

    [Fact]
    public async Task IdentityService_AccountLocked_TenantSuspended_AndUnknownEmailTelemetry()
    {
        var tenantId = TenantId.New();
        var userId = Guid.NewGuid();
        var email = $"lockout-{Guid.NewGuid():N}@acme.test";
        var password = "CorrectPassword123!";
        var idOptions = CreateIdentityOptions();
        var hasher = new Argon2idPasswordHasher(idOptions);
        var tokenService = new JwtTokenService(idOptions);
        var auditLog = new PostgresAuditLog();
        var logger = new CapturingLogger<IdentityService>();

        await SeedTenantAndUserAsync(tenantId, userId, email, hasher.HashPassword(password), suspended: false);

        // 1. Unknown email -> generic 401, 0 DB rows, structured warning without raw email
        var unknownEmail = $"secret-unknown-{Guid.NewGuid():N}@leakcheck.test";
        await using (var ctx = new PlatformDbContext(CreateAppOptions(), new DummyTenantContext()))
        {
            var svc = new IdentityService(ctx, hasher, tokenService, idOptions, logger, auditLog);
            var res = await svc.LoginAsync(new LoginRequest(unknownEmail, "pw"), "10.1.1.1", "ua");
            Assert.True(res.IsFailure);
            Assert.Equal("platform.invalid_credentials", res.Error.Code);
        }

        Assert.Contains(logger.Entries, e => e.Level == LogLevel.Warning && !e.Message.Contains(unknownEmail, StringComparison.OrdinalIgnoreCase));

        // 2. 5 failed logins -> 5th triggers account_locked, 6th hits already-locked
        for (var attempt = 1; attempt <= 6; attempt++)
        {
            await using var ctx = new PlatformDbContext(CreateAppOptions(), new DummyTenantContext());
            var svc = new IdentityService(ctx, hasher, tokenService, idOptions, logger, auditLog);
            var res = await svc.LoginAsync(new LoginRequest(email, "WrongPassword!"), "10.1.1.2", "ua");
            Assert.True(res.IsFailure);
            Assert.Equal(attempt < 5 ? "platform.invalid_credentials" : "platform.account_locked", res.Error.Code);
        }

        var query = CreateQueryService();
        var lockEvents = (await query.SearchAsync(tenantId.Value, new AuditSearchFilter(Limit: 20)))
            .Items.OrderBy(x => x.ChainSeq).ToList();
        Assert.Equal(6, lockEvents.Count);
        Assert.All(lockEvents.Take(4), e => Assert.Equal(("login_failed", "invalid_credentials"), (e.Action, e.Reason)));
        Assert.All(lockEvents.Skip(4), e => Assert.Equal(("login_failed", "account_locked"), (e.Action, e.Reason)));

        // 3. Suspended tenant -> valid password commits login_failed (tenant_suspended) with 0 refresh tokens issued
        var suspTenantId = TenantId.New();
        var suspUserId = Guid.NewGuid();
        var suspEmail = $"suspended-{Guid.NewGuid():N}@acme.test";
        await SeedTenantAndUserAsync(suspTenantId, suspUserId, suspEmail, hasher.HashPassword(password), suspended: true);

        await using (var ctx = new PlatformDbContext(CreateAppOptions(), new DummyTenantContext()))
        {
            var svc = new IdentityService(ctx, hasher, tokenService, idOptions, logger, auditLog);
            var res = await svc.LoginAsync(new LoginRequest(suspEmail, password), "10.1.1.3", "ua");
            Assert.True(res.IsFailure);
            Assert.Equal("platform.tenant_suspended", res.Error.Code);
        }

        var suspEvents = (await query.SearchAsync(suspTenantId.Value, new AuditSearchFilter(Limit: 10))).Items;
        Assert.Single(suspEvents);
        Assert.Equal("login_failed", suspEvents[0].Action);
        Assert.Equal("tenant_suspended", suspEvents[0].Reason);

        await using (var verifyCtx = new PlatformDbContext(CreateAppOptions(new DummyTenantContext(suspTenantId)), new DummyTenantContext(suspTenantId)))
        {
            await using var tx = await verifyCtx.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
            Assert.Equal(0, await verifyCtx.RefreshTokens.AsNoTracking().CountAsync(t => t.UserId == suspUserId));
            await tx.RollbackAsync();
        }
    }

    [Fact]
    public async Task TransactionLifecycle_AuditFailure_Rollback_CommitBlock_TerminalBlock_UseTransaction_AndTransactionStartedReuse()
    {
        var tenantId = TenantId.New();
        var tenantCtx = new DummyTenantContext(tenantId);
        var failingWriter = new FailingAuditTrailWriter(new InvalidOperationException("Simulated audit sink failure"));
        var auditInterceptor = new AuditLogSaveChangesInterceptor(failingWriter, tenantCtx, new StubUserContext(Guid.NewGuid()));

        // Create a temporary table for our audited test entity
        await using (var adminConn = new NpgsqlConnection(_adminConnStr))
        {
            await adminConn.OpenAsync();
            await using var ddl = adminConn.CreateCommand();
            ddl.CommandText = """
                CREATE TABLE IF NOT EXISTS platform.test_audited_items (
                    id uuid PRIMARY KEY,
                    tenant_id uuid NOT NULL,
                    name text NOT NULL
                );
                GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE platform.test_audited_items TO app;
                """;
            await ddl.ExecuteNonQueryAsync();
        }

        // 1. Audit write failure in SavedChangesAsync -> primary exception surfaces, ChangeTracker NOT cleared,
        //    Commit blocked, subsequent EF query blocked, Rollback succeeds!
        var options = new DbContextOptionsBuilder<AuditedPgDbContext>()
            .UseNpgsql(_appConnStr)
            .AddInterceptors(
                auditInterceptor,
                new ContextStateCommandInterceptor(),
                new SingleContextTransactionGuardInterceptor(),
                new TenantTransactionInterceptor(tenantCtx))
            .Options;

        await using (var db = new AuditedPgDbContext(options, tenantCtx))
        {
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
            var entity = new TestAuditedItem { Id = Guid.NewGuid(), TenantId = tenantId, Name = "MustRollback" };
            db.Items.Add(entity);

            var primary = await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
            Assert.Equal("Simulated audit sink failure", primary.Message);

            // ChangeTracker is NOT cleared
            Assert.NotEmpty(db.ChangeTracker.Entries());

            // Commit is blocked
            await Assert.ThrowsAsync<InvalidOperationException>(() => tx.CommitAsync());

            // Subsequent EF operation is blocked (terminal context)
            await Assert.ThrowsAsync<InvalidOperationException>(() => db.Items.CountAsync());

            // Rollback succeeds cleanly
            await tx.RollbackAsync();
        }

        // 2. UseTransaction replacement of an active transaction is rejected
        await using (var db = new AuditedPgDbContext(options, tenantCtx))
        {
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
            await using var otherConn = new NpgsqlConnection(_appConnStr);
            await otherConn.OpenAsync();
            await using var otherTx = await otherConn.BeginTransactionAsync(IsolationLevel.ReadCommitted);

            await Assert.ThrowsAsync<InvalidOperationException>(() => db.Database.UseTransactionAsync(otherTx));
            await tx.RollbackAsync();
            await otherTx.RollbackAsync();
        }

        // 3. TransactionStarted exception (from TenantTransactionInterceptor when ITenantContext throws)
        //    caught by caller -> DbContext reuse is blocked
        var throwingTenantCtx = new ThrowingTenantContext();
        var throwOptions = new DbContextOptionsBuilder<AuditedPgDbContext>()
            .UseNpgsql(_appConnStr)
            .AddInterceptors(
                new ContextStateCommandInterceptor(),
                new SingleContextTransactionGuardInterceptor(),
                new TenantTransactionInterceptor(throwingTenantCtx))
            .Options;

        await using (var db = new AuditedPgDbContext(throwOptions, throwingTenantCtx))
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted));

            // Attempted reuse after caught TransactionStarted failure -> blocked!
            await Assert.ThrowsAsync<InvalidOperationException>(() => db.Items.CountAsync());
        }
    }

    [Fact]
    public async Task RoleServiceDeadlockRegression_ConcurrentRoleMutationsAndAuditWrites_Zero40P01()
    {
        var tenantId = TenantId.New();
        var actorId = Guid.NewGuid();
        var tenantCtx = new DummyTenantContext(tenantId);

        // Seed tenant & provision system roles
        await using (var seedCtx = new PlatformDbContext(CreateAppOptions(tenantCtx), tenantCtx))
        {
            await using var tx = await seedCtx.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
            seedCtx.Tenants.Add(Tenant.Create(tenantId.Value, "dl-" + tenantId.Value.ToString("N")[..8], "شركة", "Deadlock Co", "growth"));
            var user = User.Create(actorId, tenantId, $"dl-{actorId:N}@acme.test", "مدير", "Admin");
            seedCtx.Users.Add(user);
            await seedCtx.SaveChangesAsync();
            await tx.CommitAsync();
        }

        var cache = new MemoryCache(new MemoryCacheOptions());
        var clock = new SystemClock(TimeProvider.System);
        var tenantSetter = new StubTenantSetter(tenantId);
        await using (var provCtx = new PlatformDbContext(CreateAppOptions(tenantCtx), tenantCtx))
        {
            var provAuth = new AuthorizationContext(provCtx, cache, tenantSetter, clock, NullLogger<AuthorizationContext>.Instance);
            var provisioner = new TenantRoleProvisioner(
                provCtx,
                new PostgresAuditLog(),
                provAuth,
                tenantSetter,
                clock);
            await provisioner.ProvisionTenantAsync(tenantId.Value);
        }

        // Synchronize 4 concurrent unchanged RoleService mutations + 4 direct PostgresAuditLog writes using a Barrier
        const int workers = 8;
        using var barrier = new Barrier(workers);
        var errors = new ConcurrentBag<Exception>();

        var tasks = Enumerable.Range(0, workers).Select(i => Task.Run(async () =>
        {
            try
            {
                barrier.SignalAndWait(TimeSpan.FromSeconds(15));

                if (i % 2 == 0)
                {
                    await using var ctx = new PlatformDbContext(CreateAppOptions(tenantCtx), tenantCtx);
                    var authCtx = new AuthorizationContext(ctx, cache, tenantSetter, clock, NullLogger<AuthorizationContext>.Instance);
                    var outbox = new EfOutboxWriter(ctx, tenantCtx);
                    var roleSvc = new RoleService(
                        ctx,
                        new PostgresAuditLog(),
                        authCtx,
                        tenantSetter,
                        clock,
                        outbox);

                    var res = await roleSvc.CreateRoleAsync(
                        tenantId.Value,
                        actorId,
                        new CreateRoleRequest(
                            Code: $"custom.dl_{i}",
                            NameAr: $"دور {i}",
                            NameEn: $"Role {i}",
                            Description: "Deadlock test",
                            Reason: "deadlock regression"));

                    Assert.True(res.IsSuccess, res.IsFailure ? res.Error.Message : null);
                }
                else
                {
                    var writer = new PostgresAuditLog();
                    await using var conn = new NpgsqlConnection(_appConnStr);
                    await conn.OpenAsync();
                    await using var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted);
                    await SetLocalTenantAsync(conn, tx, tenantId.Value);
                    await writer.WriteAsync(conn, tx, new AuditEntry(tenantId.Value, actorId, "deadlock_probe", Guid.NewGuid(), $"probe-{i}"));
                    await tx.CommitAsync();
                }
            }
            catch (Exception ex)
            {
                errors.Add(ex);
            }
        })).ToArray();

        await Task.WhenAll(tasks);

        Assert.DoesNotContain(errors, e => e is PostgresException pg && pg.SqlState == "40P01");
        Assert.Empty(errors);

        var verify = await CreateQueryService().VerifyChainAsync(tenantId.Value, null, null);
        Assert.True(verify.Ok);
        Assert.True(verify.CheckedCount >= workers);
    }

    [Fact]
    public async Task Migration2Contract_FailsClosedOnOrphanedAuditRows_AbsentFromTenants()
    {
        var freshDbName = $"bonyan_orphan_{Guid.NewGuid():N}";
        var serverAdminConn = new NpgsqlConnectionStringBuilder(_adminConnStr) { Database = "postgres" }.ConnectionString;
        await using (var srv = new NpgsqlConnection(serverAdminConn))
        {
            await srv.OpenAsync();
            await using var cmd = srv.CreateCommand();
            cmd.CommandText = $"CREATE DATABASE \"{freshDbName}\";";
            await cmd.ExecuteNonQueryAsync();
        }

        try
        {
            var freshAdminConn = new NpgsqlConnectionStringBuilder(_adminConnStr) { Database = freshDbName }.ConnectionString;
            var freshMigratorConn = new NpgsqlConnectionStringBuilder(freshAdminConn) { Username = "cc_migrator", Password = _migratorPassword }.ConnectionString;

            await using (var conn = new NpgsqlConnection(freshAdminConn))
            {
                await conn.OpenAsync();
                await using var ext = conn.CreateCommand();
                ext.CommandText = "CREATE EXTENSION IF NOT EXISTS citext SCHEMA public;";
                await ext.ExecuteNonQueryAsync();
            }

            await using (var preCtx = new PlatformDbContext(CreateAdminOptions(freshAdminConn), new DummyTenantContext()))
            {
                await preCtx.GetService<IMigrator>().MigrateAsync("20261201100000_AddProcurementPermissions");
            }

            // Seed an ORPHANED audit row whose tenant_id does NOT exist in platform.tenants
            var orphanTenantId = Guid.NewGuid();
            await using (var conn = new NpgsqlConnection(freshAdminConn))
            {
                await conn.OpenAsync();
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = """
                    INSERT INTO platform.audit_log (id, tenant_id, at, entity_type, entity_id, action)
                    VALUES (@id, @orphanTenant, now(), 'orphan_entity', @id, 'create');

                    GRANT USAGE, CREATE ON SCHEMA platform TO cc_migrator;
                    GRANT SELECT ON TABLE platform.tenants TO cc_migrator;
                    GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE platform.__ef_migrations_history TO cc_migrator;
                    -- The migrations applied below this point seed the RBAC catalog, so the least-privilege
                    -- migration role needs write access to those tables exactly as it has in production.
                    GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE platform.roles TO cc_migrator;
                    GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE platform.permissions TO cc_migrator;
                    GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE platform.role_permissions TO cc_migrator;
                    GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE platform.user_roles TO cc_migrator;
                    ALTER TABLE platform.audit_log OWNER TO cc_migrator;
                    ALTER FUNCTION platform.guard_audit_log() OWNER TO cc_migrator;
                    """;
                cmd.Parameters.AddWithValue("id", Guid.CreateVersion7());
                cmd.Parameters.AddWithValue("orphanTenant", orphanTenantId);
                await cmd.ExecuteNonQueryAsync();
            }

            // Apply Migration 1 Expand as cc_migrator
            await using (var expCtx = new PlatformDbContext(CreateAdminOptions(freshMigratorConn), new DummyTenantContext()))
            {
                await expCtx.GetService<IMigrator>().MigrateAsync("20261202010000_AddAuditLogHashChainColumns");
            }

            // Migration 2 Contract MUST fail closed on the orphaned audit_log row under FORCE RLS
            await using (var contractCtx = new PlatformDbContext(CreateAdminOptions(freshMigratorConn), new DummyTenantContext()))
            {
                var ex = await Assert.ThrowsAsync<PostgresException>(
                    () => contractCtx.GetService<IMigrator>().MigrateAsync("20261202020000_EnforceAuditLogHashChainConstraints"));
                Assert.Contains("orphaned", ex.MessageText, StringComparison.OrdinalIgnoreCase);
            }
        }
        finally
        {
            try
            {
                await using var srv = new NpgsqlConnection(serverAdminConn);
                await srv.OpenAsync();
                await using var drop = srv.CreateCommand();
                drop.CommandText = $"""
                    SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE datname = '{freshDbName}' AND pid <> pg_backend_pid();
                    DROP DATABASE IF EXISTS "{freshDbName}";
                    """;
                await drop.ExecuteNonQueryAsync();
            }
            catch
            {
            }
        }
    }

    [Fact]
    public async Task TransactionLifecycle_RollbackFailureViaTerminatedBackend_PreservesPrimaryExceptionAndMarksOutcomeUnknown()
    {
        var tenantId = TenantId.New();
        var tenantCtx = new DummyTenantContext(tenantId);
        var primaryError = new InvalidOperationException("Primary audit write failure before backend drop");
        var auditInterceptor = new AuditLogSaveChangesInterceptor(
            new FailingAuditTrailWriter(primaryError),
            tenantCtx,
            new StubUserContext(Guid.NewGuid()));

        await using (var adminConn = new NpgsqlConnection(_adminConnStr))
        {
            await adminConn.OpenAsync();
            await using var ddl = adminConn.CreateCommand();
            ddl.CommandText = """
                CREATE TABLE IF NOT EXISTS platform.test_audited_items (
                    id uuid PRIMARY KEY,
                    tenant_id uuid NOT NULL,
                    name text NOT NULL
                );
                GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE platform.test_audited_items TO app;
                """;
            await ddl.ExecuteNonQueryAsync();
        }

        var options = new DbContextOptionsBuilder<AuditedPgDbContext>()
            .UseNpgsql(_appConnStr)
            .AddInterceptors(
                auditInterceptor,
                new ContextStateCommandInterceptor(),
                new SingleContextTransactionGuardInterceptor(),
                new TenantTransactionInterceptor(tenantCtx))
            .Options;

        await using var db = new AuditedPgDbContext(options, tenantCtx);
        var state = ContextTransactionState.For(db);

        var caught = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
        {
            var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
            Exception? primary = null;
            try
            {
                db.Items.Add(new TestAuditedItem { Id = Guid.NewGuid(), TenantId = tenantId, Name = "DropBackend" });
                await db.SaveChangesAsync();
            }
            catch (Exception ex)
            {
                primary = ex;
                // Terminate the PostgreSQL backend so RollbackAsync fails with a real provider error
                var pid = ((NpgsqlConnection)db.Database.GetDbConnection()).ProcessID;
                await using (var killer = new NpgsqlConnection(_adminConnStr))
                {
                    await killer.OpenAsync();
                    await using var killCmd = killer.CreateCommand();
                    killCmd.CommandText = "SELECT pg_terminate_backend(@pid);";
                    killCmd.Parameters.AddWithValue("pid", pid);
                    await killCmd.ExecuteScalarAsync();
                }

                try
                {
                    await tx.RollbackAsync(CancellationToken.None);
                }
                catch
                {
                    // Cleanup rollback failure must NOT mask primary exception
                }

                throw;
            }
            finally
            {
                try
                {
                    await tx.DisposeAsync();
                }
                catch when (primary is not null)
                {
                }
            }
        });

        Assert.Same(primaryError, caught);
        Assert.Equal(TransactionOutcome.OutcomeUnknown, state.Outcome);
        Assert.True(state.IsTerminal);
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.Items.CountAsync());
    }

    [Fact]
    public async Task PlatformDbContextFactory_AppliesAllPlatformMigrationsSequentially_IncludingBothPlt109Migrations()
    {
        var freshDbName = $"bonyan_factory_mig_{Guid.NewGuid():N}";
        var serverAdminConn = new NpgsqlConnectionStringBuilder(_adminConnStr) { Database = "postgres" }.ConnectionString;
        await using (var srv = new NpgsqlConnection(serverAdminConn))
        {
            await srv.OpenAsync();
            await using var cmd = srv.CreateCommand();
            cmd.CommandText = $"CREATE DATABASE \"{freshDbName}\";";
            await cmd.ExecuteNonQueryAsync();
        }

        try
        {
            var freshAdminConn = new NpgsqlConnectionStringBuilder(_adminConnStr) { Database = freshDbName }.ConnectionString;
            await using (var conn = new NpgsqlConnection(freshAdminConn))
            {
                await conn.OpenAsync();
                await using var ext = conn.CreateCommand();
                ext.CommandText = "CREATE EXTENSION IF NOT EXISTS citext SCHEMA public;";
                await ext.ExecuteNonQueryAsync();
            }

            var factory = new PlatformDbContextFactory();
            await using var migrationCtx = factory.CreateDbContext([]);
            migrationCtx.Database.SetConnectionString(freshAdminConn);

            // Must apply all Platform migrations sequentially without hitting SingleContextTransactionGuardInterceptor
            await migrationCtx.Database.MigrateAsync();

            var applied = (await migrationCtx.Database.GetAppliedMigrationsAsync()).ToList();
            Assert.Contains("20261202010000_AddAuditLogHashChainColumns", applied);
            Assert.Contains("20261202020000_EnforceAuditLogHashChainConstraints", applied);
            Assert.Contains("20261202030000_GrantOutboxDispatcherPrivileges", applied);
        }
        finally
        {
            try
            {
                await using var srv = new NpgsqlConnection(serverAdminConn);
                await srv.OpenAsync();
                await using var drop = srv.CreateCommand();
                drop.CommandText = $"""
                    SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE datname = '{freshDbName}' AND pid <> pg_backend_pid();
                    DROP DATABASE IF EXISTS "{freshDbName}";
                    """;
                await drop.ExecuteNonQueryAsync();
            }
            catch
            {
            }
        }
    }

    [Fact]
    public async Task OutboxDispatcherRole_UpgradeAndFreshInit_GrantsLeastPrivilegeAndPreservesForceRls()
    {
        var freshDbName = $"bonyan_disp_{Guid.NewGuid():N}";
        var serverAdminConn = new NpgsqlConnectionStringBuilder(_adminConnStr) { Database = "postgres" }.ConnectionString;
        var dispPw = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));

        await using (var srv = new NpgsqlConnection(serverAdminConn))
        {
            await srv.OpenAsync();
            await using (var roleCmd = srv.CreateCommand())
            {
                roleCmd.CommandText = $"""
                    DO $$
                    BEGIN
                        IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'cc_outbox_dispatcher') THEN
                            CREATE ROLE cc_outbox_dispatcher LOGIN NOSUPERUSER NOBYPASSRLS NOCREATEDB NOCREATEROLE PASSWORD '{dispPw}';
                        ELSE
                            ALTER ROLE cc_outbox_dispatcher WITH LOGIN NOSUPERUSER NOBYPASSRLS PASSWORD '{dispPw}';
                        END IF;
                    END $$;
                    """;
                await roleCmd.ExecuteNonQueryAsync();
            }

            await using (var dbCmd = srv.CreateCommand())
            {
                dbCmd.CommandText = $"CREATE DATABASE \"{freshDbName}\";";
                await dbCmd.ExecuteNonQueryAsync();
            }
        }

        try
        {
            var freshAdminConn = new NpgsqlConnectionStringBuilder(_adminConnStr) { Database = freshDbName }.ConnectionString;
            var freshDispConn = new NpgsqlConnectionStringBuilder(freshAdminConn) { Username = "cc_outbox_dispatcher", Password = dispPw }.ConnectionString;
            var freshAppConn = new NpgsqlConnectionStringBuilder(freshAdminConn) { Username = "app", Password = _appPassword }.ConnectionString;

            await using (var conn = new NpgsqlConnection(freshAdminConn))
            {
                await conn.OpenAsync();
                await using var ext = conn.CreateCommand();
                ext.CommandText = "CREATE EXTENSION IF NOT EXISTS citext SCHEMA public;";
                await ext.ExecuteNonQueryAsync();
            }

            // 1. Migrate up to 20261202020000 (simulating an already-initialized DB before the upgrade migration)
            await using (var preCtx = new PlatformDbContext(CreateAdminOptions(freshAdminConn), new DummyTenantContext()))
            {
                await preCtx.GetService<IMigrator>().MigrateAsync("20261202020000_EnforceAuditLogHashChainConstraints");
            }

            // 2. Apply upgrade migration 20261202030000_GrantOutboxDispatcherPrivileges via PlatformDbContextFactory
            var factory = new PlatformDbContextFactory();
            await using (var migCtx = factory.CreateDbContext([]))
            {
                migCtx.Database.SetConnectionString(freshAdminConn);
                await migCtx.Database.MigrateAsync();
            }

            // 3. Verify least-privilege grants, FORCE RLS, and policies
            await using (var adminConn = new NpgsqlConnection(freshAdminConn))
            {
                await adminConn.OpenAsync();
                await using var checkCmd = adminConn.CreateCommand();
                checkCmd.CommandText = """
                    SELECT
                        has_schema_privilege('cc_outbox_dispatcher', 'platform', 'USAGE'),
                        has_schema_privilege('cc_outbox_dispatcher', 'platform', 'CREATE'),
                        has_table_privilege('cc_outbox_dispatcher', 'platform.outbox', 'SELECT'),
                        has_table_privilege('cc_outbox_dispatcher', 'platform.outbox', 'UPDATE'),
                        has_table_privilege('cc_outbox_dispatcher', 'platform.outbox', 'DELETE'),
                        has_table_privilege('cc_outbox_dispatcher', 'platform.outbox_dead', 'INSERT'),
                        has_table_privilege('cc_outbox_dispatcher', 'platform.tenants', 'SELECT'),
                        has_table_privilege('cc_outbox_dispatcher', 'platform.audit_log', 'SELECT'),
                        (SELECT c.relrowsecurity AND c.relforcerowsecurity
                           FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
                          WHERE n.nspname = 'platform' AND c.relname = 'outbox'),
                        (SELECT COUNT(*) FROM pg_policies
                          WHERE schemaname = 'platform' AND tablename = 'outbox'
                            AND policyname IN ('tenant_isolation', 'outbox_dispatcher_claim')),
                        (SELECT NOT rolsuper AND NOT rolbypassrls FROM pg_roles WHERE rolname = 'cc_outbox_dispatcher');
                    """;
                await using var r = await checkCmd.ExecuteReaderAsync();
                Assert.True(await r.ReadAsync());
                Assert.True(r.GetBoolean(0));   // USAGE on platform
                Assert.False(r.GetBoolean(1));  // NO CREATE on platform
                Assert.True(r.GetBoolean(2));   // SELECT on outbox
                Assert.True(r.GetBoolean(3));   // UPDATE on outbox
                Assert.False(r.GetBoolean(4));  // NO DELETE on outbox
                Assert.True(r.GetBoolean(5));   // INSERT on outbox_dead
                Assert.False(r.GetBoolean(6));  // NO SELECT on tenants
                Assert.False(r.GetBoolean(7));  // NO SELECT on audit_log
                Assert.True(r.GetBoolean(8));   // ENABLE + FORCE RLS on outbox
                Assert.Equal(2L, r.GetInt64(9)); // both policies present
                Assert.True(r.GetBoolean(10));  // NOSUPERUSER NOBYPASSRLS
            }

            // 4. Seed outbox rows for 2 distinct tenants + grant app USAGE/SELECT to verify tenant_isolation still holds
            var tenantA = Guid.NewGuid();
            var tenantB = Guid.NewGuid();
            var rowA = Guid.NewGuid();
            var rowB = Guid.NewGuid();
            await using (var adminConn = new NpgsqlConnection(freshAdminConn))
            {
                await adminConn.OpenAsync();
                await using var seed = adminConn.CreateCommand();
                seed.CommandText = """
                    GRANT USAGE ON SCHEMA platform TO app;
                    GRANT SELECT ON TABLE platform.outbox TO app;
                    INSERT INTO platform.outbox (id, tenant_id, aggregate_type, aggregate_id, aggregate_version, type, payload, occurred_at)
                    VALUES (@ra, @ta, 'Agg', @ra, 1, 'Evt', '{}', now()),
                           (@rb, @tb, 'Agg', @rb, 1, 'Evt', '{}', now());
                    """;
                seed.Parameters.AddWithValue("ra", rowA);
                seed.Parameters.AddWithValue("ta", tenantA);
                seed.Parameters.AddWithValue("rb", rowB);
                seed.Parameters.AddWithValue("tb", tenantB);
                await seed.ExecuteNonQueryAsync();
            }

            // 5. cc_outbox_dispatcher can read & update across tenants WITHOUT app.tenant_id, and CANNOT read tenants/audit_log
            await using (var dispConn = new NpgsqlConnection(freshDispConn))
            {
                await dispConn.OpenAsync();
                await using (var claim = dispConn.CreateCommand())
                {
                    claim.CommandText = "UPDATE platform.outbox SET locked_by = 'worker-1' WHERE id IN (@ra, @rb);";
                    claim.Parameters.AddWithValue("ra", rowA);
                    claim.Parameters.AddWithValue("rb", rowB);
                    Assert.Equal(2, await claim.ExecuteNonQueryAsync());
                }

                await using (var tenantsCmd = dispConn.CreateCommand())
                {
                    tenantsCmd.CommandText = "SELECT COUNT(*) FROM platform.tenants;";
                    var ex = await Assert.ThrowsAsync<PostgresException>(() => tenantsCmd.ExecuteScalarAsync());
                    Assert.Equal("42501", ex.SqlState);
                }

                await using (var auditCmd = dispConn.CreateCommand())
                {
                    auditCmd.CommandText = "SELECT COUNT(*) FROM platform.audit_log;";
                    var ex = await Assert.ThrowsAsync<PostgresException>(() => auditCmd.ExecuteScalarAsync());
                    Assert.Equal("42501", ex.SqlState);
                }
            }

            // 6. app role remains strictly tenant-isolated on platform.outbox
            await using (var appConn = new NpgsqlConnection(freshAppConn))
            {
                await appConn.OpenAsync();
                await using var tx = await appConn.BeginTransactionAsync(IsolationLevel.ReadCommitted);
                await SetLocalTenantAsync(appConn, tx, tenantA);
                await using var sel = appConn.CreateCommand();
                sel.Transaction = tx;
                sel.CommandText = "SELECT COUNT(*) FROM platform.outbox;";
                Assert.Equal(1L, Convert.ToInt64(await sel.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture));
                await tx.RollbackAsync();
            }
        }
        finally
        {
            try
            {
                await using var srv = new NpgsqlConnection(serverAdminConn);
                await srv.OpenAsync();
                await using var drop = srv.CreateCommand();
                drop.CommandText = $"""
                    SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE datname = '{freshDbName}' AND pid <> pg_backend_pid();
                    DROP DATABASE IF EXISTS "{freshDbName}";
                    """;
                await drop.ExecuteNonQueryAsync();
            }
            catch
            {
            }
        }
    }

    private static async Task ProvisionRolesAsync(string adminConnStr, string appPw, string migPw)
    {
        await using var conn = new NpgsqlConnection(adminConnStr);
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = $"""
            CREATE EXTENSION IF NOT EXISTS citext SCHEMA public;
            DO $$
            BEGIN
                IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'app') THEN
                    CREATE ROLE app LOGIN NOSUPERUSER NOBYPASSRLS NOCREATEDB NOCREATEROLE NOINHERIT PASSWORD '{appPw}';
                ELSE
                    ALTER ROLE app WITH LOGIN NOSUPERUSER NOBYPASSRLS PASSWORD '{appPw}';
                END IF;
                IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'cc_migrator') THEN
                    CREATE ROLE cc_migrator LOGIN NOSUPERUSER NOBYPASSRLS NOCREATEDB NOCREATEROLE NOINHERIT PASSWORD '{migPw}';
                ELSE
                    ALTER ROLE cc_migrator WITH LOGIN NOSUPERUSER NOBYPASSRLS PASSWORD '{migPw}';
                END IF;
            END $$;
            """;
        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task GrantRuntimeAndMigratorPrivilegesAsync(string adminConnStr)
    {
        await using var conn = new NpgsqlConnection(adminConnStr);
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            GRANT USAGE, CREATE ON SCHEMA platform TO cc_migrator;
            GRANT SELECT ON TABLE platform.tenants TO cc_migrator;
            GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE platform.roles TO cc_migrator;
            GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE platform.permissions TO cc_migrator;
            GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE platform.role_permissions TO cc_migrator;
            GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE platform.user_roles TO cc_migrator;
            GRANT USAGE ON SCHEMA platform TO app;
            GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA platform TO app;
            REVOKE UPDATE, DELETE, TRUNCATE ON TABLE platform.audit_log FROM app;
            REVOKE ALL ON TABLE platform.audit_log FROM PUBLIC;
            GRANT SELECT, INSERT ON TABLE platform.audit_log TO app;
            ALTER TABLE platform.audit_log OWNER TO cc_migrator;
            """;
        await cmd.ExecuteNonQueryAsync();
    }

    private async Task SeedTenantAndUserAsync(TenantId tenantId, Guid userId, string email, string passwordHash, bool suspended)
    {
        var tc = new DummyTenantContext(tenantId);
        await using var ctx = new PlatformDbContext(CreateAppOptions(tc), tc);
        await using var tx = await ctx.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        ctx.Tenants.Add(Tenant.Create(tenantId.Value, "u" + Guid.NewGuid().ToString("N")[..14], "شركة", "Co", "starter"));
        var user = User.Create(userId, tenantId, email, "مستخدم", "User");
        user.SetPassword(passwordHash, DateTimeOffset.UtcNow);
        ctx.Users.Add(user);
        await ctx.SaveChangesAsync();
        if (suspended)
        {
            await ctx.Database.ExecuteSqlInterpolatedAsync($"UPDATE platform.tenants SET status = 'suspended' WHERE id = {tenantId.Value}");
        }

        await tx.CommitAsync();
    }

    private async Task DeleteAuditRowAsSuperuserAsync(Guid tenantId, long chainSeq)
    {
        await using var adminConn = new NpgsqlConnection(_adminConnStr);
        await adminConn.OpenAsync();
        await using var cmd = adminConn.CreateCommand();
        cmd.CommandText = """
            ALTER TABLE platform.audit_log DISABLE TRIGGER trg_audit_log_append_only;
            DELETE FROM platform.audit_log WHERE tenant_id = @t AND chain_seq = @s;
            ALTER TABLE platform.audit_log ENABLE TRIGGER trg_audit_log_append_only;
            """;
        cmd.Parameters.AddWithValue("t", tenantId);
        cmd.Parameters.AddWithValue("s", chainSeq);
        await cmd.ExecuteNonQueryAsync();
    }

    private static DbContextOptions<PlatformDbContext> CreateAdminOptions(string connStr) =>
        new DbContextOptionsBuilder<PlatformDbContext>()
            .UseNpgsql(connStr, n => n.MigrationsHistoryTable("__ef_migrations_history", PlatformDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .Options;

    private DbContextOptions<PlatformDbContext> CreateAppOptions(ITenantContext? tenantContext = null)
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

    private static IOptions<IdentityOptions> CreateIdentityOptions() =>
        Options.Create(new IdentityOptions
        {
            Argon2MemoryCostKiB = 1024,
            Argon2TimeCost = 1,
            Argon2Parallelism = 1,
            JwtSigningKey = "ASecretKeyThatIsAtLeast32BytesLongForTestingPurposes!"
        });

    private static async Task SetLocalTenantAsync(NpgsqlConnection conn, NpgsqlTransaction tx, Guid tenantId)
    {
        await using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "SELECT set_config('app.tenant_id', @t, true);";
        cmd.Parameters.AddWithValue("t", tenantId.ToString("D"));
        await cmd.ExecuteNonQueryAsync();
    }

    private sealed class TestAuditedItem : ITenantScopedEntity, IAuditLoggedEntity
    {
        public Guid Id { get; set; }
        public TenantId TenantId { get; set; }
        public string Name { get; set; } = string.Empty;
        public string AuditEntityType => "test_audited_item";
        public Guid? AuditEntityId => Id;
        public Guid? AuditProjectId => null;
        public string AuditModuleCode => "platform";
    }

    private sealed class AuditedPgDbContext(
        DbContextOptions<AuditedPgDbContext> options,
        ITenantContext tenantContext) : ModuleDbContext(options, "platform", tenantContext)
    {
        public DbSet<TestAuditedItem> Items => Set<TestAuditedItem>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<TestAuditedItem>(e =>
            {
                e.ToTable("test_audited_items", "platform");
                e.HasKey(x => x.Id);
                e.Property(x => x.Id).HasColumnName("id");
                e.Property(x => x.TenantId).HasColumnName("tenant_id");
                e.Property(x => x.Name).HasColumnName("name");
            });
            base.OnModelCreating(modelBuilder);
        }
    }

    private sealed class FailingAuditTrailWriter(Exception ex) : IAuditTrailWriter
    {
        public Task WriteAsync(System.Data.Common.DbConnection connection, System.Data.Common.DbTransaction transaction, AuditTrailRecord record, CancellationToken cancellationToken = default)
            => Task.FromException(ex);
    }

    private sealed class StubUserContext(Guid userId) : IUserContext
    {
        public bool IsAuthenticated => true;
        public Guid? UserId => userId;
    }

    private sealed class StubTenantSetter(TenantId initial) : ITenantSetter
    {
        private TenantId _current = initial;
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

    private sealed class DummyTenantContext(TenantId? tenantId = null) : ITenantContext
    {
        public bool HasTenant => tenantId.HasValue;
        public TenantId Current => tenantId ?? TenantId.New();
    }

    private sealed class ThrowingTenantContext : ITenantContext
    {
        public bool HasTenant => true;
        public TenantId Current => throw new InvalidOperationException("Simulated TransactionStarted tenant failure");
    }

    private sealed class CapturingLogger<T> : ILogger<T>
    {
        public ConcurrentQueue<(LogLevel Level, string Message)> Entries { get; } = new();
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => Entries.Enqueue((logLevel, formatter(state, exception)));
    }
}

