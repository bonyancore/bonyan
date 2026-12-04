using System.Security.Claims;
using System.Text.Json;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Modules;
using Construction.Platform.Contracts;
using Construction.Platform.Contracts.Entitlements;
using Construction.Platform.Core.Domain.Entitlements;
using Construction.Platform.Core.Domain.Tenancy;
using Construction.Platform.Infrastructure.Entitlements;
using Construction.Platform.Infrastructure.Middleware;
using Construction.Platform.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Construction.Platform.Domain.Tests.Entitlements;

public sealed class EntitlementDomainAndContractsTests
{
    private sealed class FixedClock(DateTimeOffset utcNow) : IClock
    {
        public DateTimeOffset UtcNow { get; set; } = utcNow;
    }

    [Fact]
    public void EvaluateEffectiveStatus_MatchesAuthoritativeStateTable()
    {
        var tenantId = TenantId.New();
        var today = new DateOnly(2026, 12, 4);
        var nowUtc = new DateTimeOffset(2026, 12, 4, 10, 0, 0, TimeSpan.Zero);

        // 1. Foundation module is always Active even with null row (BR-CTL-01)
        Assert.Equal(
            EffectiveEntitlementStatus.Active,
            TenantModuleEntitlement.EvaluateEffectiveStatus(isFoundation: true, entitlement: null, today));

        // 2. Missing row for non-foundation -> NotEnabled (fail closed)
        Assert.Equal(
            EffectiveEntitlementStatus.NotEnabled,
            TenantModuleEntitlement.EvaluateEffectiveStatus(isFoundation: false, entitlement: null, today));

        // 3. Future starts_on (active or trial) -> NotEnabled
        var futureActive = TenantModuleEntitlement.Create(
            Ids.New(), tenantId, "procurement", EntitlementSource.Plan, "starter",
            EntitlementStatus.Active, today.AddDays(1), null, nowUtc);
        Assert.Equal(EffectiveEntitlementStatus.NotEnabled, futureActive.GetEffectiveStatus(today));

        // 4. Active within window (inclusive ends_on == today) -> Active
        var activeOnLastDay = TenantModuleEntitlement.Create(
            Ids.New(), tenantId, "procurement", EntitlementSource.Plan, "starter",
            EntitlementStatus.Active, today.AddDays(-10), today, nowUtc);
        Assert.Equal(EffectiveEntitlementStatus.Active, activeOnLastDay.GetEffectiveStatus(today));

        // 5. Trial within window -> Trial
        var activeTrial = TenantModuleEntitlement.Create(
            Ids.New(), tenantId, "sourcing", EntitlementSource.Trial, null,
            EntitlementStatus.Trial, today.AddDays(-5), today.AddDays(25), nowUtc);
        Assert.Equal(EffectiveEntitlementStatus.Trial, activeTrial.GetEffectiveStatus(today));

        // 6. Expired Active (ends_on < today) -> ReadOnly (Spec 17 §5.1)
        var expiredActive = TenantModuleEntitlement.Create(
            Ids.New(), tenantId, "procurement", EntitlementSource.Plan, "starter",
            EntitlementStatus.Active, today.AddDays(-30), today.AddDays(-1), nowUtc);
        Assert.Equal(EffectiveEntitlementStatus.ReadOnly, expiredActive.GetEffectiveStatus(today));

        // 7. Expired Trial (ends_on < today) -> ReadOnly (Spec 17 §5.1)
        var expiredTrial = TenantModuleEntitlement.Create(
            Ids.New(), tenantId, "sourcing", EntitlementSource.Trial, null,
            EntitlementStatus.Trial, today.AddDays(-30), today.AddDays(-1), nowUtc);
        Assert.Equal(EffectiveEntitlementStatus.ReadOnly, expiredTrial.GetEffectiveStatus(today));

        // 8. Explicit ReadOnly -> ReadOnly
        var explicitReadOnly = TenantModuleEntitlement.Create(
            Ids.New(), tenantId, "cash", EntitlementSource.Addon, null,
            EntitlementStatus.ReadOnly, today.AddDays(-30), null, nowUtc);
        Assert.Equal(EffectiveEntitlementStatus.ReadOnly, explicitReadOnly.GetEffectiveStatus(today));

        // 9. Explicit Suspended -> Suspended
        var explicitSuspended = TenantModuleEntitlement.Create(
            Ids.New(), tenantId, "cash", EntitlementSource.Addon, null,
            EntitlementStatus.Suspended, today.AddDays(-30), null, nowUtc);
        Assert.Equal(EffectiveEntitlementStatus.Suspended, explicitSuspended.GetEffectiveStatus(today));
    }

    [Fact]
    public void TenantBusinessDate_ExpiryFlipsAtCairoMidnight_NotUtcMidnight()
    {
        // 2026-12-03 22:30 UTC == 2026-12-04 00:30 Africa/Cairo (UTC+2)
        var clock = new FixedClock(new DateTimeOffset(2026, 12, 3, 22, 30, 0, TimeSpan.Zero));
        var cairoToday = TenantBusinessDate.Today(clock, "Africa/Cairo");
        Assert.Equal(new DateOnly(2026, 12, 4), cairoToday);

        var trialEndingDec3 = TenantModuleEntitlement.Create(
            Ids.New(), TenantId.New(), "sourcing", EntitlementSource.Trial, null,
            EntitlementStatus.Trial, new DateOnly(2026, 11, 4), new DateOnly(2026, 12, 3), clock.UtcNow);

        // Under UTC date (Dec 3) it would still look active, but under Cairo date (Dec 4) it has lapsed to ReadOnly!
        Assert.Equal(EffectiveEntitlementStatus.ReadOnly, trialEndingDec3.GetEffectiveStatus(cairoToday));
    }

    [Fact]
    public void FoundationModules_CannotBeSoldDisabledOrSuspended_BrCtl01()
    {
        // Cannot create sellable foundation module
        var sellEx = Assert.Throws<DomainRuleViolation>(() =>
            ModuleCatalogItem.Create("platform", "foundation", "المنصة", "Platform", ModuleKind.Foundation, [], [], "R1", isSellable: true));
        Assert.Equal(PlatformErrorCodes.FoundationModuleImmutable, sellEx.Code);

        // Cannot create read_only or suspended entitlement for foundation module
        var createEx = Assert.Throws<DomainRuleViolation>(() =>
            TenantModuleEntitlement.Create(
                Ids.New(), TenantId.New(), "core", EntitlementSource.Plan, "starter",
                EntitlementStatus.Suspended, new DateOnly(2026, 1, 1), null, DateTimeOffset.UtcNow));
        Assert.Equal(PlatformErrorCodes.FoundationModuleImmutable, createEx.Code);

        // Cannot transition foundation entitlement to ReadOnly
        var activeCore = TenantModuleEntitlement.Create(
            Ids.New(), TenantId.New(), "core", EntitlementSource.Plan, "starter",
            EntitlementStatus.Active, new DateOnly(2026, 1, 1), null, DateTimeOffset.UtcNow);
        var transEx = Assert.Throws<DomainRuleViolation>(() =>
            activeCore.TransitionTo(EntitlementStatus.ReadOnly, null, "test", DateTimeOffset.UtcNow));
        Assert.Equal(PlatformErrorCodes.FoundationModuleImmutable, transEx.Code);

        // Dependency validator blocks disabling foundation modules
        var disableResult = EntitlementDependencyValidator.ValidateCanDisable(
            "platform", Release1ModuleCatalog.Modules, new HashSet<string>(StringComparer.OrdinalIgnoreCase));
        Assert.True(disableResult.IsFailure);
        Assert.Equal(PlatformErrorCodes.FoundationModuleImmutable, disableResult.Error.Code);
    }

    [Fact]
    public void DependencyValidator_EnforcesHardDependencies_BrCtl02()
    {
        var emptyEnabled = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // sourcing requires procurement -> rejected when procurement is not enabled
        var sourcingWithoutProc = EntitlementDependencyValidator.ValidateCanEnable(
            "sourcing", Release1ModuleCatalog.Modules, emptyEnabled);
        Assert.True(sourcingWithoutProc.IsFailure);
        Assert.Equal(PlatformErrorCodes.DependencyMissing, sourcingWithoutProc.Error.Code);

        // cash requires cost -> rejected when cost is not enabled
        var cashWithoutCost = EntitlementDependencyValidator.ValidateCanEnable(
            "cash", Release1ModuleCatalog.Modules, emptyEnabled);
        Assert.True(cashWithoutCost.IsFailure);
        Assert.Equal(PlatformErrorCodes.DependencyMissing, cashWithoutCost.Error.Code);

        // procurement depends only on foundation core -> allowed even with empty tenant entitlements
        var procEnable = EntitlementDependencyValidator.ValidateCanEnable(
            "procurement", Release1ModuleCatalog.Modules, emptyEnabled);
        Assert.True(procEnable.IsSuccess);

        // sourcing succeeds once procurement is enabled
        var procEnabled = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "procurement" };
        Assert.True(EntitlementDependencyValidator.ValidateCanEnable("sourcing", Release1ModuleCatalog.Modules, procEnabled).IsSuccess);

        // Cannot disable procurement while sourcing is enabled
        var bothEnabled = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "procurement", "sourcing" };
        var disableProcBlocked = EntitlementDependencyValidator.ValidateCanDisable("procurement", Release1ModuleCatalog.Modules, bothEnabled);
        Assert.True(disableProcBlocked.IsFailure);
        Assert.Equal(PlatformErrorCodes.DependencyMissing, disableProcBlocked.Error.Code);

        // Can disable procurement once sourcing is no longer enabled
        Assert.True(EntitlementDependencyValidator.ValidateCanDisable("procurement", Release1ModuleCatalog.Modules, procEnabled).IsSuccess);
    }

    [Fact]
    public void Release1ModuleCatalog_IsInternallyConsistent()
    {
        Assert.Equal(6, Release1ModuleCatalog.Sections.Count);
        Assert.Equal(
            ["foundation", "tender", "site", "supply", "commercial", "learning"],
            Release1ModuleCatalog.Sections.OrderBy(s => s.SortOrder).Select(s => s.Code).ToArray());
        Assert.Equal("Tender and Estimate", Release1ModuleCatalog.Sections.Single(s => s.Code == "tender").NameEn);
        Assert.Equal("Control and Learning", Release1ModuleCatalog.Sections.Single(s => s.Code == "learning").NameEn);

        Assert.Equal(10, Release1ModuleCatalog.Modules.Count);

        var sectionCodes = Release1ModuleCatalog.Sections.Select(s => s.Code).ToHashSet(StringComparer.Ordinal);
        var moduleCodes = Release1ModuleCatalog.Modules.Select(m => m.Code).ToHashSet(StringComparer.Ordinal);

        foreach (var module in Release1ModuleCatalog.Modules)
        {
            Assert.Contains(module.SectionCode, sectionCodes);
            foreach (var dep in module.DependsOn)
            {
                Assert.Contains(dep, moduleCodes);
            }
        }

        // 3 plans * 10 R1 modules = 30 plan defaults
        Assert.Equal(30, Release1ModuleCatalog.PlanDefaults.Count);
        Assert.True(Release1ModuleCatalog.IsFoundationModule("platform"));
        Assert.True(Release1ModuleCatalog.IsFoundationModule("core"));
        Assert.True(Release1ModuleCatalog.IsFoundationModule("reporting_basic"));
        Assert.False(Release1ModuleCatalog.IsFoundationModule("procurement"));
    }

    [Fact]
    public async Task InMemoryEntitlementService_FoundationAlwaysOn_NonFoundationFailsClosed_AndTracksFeatures()
    {
        var tenantId = Ids.New();
        var fake = new InMemoryEntitlementService();

        // Foundation always active
        Assert.Equal(EffectiveEntitlementStatus.Active, await fake.GetModuleStatusAsync(tenantId, "platform"));
        Assert.Equal(EffectiveEntitlementStatus.Active, await fake.GetModuleStatusAsync(tenantId, "core"));
        Assert.True(await fake.IsEnabledAsync(tenantId, "core"));

        // Non-foundation fails closed
        Assert.Equal(EffectiveEntitlementStatus.NotEnabled, await fake.GetModuleStatusAsync(tenantId, "procurement"));
        Assert.False(await fake.IsEnabledAsync(tenantId, "procurement"));

        // Grant procurement with feature
        fake.SetModule(tenantId, "procurement", EffectiveEntitlementStatus.Active, features: ["rfq.compare"]);
        Assert.Equal(EffectiveEntitlementStatus.Active, await fake.GetModuleStatusAsync(tenantId, "procurement"));
        Assert.True(await fake.IsEnabledAsync(tenantId, "procurement"));
        Assert.True(await fake.IsEnabledAsync(tenantId, "procurement", "rfq.compare"));
        Assert.False(await fake.IsEnabledAsync(tenantId, "procurement", "unknown.feature"));

        // ReadOnly returns false for IsEnabledAsync (mutations blocked) while GetModuleStatusAsync reports ReadOnly
        fake.SetModule(tenantId, "cash", EffectiveEntitlementStatus.ReadOnly);
        Assert.Equal(EffectiveEntitlementStatus.ReadOnly, await fake.GetModuleStatusAsync(tenantId, "cash"));
        Assert.False(await fake.IsEnabledAsync(tenantId, "cash"));

        // Snapshot & invalidation
        var snapshot = await fake.GetSnapshotAsync(tenantId);
        Assert.Equal(tenantId, snapshot.TenantId);
        Assert.Contains(snapshot.Modules, m => m.ModuleCode == "procurement" && m.EffectiveStatus == EffectiveEntitlementStatus.Active);
        Assert.Contains(snapshot.Modules, m => m.ModuleCode == "cash" && m.EffectiveStatus == EffectiveEntitlementStatus.ReadOnly);

        fake.InvalidateTenantCache(tenantId);
        Assert.Equal(1, fake.InvalidationCount);
        Assert.Equal("platform.entitlement.changed.v1", EntitlementChangedEvent.EventTypeName);
    }

    [Fact]
    public async Task CheckLimitAsync_WarnsAt80Percent_AndBlocksAt100Percent_BrCtl08()
    {
        var tenantId = Ids.New();
        var fake = new InMemoryEntitlementService();
        fake.SetTenantLimit(tenantId, "active_projects", 10m);

        var below = await fake.CheckLimitAsync(tenantId, "active_projects", 7m);
        Assert.Equal(LimitCheckStatus.Allowed, below.Status);
        Assert.True(below.IsAllowed);
        Assert.False(below.IsWarning);

        var warn = await fake.CheckLimitAsync(tenantId, "active_projects", 8m);
        Assert.Equal(LimitCheckStatus.Warning, warn.Status);
        Assert.True(warn.IsAllowed);
        Assert.True(warn.IsWarning);
        Assert.Equal(80m, warn.UtilizationPercent);

        var exceeded = await fake.CheckLimitAsync(tenantId, "active_projects", 10m);
        Assert.Equal(LimitCheckStatus.Exceeded, exceeded.Status);
        Assert.False(exceeded.IsAllowed);
        Assert.Equal(100m, exceeded.UtilizationPercent);

        var unlimited = await fake.CheckLimitAsync(tenantId, "unconfigured_metric", 999m);
        Assert.Equal(LimitCheckStatus.Allowed, unlimited.Status);
        Assert.Null(unlimited.Limit);
    }

    [Fact]
    public async Task EntitlementGateMiddleware_EnforcesEffectiveStatusAndExportExemptions()
    {
        var tenantId = Ids.New();
        var fake = new InMemoryEntitlementService();
        var services = new ServiceCollection()
            .AddSingleton<IEntitlementService>(fake)
            .BuildServiceProvider();

        async Task<(int StatusCode, string? Code, bool NextCalled)> InvokeAsync(
            string method,
            params object[] metadata)
        {
            var nextCalled = false;
            var middleware = new EntitlementGateMiddleware(_ =>
            {
                nextCalled = true;
                return Task.CompletedTask;
            });

            var context = new DefaultHttpContext
            {
                RequestServices = services
            };
            context.Request.Method = method;
            context.Response.Body = new MemoryStream();
            context.User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim("tid", tenantId.ToString())],
                authenticationType: "Test"));
            context.SetEndpoint(new Microsoft.AspNetCore.Routing.RouteEndpoint(
                _ => Task.CompletedTask,
                Microsoft.AspNetCore.Routing.Patterns.RoutePatternFactory.Parse("/api/v1/test"),
                0,
                new EndpointMetadataCollection(metadata),
                "test"));

            await middleware.InvokeAsync(context);

            string? code = null;
            if (context.Response.Body.Length > 0)
            {
                context.Response.Body.Position = 0;
                using var doc = await JsonDocument.ParseAsync(context.Response.Body);
                if (doc.RootElement.TryGetProperty("code", out var codeProp))
                {
                    code = codeProp.GetString();
                }
            }

            return (context.Response.StatusCode, code, nextCalled);
        }

        // 1. Foundation module always allowed
        var foundation = await InvokeAsync(HttpMethods.Post, new ModuleCodeEndpointMetadata("core"));
        Assert.True(foundation.NextCalled);

        // 2. Missing non-foundation entitlement -> 403 platform.module_not_enabled
        var notEnabled = await InvokeAsync(HttpMethods.Get, new ModuleCodeEndpointMetadata("procurement"));
        Assert.False(notEnabled.NextCalled);
        Assert.Equal(StatusCodes.Status403Forbidden, notEnabled.StatusCode);
        Assert.Equal(PlatformErrorCodes.ModuleNotEnabled, notEnabled.Code);

        // 3. Active / Trial -> GET and POST allowed
        fake.SetModule(tenantId, "procurement", EffectiveEntitlementStatus.Trial);
        Assert.True((await InvokeAsync(HttpMethods.Post, new ModuleCodeEndpointMetadata("procurement"))).NextCalled);

        // 4. ReadOnly -> GET allowed, POST blocked with platform.module_read_only, explicit read-only export POST allowed
        fake.SetModule(tenantId, "procurement", EffectiveEntitlementStatus.ReadOnly);
        Assert.True((await InvokeAsync(HttpMethods.Get, new ModuleCodeEndpointMetadata("procurement"))).NextCalled);

        var roWrite = await InvokeAsync(HttpMethods.Post, new ModuleCodeEndpointMetadata("procurement"));
        Assert.False(roWrite.NextCalled);
        Assert.Equal(StatusCodes.Status403Forbidden, roWrite.StatusCode);
        Assert.Equal(PlatformErrorCodes.ModuleReadOnly, roWrite.Code);

        var roExport = await InvokeAsync(
            HttpMethods.Post,
            new ModuleCodeEndpointMetadata("procurement"),
            new AllowReadOnlyExportEndpointMetadata());
        Assert.True(roExport.NextCalled);

        // 5. Suspended -> GET and POST blocked with platform.module_not_enabled, explicit suspended tenant-export allowed
        fake.SetModule(tenantId, "procurement", EffectiveEntitlementStatus.Suspended);
        var suspGet = await InvokeAsync(HttpMethods.Get, new ModuleCodeEndpointMetadata("procurement"));
        Assert.False(suspGet.NextCalled);
        Assert.Equal(StatusCodes.Status403Forbidden, suspGet.StatusCode);
        Assert.Equal(PlatformErrorCodes.ModuleNotEnabled, suspGet.Code);

        var suspExport = await InvokeAsync(
            HttpMethods.Post,
            new ModuleCodeEndpointMetadata("procurement"),
            new AllowSuspendedTenantExportEndpointMetadata());
        Assert.True(suspExport.NextCalled);

        // 6. Missing ModuleCodeEndpointMetadata on authenticated endpoint -> fail closed
        var missingMeta = await InvokeAsync(HttpMethods.Get);
        Assert.False(missingMeta.NextCalled);
        Assert.Equal(StatusCodes.Status403Forbidden, missingMeta.StatusCode);
        Assert.Equal(PlatformErrorCodes.ModuleNotEnabled, missingMeta.Code);
    }

    [Fact]
    public void PlatformDbContextModelSnapshot_HasNoPendingModelChanges()
    {
        var opts = new DbContextOptionsBuilder<PlatformDbContext>()
            .UseNpgsql("Host=localhost;Database=construction;Username=app;Password=app_dev_pw",
                n => n.MigrationsHistoryTable("__ef_migrations_history", PlatformDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .Options;

        using var db = new PlatformDbContext(opts, new Construction.Persistence.Tenancy.SettableTenantContext());
        var migrationsAssembly = db.GetService<IMigrationsAssembly>();
        var modelDiffer = db.GetService<IMigrationsModelDiffer>();
        var designTimeModel = db.GetService<IDesignTimeModel>().Model;
        var modelRuntimeInitializer = db.GetService<IModelRuntimeInitializer>();

        var snapshotModel = migrationsAssembly.ModelSnapshot?.Model;
        Assert.NotNull(snapshotModel);
        var finalizedSnapshot = modelRuntimeInitializer.Initialize(snapshotModel!);
        var diffs = modelDiffer.GetDifferences(
            finalizedSnapshot.GetRelationalModel(),
            designTimeModel.GetRelationalModel());

        Assert.True(
            diffs.Count == 0,
            $"Pending model changes ({diffs.Count}): {string.Join("; ", diffs.Select(d => d switch { Microsoft.EntityFrameworkCore.Migrations.Operations.DropForeignKeyOperation x => $"DropFK({x.Table}.{x.Name})", Microsoft.EntityFrameworkCore.Migrations.Operations.AddForeignKeyOperation x => $"AddFK({x.Table}.{x.Name})", Microsoft.EntityFrameworkCore.Migrations.Operations.DropPrimaryKeyOperation x => $"DropPK({x.Table}.{x.Name})", Microsoft.EntityFrameworkCore.Migrations.Operations.AddPrimaryKeyOperation x => $"AddPK({x.Table}.{x.Name})", _ => d.GetType().Name }))}");
    }

    [Fact]
    public void ComputeEffectiveLimits_HandlesNumericNullMissingEmptyAndInvalidJson()
    {
        const string planDefaults = """{"max_active_projects": 3, "max_users": 10, "max_storage_gb": 50}""";

        // 1. Numeric override replaces plan default; missing override retains plan default
        var replaced = EntitlementService.ComputeEffectiveLimits(
            planDefaults,
            """{"max_active_projects": 15}""",
            EffectiveEntitlementStatus.Active);
        Assert.Equal(15m, replaced["max_active_projects"]);
        Assert.Equal(10m, replaced["max_users"]);
        Assert.Equal(50m, replaced["max_storage_gb"]);

        // 2. JSON null override removes inherited plan default (Spec 01 §4.15: null = unlimited)
        var unlimited = EntitlementService.ComputeEffectiveLimits(
            planDefaults,
            """{"max_users": null}""",
            EffectiveEntitlementStatus.Active);
        Assert.Equal(3m, unlimited["max_active_projects"]);
        Assert.False(unlimited.ContainsKey("max_users"));
        Assert.Equal(50m, unlimited["max_storage_gb"]);

        // 3. Empty override retains plan default
        var emptyOverride = EntitlementService.ComputeEffectiveLimits(
            planDefaults,
            "{}",
            EffectiveEntitlementStatus.Active);
        Assert.Equal(3, emptyOverride.Count);
        Assert.Equal(10m, emptyOverride["max_users"]);

        // 4. Unsupported non-number/non-null JSON values (string/bool/object) are ignored cleanly
        var unsupportedValues = EntitlementService.ComputeEffectiveLimits(
            planDefaults,
            """{"max_users": "unlimited", "flag": true, "nested": {"a": 1}}""",
            EffectiveEntitlementStatus.Active);
        Assert.Equal(10m, unsupportedValues["max_users"]);
        Assert.False(unsupportedValues.ContainsKey("flag"));
        Assert.False(unsupportedValues.ContainsKey("nested"));

        // 5. Invalid JSON or non-object JSON throws JsonException (causes fail-closed in EntitlementService)
        Assert.ThrowsAny<JsonException>(() => EntitlementService.ComputeEffectiveLimits(
            planDefaults, "{not-valid-json", EffectiveEntitlementStatus.Active));
        Assert.ThrowsAny<JsonException>(() => EntitlementService.ComputeEffectiveLimits(
            planDefaults, "[1, 2, 3]", EffectiveEntitlementStatus.Active));

        // 6. Exact 80% boundary (79.996% does NOT trigger Warning)
        var below80 = InMemoryEntitlementService.EvaluateLimit("max_users", 79.996m, 100m);
        Assert.Equal(LimitCheckStatus.Allowed, below80.Status);
        var exact80 = InMemoryEntitlementService.EvaluateLimit("max_users", 80m, 100m);
        Assert.Equal(LimitCheckStatus.Warning, exact80.Status);
    }

    [Fact]
    public async Task CheckLimitAsync_FailsClosedOnDatabaseFailureAndInvalidInput()
    {
        var opts = new DbContextOptionsBuilder<PlatformDbContext>()
            .UseNpgsql("Host=127.0.0.1;Port=1;Database=unreachable;Username=app;Password=bad;Timeout=1")
            .UseSnakeCaseNamingConvention()
            .Options;

        var tenantCtx = new Construction.Persistence.Tenancy.SettableTenantContext();
        using var cache = new MemoryCache(new MemoryCacheOptions());
        await using var db = new PlatformDbContext(opts, tenantCtx);
        var outbox = new Construction.Persistence.EfOutboxWriter(db, tenantCtx);
        var service = new EntitlementService(
            db,
            cache,
            tenantCtx,
            outbox,
            new FixedClock(new DateTimeOffset(2026, 12, 4, 10, 0, 0, TimeSpan.Zero)),
            NullLogger<EntitlementService>.Instance);

        // Database outage -> must NOT return Allowed (fails closed with Unavailable, IsAllowed == false)
        var dbFail = await service.CheckLimitAsync(Ids.New(), "max_users", 1m);
        Assert.Equal(LimitCheckStatus.Unavailable, dbFail.Status);
        Assert.False(dbFail.IsAllowed);
        Assert.Null(dbFail.Limit);

        // Empty tenantId -> fails closed
        var emptyTenant = await service.CheckLimitAsync(Guid.Empty, "max_users", 1m);
        Assert.Equal(LimitCheckStatus.Unavailable, emptyTenant.Status);
        Assert.False(emptyTenant.IsAllowed);
    }
}
