extern alias WorkerHost;

using System.Data.Common;
using Construction.Cash.Contracts;
using Construction.Cash.Core.Application.Ports;
using Construction.Cash.Core.Domain;
using Construction.Cash.Infrastructure.Application;
using Construction.Cash.Infrastructure.Persistence;
using Construction.Cash.Infrastructure.Persistence.Repositories;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Persistence;
using Construction.Persistence.Tenancy;
using Construction.Platform.Contracts.Jobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Xunit;

namespace Construction.Cash.Integration.Tests;

/// <summary>
/// CSH-202 PostgreSQL proof for the real Worker dirty-refresh job: controlled calculation and
/// outbox persistence failures keep the Dirty marker, and a later execution refreshes exactly once.
/// </summary>
public sealed class CashForecastWorkerRetryPostgresTests(CashPostgresFixture fixture)
    : IClassFixture<CashPostgresFixture>
{
    private static readonly FixedClock Clock =
        new FixedClock(new DateTimeOffset(2026, 12, 15, 9, 0, 0, TimeSpan.Zero));
    private static readonly DateOnly StartWeek = new(2026, 12, 12); // Saturday

    [CashPostgresFact]
    public async Task WorkerRetry_AfterCalculationFailure_LeavesDirtyMarker_AndPublishesExactlyOnce()
    {
        if (!fixture.Enabled) return;

        var tenantId = Guid.NewGuid();
        var projectId = Guid.NewGuid();
        await SeedDirtyReceivableAsync(tenantId, projectId);
        var state = new FaultState { FailRead = true };
        using var provider = BuildProvider(state);
        var job = provider.GetRequiredService<WorkerHost::Construction.Worker.CashForecastDirtyRefreshJob>();
        var context = new JobContext(new TenantId(tenantId), Guid.NewGuid(), Clock);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => job.RunAsync(context, default));
        Assert.Contains("1 failed", ex.Message);

        Assert.Equal(1, await CountActiveDirtyAsync(tenantId));
        Assert.Equal(0, await CountOutboxByTypeAsync(tenantId, "cash.forecast.refreshed.v1"));
        await AssertNoSnapshotAsync(tenantId, projectId);

        state.FailRead = false;
        await job.RunAsync(new JobContext(new TenantId(tenantId), Guid.NewGuid(), Clock), default);

        Assert.Equal(0, await CountActiveDirtyAsync(tenantId));
        Assert.Equal(1, await CountOutboxByTypeAsync(tenantId, "cash.forecast.refreshed.v1"));
        var snapshot = await ReadSnapshotAsync(tenantId, projectId);
        Assert.NotNull(snapshot);
        Assert.Equal(1, snapshot!.InputVersion);
        Assert.Equal(1, snapshot.ConsumedDirtyVersion);
        Assert.Equal(Clock.UtcNow, snapshot.LastRefreshedAt);
        Assert.Equal(0, snapshot.RowVersion);
    }

    [CashPostgresFact]
    public async Task WorkerRetry_AfterOutboxFailure_LeavesDirtyMarker_AndPublishesExactlyOnce()
    {
        if (!fixture.Enabled) return;

        var tenantId = Guid.NewGuid();
        var projectId = Guid.NewGuid();
        await SeedDirtyReceivableAsync(tenantId, projectId);
        var state = new FaultState { FailOutbox = true };
        using var provider = BuildProvider(state);
        var job = provider.GetRequiredService<WorkerHost::Construction.Worker.CashForecastDirtyRefreshJob>();
        var context = new JobContext(new TenantId(tenantId), Guid.NewGuid(), Clock);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => job.RunAsync(context, default));
        Assert.Contains("1 failed", ex.Message);

        Assert.Equal(1, await CountActiveDirtyAsync(tenantId));
        Assert.Equal(0, await CountOutboxByTypeAsync(tenantId, "cash.forecast.refreshed.v1"));
        await AssertNoSnapshotAsync(tenantId, projectId);

        state.FailOutbox = false;
        await job.RunAsync(new JobContext(new TenantId(tenantId), Guid.NewGuid(), Clock), default);

        Assert.Equal(0, await CountActiveDirtyAsync(tenantId));
        Assert.Equal(1, await CountOutboxByTypeAsync(tenantId, "cash.forecast.refreshed.v1"));
        var snapshot = await ReadSnapshotAsync(tenantId, projectId);
        Assert.NotNull(snapshot);
        Assert.Equal(1, snapshot!.InputVersion);
        Assert.Equal(1, snapshot.ConsumedDirtyVersion);
        Assert.Equal(64, snapshot.InputFingerprint.Length);
    }

    private ServiceProvider BuildProvider(FaultState state)
    {
        var tenantContext = new SettableTenantContext();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IClock>(Clock);
        services.AddSingleton(tenantContext);
        services.AddSingleton<ITenantContext>(tenantContext);
        services.AddSingleton<ITenantSetter>(tenantContext);
        services.AddSingleton(state);
        services.AddDbContext<CashDbContext>((sp, options) => options
            .UseNpgsql(fixture.AdminConnectionString,
                n => n.MigrationsHistoryTable("__ef_migrations_history", CashDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .AddInterceptors(
                new ReadFaultInterceptor(sp.GetRequiredService<FaultState>()),
                new OutboxFaultInterceptor(sp.GetRequiredService<FaultState>())));
        services.AddScoped<IForecastDirtyTracker, ForecastDirtyTracker>();
        services.AddScoped<IForecastDirtyRepository, ForecastDirtyRepository>();
        services.AddScoped<ICashForecastService>(sp => new CashForecastService(
            sp.GetRequiredService<CashDbContext>(),
            sp.GetRequiredService<ITenantContext>(),
            Clock));
        services.AddSingleton(sp => new WorkerHost::Construction.Worker.CashForecastDirtyRefreshJob(
            sp.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<WorkerHost::Construction.Worker.CashForecastDirtyRefreshJob>.Instance));
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
    }

    private CashDbContext CreateDb(Guid tenantId)
    {
        var options = new DbContextOptionsBuilder<CashDbContext>()
            .UseNpgsql(fixture.AdminConnectionString,
                n => n.MigrationsHistoryTable("__ef_migrations_history", CashDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .Options;
        var tenantContext = new SettableTenantContext();
        tenantContext.SetTenant(new TenantId(tenantId));
        return new CashDbContext(options, tenantContext);
    }

    private async Task SeedDirtyReceivableAsync(Guid tenantId, Guid projectId)
    {
        await using var db = CreateDb(tenantId);
        db.Receivables.Add(Receivable.Create(
            tenantId, projectId, "payment_cert", Guid.NewGuid(), 1, StartWeek.AddDays(2),
            5_000m, "SAR", 100, Guid.NewGuid(), Clock));
        await new ForecastDirtyTracker(db).MarkDirtyAsync(
            tenantId, projectId, ForecastDirtyReasons.ReceivableCreated, Clock.UtcNow.AddMinutes(-5));
        await db.SaveChangesAsync();
    }

    private async Task<ForecastSnapshot?> ReadSnapshotAsync(Guid tenantId, Guid projectId)
    {
        await using var db = CreateDb(tenantId);
        return await db.ForecastSnapshots
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.TenantId == tenantId && s.ProjectId == projectId);
    }

    private async Task AssertNoSnapshotAsync(Guid tenantId, Guid projectId) =>
        Assert.Null(await ReadSnapshotAsync(tenantId, projectId));

    private async Task<long> CountActiveDirtyAsync(Guid tenantId)
    {
        await using var conn = new NpgsqlConnection(fixture.AdminConnectionString);
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM cash.forecast_dirty_state WHERE tenant_id = @t AND dirty_since < '9999-01-01T00:00:00Z'::timestamptz;";
        cmd.Parameters.AddWithValue("t", tenantId);
        return (long)(await cmd.ExecuteScalarAsync())!;
    }

    private async Task<long> CountOutboxByTypeAsync(Guid tenantId, string type)
    {
        await using var conn = new NpgsqlConnection(fixture.AdminConnectionString);
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM platform.outbox WHERE tenant_id = @t AND type = @type;";
        cmd.Parameters.AddWithValue("t", tenantId);
        cmd.Parameters.AddWithValue("type", type);
        return (long)(await cmd.ExecuteScalarAsync())!;
    }

    private sealed class FaultState
    {
        public bool FailRead { get; set; }
        public bool FailOutbox { get; set; }
    }

    private sealed class ReadFaultInterceptor(FaultState state) : DbCommandInterceptor
    {
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            if (state.FailRead && command.CommandText.Contains("cash.receivables", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Simulated forecast calculation failure.");
            }

            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    private sealed class OutboxFaultInterceptor(FaultState state) : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (state.FailOutbox && eventData.Context?.ChangeTracker.Entries<OutboxMessage>()
                .Any(e => e.State == EntityState.Added) == true)
            {
                throw new InvalidOperationException("Simulated outbox persistence failure.");
            }

            return base.SavingChangesAsync(eventData, result, cancellationToken);
        }
    }

    private sealed class FixedClock(DateTimeOffset utcNow) : IClock
    {
        public DateTimeOffset UtcNow => utcNow;
    }
}
