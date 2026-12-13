using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Persistence;
using Construction.Persistence.Interceptors;
using Construction.Persistence.Tenancy;
using Construction.Platform.Contracts;
using Construction.Platform.Contracts.Entitlements;
using Construction.Platform.Contracts.Operators;
using Construction.Platform.Core.Application.Entitlements;
using Construction.Platform.Core.Application.Operators;
using Construction.Platform.Core.Domain.Entitlements;
using Construction.Platform.Core.Domain.Operators;
using Construction.Platform.Core.Domain.Tenancy;
using Construction.Platform.Infrastructure.Audit;
using Construction.Platform.Infrastructure.Entitlements;
using Construction.Platform.Infrastructure.Identity;
using Construction.Platform.Infrastructure.Operators;
using Construction.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;

namespace Construction.Platform.Domain.Tests.Infrastructure.Operators;

public sealed class LivePostgreSqlOperatorTests : IAsyncLifetime
{
    private const string AppPassword = "app_dev_pw";

    private sealed class MutableClock(DateTimeOffset utcNow) : IClock
    {
        public DateTimeOffset UtcNow { get; set; } = utcNow;
    }

    private sealed class FakeHostEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Development;
        public string ApplicationName { get; set; } = "Tests";
        public string ContentRootPath { get; set; } = ".";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private sealed class StubUsageMeterReader(UsageVerificationResult nextResult) : IUsageMeterReader
    {
        public UsageVerificationResult NextResult { get; set; } = nextResult;

        public Task<UsageVerificationResult> VerifyPlanLimitsAsync(
            Guid tenantId,
            IReadOnlyDictionary<string, decimal> targetLimits,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(NextResult);
    }

    private sealed class FailingEntitlementManagementService : IEntitlementManagementService
    {
        public Task<Result<EntitlementMutationResult>> GrantOrUpdateAsync(
            GrantOrUpdateEntitlementCommand command,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Result.Failure<EntitlementMutationResult>(
                Error.Validation(PlatformErrorCodes.DependencyMissing, "Simulated dependency failure.")));

        public Task<Result<EntitlementMutationResult>> TransitionStatusAsync(
            TransitionEntitlementStatusCommand command,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Result.Failure<EntitlementMutationResult>(
                Error.Validation(PlatformErrorCodes.DependencyMissing, "Simulated dependency failure.")));
    }

    private PostgreSqlContainer? _container;
    private string _adminConnStr = default!;
    private string _appConnStr = default!;

    public async Task InitializeAsync()
    {
        _container = new PostgreSqlBuilder("postgres:17-alpine")
            .WithDatabase("bonyan_plt111_pg")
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
                GRANT CONNECT ON DATABASE bonyan_plt111_pg TO app;
                CREATE SCHEMA IF NOT EXISTS platform;
                GRANT USAGE ON SCHEMA platform TO app;
                """;
            await cmd.ExecuteNonQueryAsync();
            NpgsqlConnection.ClearPool(conn);
        }

        var builder = new NpgsqlConnectionStringBuilder(_adminConnStr)
        {
            Username = "app",
            Password = AppPassword
        };
        _appConnStr = builder.ConnectionString;

        await using var adminDb = CreateAdminDbContext(_adminConnStr, new AsyncLocalTenantContext());
        await adminDb.Database.MigrateAsync();

        await using (var conn = new NpgsqlConnection(_adminConnStr))
        {
            await conn.OpenAsync();
            await using var grantCmd = conn.CreateCommand();
            grantCmd.CommandText = """
                GRANT SELECT, INSERT, UPDATE ON TABLE platform.users, platform.roles, platform.role_permissions, platform.role_limits, platform.user_roles, platform.outbox, platform.audit_log TO app;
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

    private static PlatformDbContext CreateAdminDbContext(string connStr, ITenantContext tenantContext)
    {
        var options = new DbContextOptionsBuilder<PlatformDbContext>()
            .UseNpgsql(connStr, n => n.MigrationsHistoryTable("__ef_migrations_history", PlatformDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .Options;

        return new PlatformDbContext(options, tenantContext);
    }

    private static PlatformDbContext CreateDbContext(string connStr, ITenantContext tenantContext)
    {
        var options = new DbContextOptionsBuilder<PlatformDbContext>()
            .UseNpgsql(connStr, n => n.MigrationsHistoryTable("__ef_migrations_history", PlatformDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .AddInterceptors(
                new TenantSessionInterceptor(tenantContext),
                new TenantTransactionInterceptor(tenantContext))
            .Options;

        return new PlatformDbContext(options, tenantContext);
    }

    [Fact]
    public async Task Migration_And_Snapshot_Have_Zero_Pending_Changes_And_Fk_Restricts_Plan_Deletion()
    {
        var tenantCtx = new AsyncLocalTenantContext();
        await using var db = CreateDbContext(_adminConnStr, tenantCtx);

        Assert.False(db.Database.HasPendingModelChanges());

        var plans = await db.Plans.AsNoTracking().OrderBy(p => p.TierRank).ToListAsync();
        Assert.Equal(["starter", "growth", "enterprise"], plans.Select(p => p.Code).ToArray());

        // Seeded plan_module_defaults remain intact
        var defaultsCount = await db.PlanModuleDefaults.AsNoTracking().CountAsync();
        Assert.True(defaultsCount >= 30);

        // Insert a tenant on 'starter' and verify deleting 'starter' from platform.plans fails (ON DELETE RESTRICT)
        var tenantId = Ids.New();
        db.Tenants.Add(Tenant.Create(tenantId, "fk-check-co", "شركة", "FK Check", "starter"));
        await db.SaveChangesAsync();

        await using var conn = new NpgsqlConnection(_adminConnStr);
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM platform.plans WHERE code = 'starter';";
        var ex = await Assert.ThrowsAsync<PostgresException>(() => cmd.ExecuteNonQueryAsync());
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, ex.SqlState);
    }

    [Fact]
    public async Task Bootstrap_Is_Idempotent_And_Mfa_Flow_Issues_Operator_Jwt_With_Replay_Protection()
    {
        var clock = new MutableClock(new DateTimeOffset(2026, 12, 7, 3, 0, 0, TimeSpan.Zero));
        var tenantCtx = new AsyncLocalTenantContext();
        await using var db = CreateDbContext(_appConnStr, tenantCtx);

        var identityOpts = Options.Create(new IdentityOptions
        {
            JwtSigningKey = IdentityOptions.DevelopmentDefaultSigningKey,
            Argon2MemoryCostKiB = 1024,
            Argon2TimeCost = 1,
            Argon2Parallelism = 1
        });
        var hasher = new Argon2idPasswordHasher(identityOpts);
        var bootstrapOpts = Options.Create(new OperatorBootstrapOptions
        {
            Email = "root.operator@bonyan.example",
            InitialPassword = "StrongPassword123!"
        });

        var bootstrapper = new OperatorBootstrapper(
            db, hasher, clock, bootstrapOpts, NullLogger<OperatorBootstrapper>.Instance);

        Assert.True(await bootstrapper.EnsureInitialSuperAdminAsync());
        Assert.False(await bootstrapper.EnsureInitialSuperAdminAsync()); // Strict no-op

        var totp = new TotpService();
        var mfaOpts = Options.Create(new OperatorMfaOptions());
        var auth = new OperatorAuthService(
            db, hasher, totp, clock, identityOpts, mfaOpts, new FakeHostEnvironment());

        // Cannot login before MFA is enrolled
        var preMfaLogin = await auth.LoginAsync(new OperatorLoginRequest("root.operator@bonyan.example", "StrongPassword123!", "000000"));
        Assert.True(preMfaLogin.IsFailure);
        Assert.Equal(PlatformErrorCodes.OperatorMfaNotEnrolled, preMfaLogin.Error.Code);

        // Enroll + Activate
        var enroll = await auth.EnrollMfaAsync(new OperatorMfaEnrollRequest("root.operator@bonyan.example", "StrongPassword123!"));
        Assert.True(enroll.IsSuccess);

        var op = await db.OperatorUsers.AsNoTracking().FirstAsync(x => x.Email == "root.operator@bonyan.example");
        var secret = TotpService.DecryptSecret(op.MfaSecretEnc!, mfaOpts.Value.ResolveAes256Key(new FakeHostEnvironment()));
        var step1 = clock.UtcNow.ToUnixTimeSeconds() / 30;
        var code1 = TotpService.ComputeTotp(secret, step1);

        var activate = await auth.ActivateMfaAsync(new OperatorMfaActivateRequest("root.operator@bonyan.example", "StrongPassword123!", code1));
        Assert.True(activate.IsSuccess);

        // Replay of activation code is rejected
        var replayLogin = await auth.LoginAsync(new OperatorLoginRequest("root.operator@bonyan.example", "StrongPassword123!", code1));
        Assert.True(replayLogin.IsFailure);
        Assert.Equal(PlatformErrorCodes.OperatorMfaInvalidCode, replayLogin.Error.Code);

        // Advance 30s -> login succeeds
        clock.UtcNow = clock.UtcNow.AddSeconds(30);
        var code2 = TotpService.ComputeTotp(secret, clock.UtcNow.ToUnixTimeSeconds() / 30);
        var login = await auth.LoginAsync(new OperatorLoginRequest("root.operator@bonyan.example", "StrongPassword123!", code2));
        Assert.True(login.IsSuccess);
        Assert.Contains(OperatorPermissionCatalog.CatalogManage, login.Value.Permissions);
    }

    [Fact]
    public async Task Tenant_Provisioning_Recovery_TwoPhase_Downgrade_And_Plan_Propagation_Work_EndToEnd()
    {
        var clock = new MutableClock(new DateTimeOffset(2026, 12, 7, 3, 10, 0, TimeSpan.Zero));
        var tenantCtx = new AsyncLocalTenantContext();
        await using var db = CreateDbContext(_appConnStr, tenantCtx);
        var cache = new MemoryCache(new MemoryCacheOptions());
        // Use the real EfOutboxWriter so we verify outbox rows are actually persisted in PostgreSQL!
        var outbox = new EfOutboxWriter(db, tenantCtx);
        var auditLog = new PostgresAuditLog(clock: clock);
        var entitlementService = new EntitlementService(
            db, cache, tenantCtx, outbox, clock, NullLogger<EntitlementService>.Instance);
        var authContext = new AuthorizationContext(db, cache, tenantCtx, clock, NullLogger<AuthorizationContext>.Instance);
        var roleProvisioner = new TenantRoleProvisioner(
            db, auditLog, authContext, tenantCtx, clock);

        var operatorId = Ids.New();
        var tenantSvc = new OperatorTenantService(
            db, roleProvisioner, entitlementService, entitlementService, tenantCtx, auditLog, clock);
        var catalogSvc = new OperatorCatalogService(
            db, entitlementService, tenantCtx, auditLog, clock);

        // 1. Provision tenant on 'growth'
        var createRes = await tenantSvc.CreateTenantAsync(
            new CreateTenantRequest("alpha-build", "ألفا", "Alpha Build", "growth", "admin@alphabuild.example"),
            operatorId);
        Assert.True(createRes.IsSuccess, createRes.IsFailure ? $"{createRes.Error.Code}: {createRes.Error.Message}" : string.Empty);
        Assert.Equal("active", createRes.Value.Status);
        var tenantId = createRes.Value.TenantId;

        // Duplicate tenant code -> 409 platform.tenant_code_taken
        var dupRes = await tenantSvc.CreateTenantAsync(
            new CreateTenantRequest("alpha-build", "ألفا", "Alpha Build", "growth", "other@alphabuild.example"),
            operatorId);
        Assert.True(dupRes.IsFailure);
        Assert.Equal(PlatformErrorCodes.TenantCodeTaken, dupRes.Error.Code);

        // 2. Stuck provisioning recovery: fails without AdminEmail when no user exists, succeeds when supplied
        var stuckId = Ids.New();
        db.Tenants.Add(Tenant.Create(stuckId, "stuck-co", "عالق", "Stuck Co", "starter", "EGP", "Africa/Cairo", "ar", "EG"));
        await db.SaveChangesAsync();

        var retryMissingEmail = await tenantSvc.RetryProvisioningAsync(stuckId, operatorId);
        Assert.True(retryMissingEmail.IsFailure);
        Assert.Equal(PlatformErrorCodes.ValidationFailed, retryMissingEmail.Error.Code);

        var retryRes = await tenantSvc.RetryProvisioningAsync(
            stuckId,
            operatorId,
            new RetryProvisioningRequest("real.admin@stuck.example"));
        Assert.True(retryRes.IsSuccess);
        Assert.Equal("active", retryRes.Value.Status);
        Assert.Equal("real.admin@stuck.example", retryRes.Value.AdminEmail);

        // 3. Seed a Manual entitlement for 'sourcing' to verify single-plan sync overwrites Manual & suspends excluded modules on downgrade
        var usageStub = new StubUsageMeterReader(UsageVerificationResult.Unavailable());
        var planSvc = new OperatorPlanAndEntitlementService(
            db, entitlementService, usageStub, tenantCtx, outbox, auditLog, clock);

        var manualSeed = await entitlementService.GrantOrUpdateAsync(
            new GrantOrUpdateEntitlementCommand(
                tenantId,
                "sourcing",
                EntitlementSource.Manual,
                "growth",
                EntitlementStatus.Active,
                DateOnly.FromDateTime(clock.UtcNow.UtcDateTime),
                null,
                Reason: "Legacy manual grant"));
        Assert.True(manualSeed.IsSuccess);

        // 4. Two-phase downgrade with Unavailable UsageMeter -> Phase 1 does NOT mutate plan
        var phase1Unavail = await planSvc.ChangeTenantPlanAsync(
            tenantId,
            new ChangeTenantPlanRequest("starter", "Downgrade request"),
            operatorId);
        Assert.True(phase1Unavail.IsSuccess);
        Assert.False(phase1Unavail.Value.Applied);
        Assert.Equal(PlanChangeOutcomeStatus.UsageVerificationUnavailable, phase1Unavail.Value.Status);
        Assert.Equal("growth", (await db.Tenants.AsNoTracking().FirstAsync(t => t.Id == tenantId)).PlanCode);

        // 5. ExceedsUsage -> Phase 1 returns Failure (platform.downgrade_exceeds_usage) and does NOT mutate plan
        usageStub.NextResult = UsageVerificationResult.Exceeds([new UsageViolationDto("projects", 10, 3)]);
        var phase1Exceeds = await planSvc.ChangeTenantPlanAsync(
            tenantId,
            new ChangeTenantPlanRequest("starter", "Downgrade request"),
            operatorId);
        Assert.True(phase1Exceeds.IsFailure);
        Assert.Equal(PlatformErrorCodes.DowngradeExceedsUsage, phase1Exceeds.Error.Code);
        Assert.Equal("growth", (await db.Tenants.AsNoTracking().FirstAsync(t => t.Id == tenantId)).PlanCode);

        // 6. Compatible usage -> Phase 1 returns PendingConfirmation (unapplied), Phase 2 applies downgrade
        usageStub.NextResult = UsageVerificationResult.Compatible();
        var phase1Ok = await planSvc.ChangeTenantPlanAsync(
            tenantId,
            new ChangeTenantPlanRequest("starter", "Verified downgrade"),
            operatorId);
        Assert.True(phase1Ok.IsSuccess);
        Assert.False(phase1Ok.Value.Applied);
        Assert.Equal(PlanChangeOutcomeStatus.PendingConfirmation, phase1Ok.Value.Status);
        Assert.NotNull(phase1Ok.Value.ReviewId);
        Assert.Equal("growth", (await db.Tenants.AsNoTracking().FirstAsync(t => t.Id == tenantId)).PlanCode);

        // Phase 2 confirmation
        var phase2Ok = await planSvc.ConfirmPlanDowngradeAsync(
            tenantId,
            new ConfirmPlanDowngradeRequest(phase1Ok.Value.ReviewId!.Value, "Confirmed by operator"),
            operatorId);
        Assert.True(phase2Ok.IsSuccess);
        Assert.True(phase2Ok.Value.Applied);
        Assert.Equal("starter", (await db.Tenants.AsNoTracking().FirstAsync(t => t.Id == tenantId)).PlanCode);

        // Verify PlanChangedEvent was actually persisted in PostgreSQL platform.outbox
        using (tenantCtx.BeginScope(TenantId.From(tenantId)))
        {
            var persistedOutbox = await db.Outbox
                .AsNoTracking()
                .Where(m => m.TenantId == tenantId && m.Type == PlanChangedEvent.EventTypeName)
                .ToListAsync();
            Assert.NotEmpty(persistedOutbox);
        }

        // Single-plan downgrade sync: 'sourcing' (even though previously Manual) and 'cash' are now Suspended; Foundation stays Active; limits are unlimited
        Assert.Equal(EffectiveEntitlementStatus.Suspended, await entitlementService.GetModuleStatusAsync(tenantId, "sourcing"));
        Assert.Equal(EffectiveEntitlementStatus.Suspended, await entitlementService.GetModuleStatusAsync(tenantId, "cash"));
        Assert.Equal(EffectiveEntitlementStatus.Active, await entitlementService.GetModuleStatusAsync(tenantId, "core"));
        var limitCheck = await entitlementService.CheckLimitAsync(tenantId, "max_projects", 99999);
        Assert.Equal(LimitCheckStatus.Allowed, limitCheck.Status);
        Assert.Null(limitCheck.Limit);

        // 6b. Stale downgrade review: upgrade tenant to enterprise, then Phase 1 growth->starter review becomes stale
        var upgradeRes = await planSvc.ChangeTenantPlanAsync(
            tenantId,
            new ChangeTenantPlanRequest("growth", "Upgrade back to growth"),
            operatorId);
        Assert.True(upgradeRes.IsSuccess);
        Assert.Equal(EffectiveEntitlementStatus.Active, await entitlementService.GetModuleStatusAsync(tenantId, "sourcing"));
        Assert.Equal(EffectiveEntitlementStatus.Active, await entitlementService.GetModuleStatusAsync(tenantId, "cash"));

        var stalePhase1 = await planSvc.ChangeTenantPlanAsync(
            tenantId,
            new ChangeTenantPlanRequest("starter", "Pending downgrade before upgrade"),
            operatorId);
        Assert.True(stalePhase1.IsSuccess);

        await planSvc.ChangeTenantPlanAsync(
            tenantId,
            new ChangeTenantPlanRequest("enterprise", "Concurrent upgrade"),
            operatorId);

        var staleConfirm = await planSvc.ConfirmPlanDowngradeAsync(
            tenantId,
            new ConfirmPlanDowngradeRequest(stalePhase1.Value.ReviewId!.Value, "Should fail as stale"),
            operatorId);
        Assert.True(staleConfirm.IsFailure);
        Assert.Equal(PlatformErrorCodes.DowngradeReviewInvalidState, staleConfirm.Error.Code);
        Assert.Equal("enterprise", (await db.Tenants.AsNoTracking().FirstAsync(t => t.Id == tenantId)).PlanCode);

        // Enterprise includes sourcing and cash with Source=Plan
        Assert.Equal(EffectiveEntitlementStatus.Active, await entitlementService.GetModuleStatusAsync(tenantId, "sourcing"));

        // 7. Create unavailable plan -> excluded from public plans, included in operator plans
        var hiddenPlan = await catalogSvc.CreatePlanAsync(
            new CreatePlanRequest("internal-vip", "داخلي", "Internal VIP", 4, false, [new PlanModuleInput("planning", true)]),
            operatorId);
        Assert.True(hiddenPlan.IsSuccess);

        var publicPlans = await catalogSvc.ListPublicPlansAsync();
        Assert.DoesNotContain(publicPlans, p => p.Code == "internal-vip");
        Assert.Contains(publicPlans, p => p.Code == "starter");

        // 8. Plan propagation: adding 'cash' to 'starter' reaches existing 'starter' subscriber, then removing 'cash' suspends it
        var starterPlan = (await catalogSvc.ListOperatorPlansAsync()).First(p => p.Code == "starter");
        var updatedModules = starterPlan.Modules
            .Select(m => new PlanModuleInput(m.ModuleCode, m.ModuleCode == "cash" || m.Included))
            .ToList();
        var updateRes = await catalogSvc.UpdatePlanAsync(
            "starter",
            new UpdatePlanRequest(starterPlan.NameAr, starterPlan.NameEn, starterPlan.TierRank, true, updatedModules),
            operatorId);
        Assert.True(updateRes.IsSuccess);
        Assert.Equal(EffectiveEntitlementStatus.Active, await entitlementService.GetModuleStatusAsync(stuckId, "cash"));

        var removedCashModules = starterPlan.Modules
            .Select(m => new PlanModuleInput(m.ModuleCode, m.ModuleCode != "cash" && m.Included))
            .ToList();
        var removeRes = await catalogSvc.UpdatePlanAsync(
            "starter",
            new UpdatePlanRequest(starterPlan.NameAr, starterPlan.NameEn, starterPlan.TierRank, true, removedCashModules),
            operatorId);
        Assert.True(removeRes.IsSuccess);
        Assert.Equal(EffectiveEntitlementStatus.Suspended, await entitlementService.GetModuleStatusAsync(stuckId, "cash"));

        // 9. Propagation failure in UpdatePlanAsync propagates failure instead of silently continuing
        var failingCatalogSvc = new OperatorCatalogService(
            db, new FailingEntitlementManagementService(), tenantCtx, auditLog, clock);
        var starterWithSourcing = starterPlan.Modules
            .Select(m => new PlanModuleInput(m.ModuleCode, m.ModuleCode == "sourcing" || m.Included))
            .ToList();
        var failedUpdate = await failingCatalogSvc.UpdatePlanAsync(
            "starter",
            new UpdatePlanRequest(starterPlan.NameAr, starterPlan.NameEn, starterPlan.TierRank, true, starterWithSourcing),
            operatorId);
        Assert.True(failedUpdate.IsFailure);
        Assert.Equal(PlatformErrorCodes.DependencyMissing, failedUpdate.Error.Code);
    }
}
