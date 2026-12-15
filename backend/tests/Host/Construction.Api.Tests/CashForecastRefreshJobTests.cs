extern alias WorkerHost;

using Construction.Cash.Contracts.Dtos;
using Construction.Cash.Core.Application.Ports;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts.Jobs;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace Construction.Api.Tests;

/// <summary>
/// CSH-202: proves Worker registration, Saturday week start, pagination and per-project failure
/// isolation of the scheduled cash forecast refresh job.
/// </summary>
public sealed class CashForecastRefreshJobTests
{
    [Fact]
    public async Task RefreshJob_PaginatesProjects_ContinuesAfterFailure_AndUsesSaturdayWeekStart()
    {
        var projectIds = Enumerable.Range(0, 150).Select(_ => Guid.NewGuid()).ToList();
        var failing = projectIds[1];
        var directory = new FakeDirectory(projectIds);
        var forecast = new FakeForecast(failing);
        using var provider = BuildWorkerProvider(directory, forecast);

        var job = provider.GetServices<IJob>().Single(j => j.JobName == "cash_forecast_refresh");
        Assert.Equal("cash", job.ModuleCode);

        var clock = new FixedClock(new DateTimeOffset(2026, 12, 14, 9, 0, 0, TimeSpan.Zero)); // Monday
        var context = new JobContext(new TenantId(Guid.NewGuid()), Guid.NewGuid(), clock);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => job.RunAsync(context, default));
        Assert.Contains("1 failed", ex.Message);

        // All 150 projects were attempted despite the first failure; the directory was paged.
        Assert.Equal(150, forecast.Calls.Count);
        Assert.True(directory.Skips.SequenceEqual([0, 100]));
        Assert.All(forecast.Calls, c =>
        {
            Assert.Equal(13, c.Weeks);
            Assert.Equal(0m, c.FloorAmount);
            Assert.Equal(new DateOnly(2026, 12, 12), c.StartWeek); // Saturday before Monday
        });
    }

    [Fact]
    public async Task RefreshJob_WithNoOpenProjects_CompletesWithoutCallingForecast()
    {
        var directory = new FakeDirectory([]);
        var forecast = new FakeForecast(Guid.Empty);
        using var provider = BuildWorkerProvider(directory, forecast);
        var job = provider.GetServices<IJob>().Single(j => j.JobName == "cash_forecast_refresh");

        await job.RunAsync(
            new JobContext(new TenantId(Guid.NewGuid()), Guid.NewGuid(),
                new FixedClock(new DateTimeOffset(2026, 12, 15, 9, 0, 0, TimeSpan.Zero))),
            default);

        Assert.Empty(forecast.Calls);
    }

    private static ServiceProvider BuildWorkerProvider(
        ICashForecastProjectDirectory directory, ICashForecastService forecast)
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = "Host=localhost;Database=construction;Username=app;Password=app_dev_pw",
                ["Modules:Platform"] = "true",
                ["Modules:Cash"] = "true"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(config);
        services.AddSingleton<AsyncLocalTenantContext>();
        services.AddSingleton<ITenantContext>(sp => sp.GetRequiredService<AsyncLocalTenantContext>());
        services.AddSingleton<ITenantSetter>(sp => sp.GetRequiredService<AsyncLocalTenantContext>());
        WorkerHost::Construction.Worker.AppModules.AddAppModules(services, config, allowInMemoryStores: true);

        services.RemoveAll<ICashForecastProjectDirectory>();
        services.RemoveAll<ICashForecastService>();
        services.AddScoped(_ => directory);
        services.AddScoped(_ => forecast);

        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
    }

    private sealed class FakeDirectory(IReadOnlyList<Guid> ids) : ICashForecastProjectDirectory
    {
        public List<int> Skips { get; } = [];

        public Task<IReadOnlyList<Guid>> GetOpenProjectIdsAsync(
            Guid tenantId, int skip, int take, CancellationToken ct = default)
        {
            Skips.Add(skip);
            return Task.FromResult<IReadOnlyList<Guid>>(ids.Skip(skip).Take(take).ToList());
        }
    }

    private sealed class FakeForecast(Guid failingProjectId) : ICashForecastService
    {
        public List<(Guid ProjectId, DateOnly StartWeek, int Weeks, decimal FloorAmount)> Calls { get; } = [];

        public Task<CashForecastView> RefreshForecastAsync(
            Guid tenantId, Guid projectId, DateOnly startWeek, int weeks = 13,
            decimal floorAmount = 0, CancellationToken ct = default)
        {
            Calls.Add((projectId, startWeek, weeks, floorAmount));
            if (projectId == failingProjectId)
                throw new InvalidOperationException("Simulated project failure.");
            return Task.FromResult(EmptyView(projectId, startWeek, weeks));
        }

        public Task<CashForecastView> GetForecastAsync(
            Guid tenantId, Guid projectId, DateOnly startWeek, int weeks = 13,
            decimal floorAmount = 0, CancellationToken ct = default) =>
            Task.FromResult(EmptyView(projectId, startWeek, weeks));

        public Task<ConsolidatedForecastView> GetConsolidatedForecastAsync(
            Guid tenantId, IReadOnlyList<Guid> projectIds, DateOnly startWeek, int weeks = 13,
            decimal floorAmount = 0, CancellationToken ct = default) =>
            Task.FromResult(new ConsolidatedForecastView(
                projectIds, startWeek, weeks, [], 0m, 0,
                0m, "missing", ["cash.opening_balance_missing"], 0m, null, null));

        private static CashForecastView EmptyView(Guid projectId, DateOnly startWeek, int weeks) =>
            new(projectId, startWeek, weeks, [], 0m, 0, startWeek,
                0m, "missing", ["cash.opening_balance_missing"], 0m, null, null);
    }

    private sealed class FixedClock(DateTimeOffset utcNow) : IClock
    {
        public DateTimeOffset UtcNow => utcNow;
    }
}
