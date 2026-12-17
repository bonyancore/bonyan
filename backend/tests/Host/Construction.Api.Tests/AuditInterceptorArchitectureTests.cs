extern alias WorkerHost;

using System.Reflection;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Persistence;
using Construction.Persistence.Interceptors;
using Construction.Platform.Contracts.Audit;
using Construction.Platform.Contracts.Jobs;
using Construction.Platform.Core.Application.Audit;
using Construction.Platform.Core.Domain.Tenancy;
using Construction.Platform.Infrastructure;
using Construction.Platform.Infrastructure.Audit;
using Construction.Platform.Infrastructure.Jobs.Runner;
using Construction.Platform.Infrastructure.Persistence;
using Construction.Procurement.Infrastructure.Persistence;
using WorkerHost::Construction.Worker;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace Construction.Api.Tests;

public sealed class AuditInterceptorArchitectureTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public AuditInterceptorArchitectureTests(WebApplicationFactory<Program> factory)
    {
        _factory = factory.WithWebHostBuilder(b => b.UseEnvironment("Development"));
    }

    [Fact]
    public void ApiHost_PlatformAndProcurementDbContexts_RegisterTransactionInterceptorsInExactGuardFirstOrder()
    {
        using var scope = _factory.Services.CreateScope();

        AssertTransactionInterceptorOrder(scope.ServiceProvider.GetRequiredService<PlatformDbContext>());
        AssertTransactionInterceptorOrder(scope.ServiceProvider.GetRequiredService<ProcurementDbContext>());
    }

    private static void AssertTransactionInterceptorOrder(DbContext dbContext)
    {
        var options = dbContext.GetService<IDbContextOptions>();
        var coreExt = options.FindExtension<CoreOptionsExtension>();
        Assert.NotNull(coreExt);
        Assert.NotNull(coreExt.Interceptors);

        var txInterceptors = coreExt.Interceptors
            .OfType<IDbTransactionInterceptor>()
            .Select(i => i.GetType())
            .ToArray();

        Assert.Equal(
            [typeof(SingleContextTransactionGuardInterceptor), typeof(TenantTransactionInterceptor)],
            txInterceptors);

        // Also confirm AuditLogSaveChangesInterceptor and ContextStateCommandInterceptor are registered.
        Assert.Contains(coreExt.Interceptors, i => i is AuditLogSaveChangesInterceptor);
        Assert.Contains(coreExt.Interceptors, i => i is ContextStateCommandInterceptor);
    }

    [Fact]
    public void TransactionInterceptorOverrides_MatchPlt109Invariant()
    {
        var guardType = typeof(SingleContextTransactionGuardInterceptor);
        var tenantType = typeof(TenantTransactionInterceptor);

        string[] requiredGuardOverrides =
        [
            nameof(DbTransactionInterceptor.TransactionStarting),
            nameof(DbTransactionInterceptor.TransactionStartingAsync),
            nameof(DbTransactionInterceptor.TransactionStarted),
            nameof(DbTransactionInterceptor.TransactionStartedAsync),
            nameof(DbTransactionInterceptor.TransactionUsed),
            nameof(DbTransactionInterceptor.TransactionUsedAsync),
            nameof(DbTransactionInterceptor.TransactionCommitting),
            nameof(DbTransactionInterceptor.TransactionCommittingAsync),
            nameof(DbTransactionInterceptor.TransactionCommitted),
            nameof(DbTransactionInterceptor.TransactionCommittedAsync),
            nameof(DbTransactionInterceptor.TransactionRollingBack),
            nameof(DbTransactionInterceptor.TransactionRollingBackAsync),
            nameof(DbTransactionInterceptor.TransactionRolledBack),
            nameof(DbTransactionInterceptor.TransactionRolledBackAsync),
            nameof(DbTransactionInterceptor.TransactionFailed),
            nameof(DbTransactionInterceptor.TransactionFailedAsync)
        ];

        foreach (var methodName in requiredGuardOverrides)
        {
            var method = guardType.GetMethod(methodName, BindingFlags.Public | BindingFlags.Instance);
            Assert.NotNull(method);
            Assert.Equal(guardType, method.DeclaringType);
        }

        // Closed PLT-104 TenantTransactionInterceptor must not override lifecycle commit/rollback/failed hooks.
        string[] forbiddenTenantOverrides =
        [
            nameof(DbTransactionInterceptor.TransactionCommitting),
            nameof(DbTransactionInterceptor.TransactionCommittingAsync),
            nameof(DbTransactionInterceptor.TransactionCommitted),
            nameof(DbTransactionInterceptor.TransactionCommittedAsync),
            nameof(DbTransactionInterceptor.TransactionRollingBack),
            nameof(DbTransactionInterceptor.TransactionRollingBackAsync),
            nameof(DbTransactionInterceptor.TransactionRolledBack),
            nameof(DbTransactionInterceptor.TransactionRolledBackAsync),
            nameof(DbTransactionInterceptor.TransactionFailed),
            nameof(DbTransactionInterceptor.TransactionFailedAsync)
        ];

        foreach (var methodName in forbiddenTenantOverrides)
        {
            var method = tenantType.GetMethod(methodName, BindingFlags.Public | BindingFlags.Instance);
            Assert.NotNull(method);
            Assert.NotEqual(tenantType, method.DeclaringType);
        }
    }

    [Fact]
    public void PlatformWorkerJobs_RegistersAuditChainVerifyJobWithValidNightlyCron()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = "Host=localhost;Database=test;Username=app;Password=test",
                ["Platform:Jobs:Store"] = "InMemory"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(config);
        services.AddPlatformInfrastructure(config);
        services.AddPlatformWorkerJobs(config, allowInMemoryStores: true);

        using var sp = services.BuildServiceProvider();
        var jobs = sp.GetServices<IJob>().ToList();
        var verifyJob = jobs.SingleOrDefault(j => j.JobName == "platform_audit_chain_verify");

        Assert.NotNull(verifyJob);
        Assert.Equal("platform", verifyJob.ModuleCode);
        Assert.Equal("0 3 * * *", verifyJob.Cron);

        // Verify hand-written CronSchedule parses the expression without modifying closed PLT-203 CronSchedule.cs
        var parsed = CronSchedule.Parse(verifyJob.Cron!);
        Assert.NotNull(parsed);
    }

    [Fact]
    public void WorkerHost_AddAppModules_RegistersExactInterceptorOrderOnPlatformAndProcurementDbContexts_AndAuditChainVerifyJob()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = "Host=localhost;Database=worker_test;Username=app;Password=test",
                ["Platform:Jobs:Store"] = "InMemory",
                ["Modules:Platform"] = "true",
                ["Modules:Procurement"] = "true",
                ["Identity:JwtSigningKey"] = "WorkerTestSigningKeyMustBeAtLeast32BytesLong!"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(config);
        services.AddSingleton<Microsoft.Extensions.Hosting.IHostEnvironment>(new StubHostEnvironment("Test"));
        services.AddSingleton<AsyncLocalTenantContext>();
        services.AddSingleton<ITenantContext>(sp => sp.GetRequiredService<AsyncLocalTenantContext>());
        services.AddSingleton<ITenantSetter>(sp => sp.GetRequiredService<AsyncLocalTenantContext>());

        // Boot the ACTUAL Construction.Worker startup registration path
        services.AddAppModules(config, allowInMemoryStores: true);

        using var sp = services.BuildServiceProvider();
        using var scope = sp.CreateScope();

        AssertTransactionInterceptorOrder(scope.ServiceProvider.GetRequiredService<PlatformDbContext>());
        AssertTransactionInterceptorOrder(scope.ServiceProvider.GetRequiredService<ProcurementDbContext>());

        var catalog = sp.GetRequiredService<JobCatalog>();
        var verifyJob = catalog.Jobs.SingleOrDefault(j => j.JobName == "platform_audit_chain_verify");
        Assert.NotNull(verifyJob);
        Assert.Equal("0 3 * * *", verifyJob.Cron);
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IAuditQueryService>());
    }

    [Fact]
    public async Task NightlyAuditVerifyJob_RespectsTenantTimezones_AndDstTransitions()
    {
        var calls = new List<(Guid TenantId, DateTimeOffset? From, DateTimeOffset? To)>();
        var services = new ServiceCollection();
        services.AddScoped<IAuditQueryService>(_ => new RecordingVerifyQueryService(calls));
        await using var sp = services.BuildServiceProvider();

        var clock = new MutableClock(new DateTimeOffset(2026, 1, 15, 23, 59, 0, TimeSpan.Zero)); // 02:59 Asia/Riyadh
        var job = new AuditChainVerifyJob(
            sp.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new AuditOptions()),
            clock,
            NullLogger<AuditChainVerifyJob>.Instance);

        var runStore = new InMemoryJobRunStore();
        var tenantAccessor = new AsyncLocalTenantContext();
        var runner = new JobRunner(runStore, new InMemoryJobLock(), tenantAccessor, new DictionaryTenantJobEnablement(), clock);
        var riyadhTenant = TenantId.New();

        // 1. Asia/Riyadh (UTC+3): 02:59 local -> NOT due
        Assert.Null(await runner.TryRunScheduledAsync(job, riyadhTenant, "Asia/Riyadh"));
        Assert.Empty(calls);

        // 2. 00:00 UTC = 03:00 Asia/Riyadh -> DUE and executes full chain from Genesis (from=null, to=null)
        clock.UtcNow = new DateTimeOffset(2026, 1, 16, 0, 0, 0, TimeSpan.Zero);
        var riyadhRun = await runner.TryRunScheduledAsync(job, riyadhTenant, "Asia/Riyadh");
        Assert.NotNull(riyadhRun);
        Assert.Single(calls);
        Assert.Equal((riyadhTenant.Value, (DateTimeOffset?)null, (DateTimeOffset?)null), calls[0]);

        // Duplicate tick in same window -> skipped (at-most-once per window)
        Assert.Null(await runner.TryRunScheduledAsync(job, riyadhTenant, "Asia/Riyadh"));
        Assert.Single(calls);

        // 3. America/New_York winter EST (UTC-5): 07:00 UTC (02:00 EST) -> NOT due; 08:00 UTC (03:00 EST) -> DUE
        var nyTenant = TenantId.New();
        clock.UtcNow = new DateTimeOffset(2026, 1, 16, 7, 0, 0, TimeSpan.Zero);
        Assert.Null(await runner.TryRunScheduledAsync(job, nyTenant, "America/New_York"));
        clock.UtcNow = new DateTimeOffset(2026, 1, 16, 8, 0, 0, TimeSpan.Zero);
        Assert.NotNull(await runner.TryRunScheduledAsync(job, nyTenant, "America/New_York"));

        // 4. America/New_York summer EDT (UTC-4, DST active): 07:00 UTC = 03:00 EDT -> DUE
        clock.UtcNow = new DateTimeOffset(2026, 7, 16, 7, 0, 0, TimeSpan.Zero);
        Assert.NotNull(await runner.TryRunScheduledAsync(job, nyTenant, "America/New_York"));

        // 5. null timezone -> UTC fallback (03:00 UTC)
        var utcTenant = TenantId.New();
        clock.UtcNow = new DateTimeOffset(2026, 7, 16, 3, 0, 0, TimeSpan.Zero);
        Assert.NotNull(await runner.TryRunScheduledAsync(job, utcTenant, null));
        Assert.Equal(4, calls.Count);
    }

    [Fact]
    public async Task WorkerJobSchedulerHostedService_DispatchesNightlyAuditVerifyOnlyForDueTenantTimezone()
    {
        var calls = new List<(Guid TenantId, DateTimeOffset? From, DateTimeOffset? To)>();
        var dbName = Guid.NewGuid().ToString();
        var clock = new MutableClock(new DateTimeOffset(2026, 1, 16, 0, 0, 0, TimeSpan.Zero)); // 03:00 Asia/Riyadh, 00:00 UTC

        var services = new ServiceCollection();
        var tenantAccessor = new AsyncLocalTenantContext();
        services.AddSingleton<ITenantContext>(tenantAccessor);
        services.AddSingleton<ITenantSetter>(tenantAccessor);
        services.AddDbContext<PlatformDbContext>((_, o) => o.UseInMemoryDatabase(dbName));
        services.AddScoped<IAuditQueryService>(_ => new RecordingVerifyQueryService(calls));
        await using var sp = services.BuildServiceProvider();

        var riyadhTenantId = Guid.NewGuid();
        var utcTenantId = Guid.NewGuid();
        await using (var seedScope = sp.CreateAsyncScope())
        {
            var db = seedScope.ServiceProvider.GetRequiredService<PlatformDbContext>();
            var tRiyadh = Tenant.Create(riyadhTenantId, "riyadh-tz", "رياض", "Riyadh", "growth");
            var tUtc = Tenant.Create(utcTenantId, "utc-tz", "عالمي", "UTC", "growth");
            db.Tenants.AddRange(tRiyadh, tUtc);
            db.Entry(tRiyadh).Property(x => x.Status).CurrentValue = "active";
            db.Entry(tRiyadh).Property(x => x.TimeZone).CurrentValue = "Asia/Riyadh";
            db.Entry(tUtc).Property(x => x.Status).CurrentValue = "active";
            db.Entry(tUtc).Property(x => x.TimeZone).CurrentValue = "UTC";
            await db.SaveChangesAsync();
        }

        var job = new AuditChainVerifyJob(
            sp.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new AuditOptions()),
            clock,
            NullLogger<AuditChainVerifyJob>.Instance);
        var catalog = new JobCatalog([job], new ModuleJobOptions { Platform = true });
        var runner = new JobRunner(new InMemoryJobRunStore(), new InMemoryJobLock(), tenantAccessor, new DictionaryTenantJobEnablement(), clock);
        var scheduler = new JobSchedulerHostedService(
            catalog,
            runner,
            sp.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<JobSchedulerHostedService>.Instance);

        await scheduler.TickAsync(CancellationToken.None);

        Assert.Single(calls);
        Assert.Equal(riyadhTenantId, calls[0].TenantId);
        Assert.Null(calls[0].From);
        Assert.Null(calls[0].To);
    }

    private sealed class MutableClock(DateTimeOffset utcNow) : IClock
    {
        public DateTimeOffset UtcNow { get; set; } = utcNow;
    }

    private sealed class RecordingVerifyQueryService(List<(Guid TenantId, DateTimeOffset? From, DateTimeOffset? To)> calls) : IAuditQueryService
    {
        public Task<AuditSearchPageDto> SearchAsync(Guid tenantId, AuditSearchFilter filter, CancellationToken cancellationToken = default)
            => Task.FromResult(new AuditSearchPageDto([], false, null, null));

        public Task<AuditSearchPageDto> GetRecordHistoryAsync(Guid tenantId, string entityType, Guid entityId, DateTimeOffset? cursorAt, Guid? cursorId, int limit, CancellationToken cancellationToken = default)
            => Task.FromResult(new AuditSearchPageDto([], false, null, null));

        public Task<AuditChainVerifyResultDto> VerifyChainAsync(Guid tenantId, DateTimeOffset? from, DateTimeOffset? to, CancellationToken cancellationToken = default)
        {
            calls.Add((tenantId, from, to));
            return Task.FromResult(new AuditChainVerifyResultDto(true, "full_chain", 1, 1, 1, true, true, null, null));
        }
    }

    private sealed class StubHostEnvironment(string environmentName) : Microsoft.Extensions.Hosting.IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;
        public string ApplicationName { get; set; } = "Construction.Worker.Tests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } =
            new Microsoft.Extensions.FileProviders.NullFileProvider();
    }
}

