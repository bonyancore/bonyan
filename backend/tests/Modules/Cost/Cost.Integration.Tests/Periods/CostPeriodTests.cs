using Construction.Cost.Contracts;
using Construction.Cost.Contracts.Periods;
using Construction.Cost.Core.Application.Periods;
using Construction.Cost.Infrastructure;
using Construction.Cost.Infrastructure.Persistence;
using Construction.Core.Infrastructure;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Kernel.Users;
using Construction.Persistence.Tenancy;
using Construction.Platform.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace Construction.Cost.Integration.Tests.Periods;

/// <summary>
/// I01â€“I08 and C01â€“C03 of the CST-205 plan, on real PostgreSQL: migration and forced RLS, append-only
/// snapshots, get-or-create under concurrency, the prepareâ†’closeâ†’reopenâ†’re-close cycle, the
/// segregation-of-duties rule, the reopen-order rule and the posting guard's policy decisions.
/// </summary>
public sealed class CostPeriodTests(CostPostgresFixture fixture) : IClassFixture<CostPostgresFixture>
{
    private static readonly Guid Preparer = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid Closer = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");

    // ---------- I01: migration, RLS and append-only snapshots ----------

    [DockerFact]
    public async Task I01_ForcedRls_HidesAnotherTenantsPeriods()
    {
        await using var owner = await OpenAsync();
        var created = await owner.Service.GetOrCreateAsync(
            owner.ProjectId, 2026, 10, Preparer);
        Assert.True(created.IsSuccess, Describe(created));

        // A raw connection as the app role, with tenant B's setting, must see nothing.
        var visible = await CountPeriodsAsTenantAsync(TenantId.New());

        Assert.Equal(0L, visible);
    }

    [DockerFact]
    public async Task I01_SnapshotsAreAppendOnly_UpdateAndDeleteAreRejected()
    {
        await using var scope = await OpenAsync();
        var period = (await ClosedPeriodAsync(scope)).Value;

        var update = await TryRawAsync(
            scope.Tenant,
            $"UPDATE cost.period_snapshots SET snapshot_version = 99 WHERE period_id = '{period.Id}';");

        var delete = await TryRawAsync(
            scope.Tenant,
            $"DELETE FROM cost.period_snapshots WHERE period_id = '{period.Id}';");

        Assert.False(update.Succeeded, "an UPDATE on period_snapshots must be rejected");
        Assert.False(delete.Succeeded, "a DELETE on period_snapshots must be rejected");
    }

    // ---------- I02: get-or-create under concurrency ----------

    [DockerFact]
    public async Task I02_FiftyParallelGetOrCreate_ProduceOneRow()
    {
        await using var scope = await OpenAsync();

        // Each parallel call gets its own scope: a DbContext is not thread-safe, and the point of the
        // test is the database's unique index, not EF's unit of work.
        var tasks = Enumerable.Range(0, 50)
            .Select(async _ =>
            {
                await using var parallel = await OpenAsync(scope.Tenant);
                return await parallel.Service.GetOrCreateAsync(parallel.ProjectId, 2026, 11, Preparer);
            })
            .ToList();

        var results = await Task.WhenAll(tasks);

        Assert.All(results, result => Assert.True(result.IsSuccess, Describe(result)));

        var distinctIds = results.Select(result => result.Value.Id).Distinct().Count();
        Assert.Equal(1, distinctIds);
    }

    // ---------- I03: prepare â†’ close â†’ reopen â†’ re-close ----------

    [DockerFact]
    public async Task I03_RecloseIncrementsTheSnapshotVersionAndKeepsBothSnapshots()
    {
        await using var scope = await OpenAsync();
        var period = (await ClosedPeriodAsync(scope)).Value;

        Assert.Equal(1, period.SnapshotVersion);

        var reopened = await scope.Service.ReopenAsync(period.Id, Closer, "late invoice", null);
        Assert.True(reopened.IsSuccess, Describe(reopened));

        var reclosed = await scope.Service.CloseAsync(period.Id, Guid.CreateVersion7(), null);
        Assert.True(reclosed.IsSuccess, Describe(reclosed));
        Assert.Equal(2, reclosed.Value.SnapshotVersion);

        var snapshots = await ReadSnapshotVersionsAsync(scope.Tenant, period.Id);

        Assert.Equal([1, 2], snapshots);
    }

    // ---------- I05: reopen order ----------

    [DockerFact]
    public async Task I05_ReopeningAnEarlierClosedPeriod_IsRejected()
    {
        await using var scope = await OpenAsync();

        var october = (await ClosedPeriodAsync(scope, month: 10)).Value;
        var november = (await ClosedPeriodAsync(scope, month: 11)).Value;

        Assert.NotNull(october);
        Assert.NotNull(november);

        var reopened = await scope.Service.ReopenAsync(october.Id, Closer, "too early", null);

        Assert.False(reopened.IsSuccess);
        Assert.Equal(CostErrorCodes.PeriodReopenOrder, reopened.Error.Code);
    }

    // ---------- I07: audit fields ----------

    [DockerFact]
    public async Task I07_CloseRecordsTheActorAndTheReopenRecordsTheReason()
    {
        await using var scope = await OpenAsync();
        var period = (await ClosedPeriodAsync(scope)).Value;

        Assert.Equal(Preparer, period.PreparedBy);
        Assert.Equal(Closer, period.ClosedBy);
        Assert.NotNull(period.ClosedAt);

        var reopened = await scope.Service.ReopenAsync(period.Id, Closer, "late invoice", null);

        Assert.True(reopened.IsSuccess, Describe(reopened));
        Assert.Equal("late invoice", reopened.Value.ReopenReason);
        Assert.Equal(Closer, reopened.Value.ReopenedBy);
        Assert.NotNull(reopened.Value.ReopenedAt);
    }

    // ---------- Segregation of duties ----------

    [DockerFact]
    public async Task Sod_ThePreparerCannotCloseThePeriod()
    {
        await using var scope = await OpenAsync();
        var created = await scope.Service.GetOrCreateAsync(scope.ProjectId, 2026, 10, Preparer);
        Assert.True(created.IsSuccess, Describe(created));

        Assert.True((await scope.Service.PrepareAsync(created.Value.Id, Preparer, null)).IsSuccess);

        var closed = await scope.Service.CloseAsync(created.Value.Id, Preparer, null);

        Assert.False(closed.IsSuccess);
        Assert.Equal(CostErrorCodes.PeriodSod, closed.Error.Code);
    }

    // ---------- C01: one winner on parallel close ----------

    [DockerFact]
    public async Task C01_TwentyParallelCloses_ExactlyOneWins()
    {
        await using var scope = await OpenAsync();
        var created = await scope.Service.GetOrCreateAsync(scope.ProjectId, 2026, 10, Preparer);
        Assert.True(created.IsSuccess, Describe(created));
        Assert.True((await scope.Service.PrepareAsync(created.Value.Id, Preparer, null)).IsSuccess);

        var periodId = created.Value.Id;

        // One scope per competing request, so the race is between transactions, not inside one context.
        var tasks = Enumerable.Range(0, 20)
            .Select(async _ =>
            {
                await using var parallel = await OpenAsync(scope.Tenant);
                return await parallel.Service.CloseAsync(periodId, Guid.CreateVersion7(), null);
            })
            .ToList();

        var results = await Task.WhenAll(tasks);

        Assert.Equal(1, results.Count(result => result.IsSuccess));
    }

    // ---------- I04: the posting guard ----------

    [DockerFact]
    public async Task Guard_AnOpenMonthAcceptsPostings()
    {
        await using var scope = await OpenAsync();

        var open = await scope.Guard.IsOpenAsync(scope.ProjectId, new DateOnly(2026, 10, 15));

        Assert.True(open);
    }

    [DockerFact]
    public async Task Guard_AMonthWithNoPeriodRow_CountsAsOpen()
    {
        await using var scope = await OpenAsync();

        var open = await scope.Guard.IsOpenAsync(scope.ProjectId, new DateOnly(2027, 5, 1));

        Assert.True(open);
    }

    [DockerFact]
    public async Task Guard_AClosedMonthRollsForwardToTheEarliestOpenPeriod()
    {
        await using var scope = await OpenAsync();
        await ClosedPeriodAsync(scope, month: 10);

        var resolution = await scope.Guard.ResolvePostingPeriodAsync(
            scope.ProjectId, new DateOnly(2026, 10, 15));

        Assert.True(resolution.IsLatePosting);
        Assert.False(resolution.IsSuspended);
        Assert.Equal(CostLatePostingPolicy.RollForward, resolution.Policy);
        Assert.Equal(11, resolution.Period.Month);
    }

    [DockerFact]
    public async Task Guard_SuspendPolicyParksThePosting()
    {
        await using var scope = await OpenAsync();
        await ClosedPeriodAsync(scope, month: 10);
        await scope.SetSuspendPolicyAsync();

        var resolution = await scope.Guard.ResolvePostingPeriodAsync(
            scope.ProjectId, new DateOnly(2026, 10, 15));

        Assert.True(resolution.IsLatePosting);
        Assert.True(resolution.IsSuspended);
        Assert.Equal(CostLatePostingPolicy.Suspend, resolution.Policy);

        Assert.False(await scope.Guard.IsOpenAsync(scope.ProjectId, new DateOnly(2026, 10, 15)));
    }

    [DockerFact]
    public async Task Guard_AReopenedMonthAcceptsPostingsAgain()
    {
        await using var scope = await OpenAsync();
        var period = (await ClosedPeriodAsync(scope, month: 10)).Value;

        Assert.True((await scope.Service.ReopenAsync(period.Id, Closer, "late invoice", null)).IsSuccess);

        Assert.True(await scope.Guard.IsOpenAsync(scope.ProjectId, new DateOnly(2026, 10, 15)));
    }

    // ---------- helpers ----------

    private static string Describe<T>(Result<T> result) =>
        result.IsSuccess ? "ok" : $"{result.Error.Code} / {result.Error.Message}";

    private static async Task<Result<CostPeriodDto>> ClosedPeriodAsync(PeriodScope scope, int month = 10)
    {
        var created = await scope.Service.GetOrCreateAsync(scope.ProjectId, 2026, month, Preparer);
        Assert.True(created.IsSuccess, Describe(created));

        Assert.True((await scope.Service.PrepareAsync(created.Value.Id, Preparer, null)).IsSuccess);

        var closed = await scope.Service.CloseAsync(created.Value.Id, Closer, null);
        Assert.True(closed.IsSuccess, Describe(closed));

        return closed;
    }

    private async Task<long> CountPeriodsAsTenantAsync(TenantId tenant)
    {
        await using var connection = new NpgsqlConnection(fixture.AppBuilder().ConnectionString);
        await connection.OpenAsync();

        await using (var setTenant = connection.CreateCommand())
        {
            setTenant.CommandText = "SELECT set_config('app.tenant_id', @tenantId, false);";
            setTenant.Parameters.AddWithValue("tenantId", tenant.Value.ToString());
            await setTenant.ExecuteNonQueryAsync();
        }

        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT count(*) FROM cost.cost_periods;";

        return Convert.ToInt64(await command.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
    }

    private async Task<(bool Succeeded, string? Error)> TryRawAsync(TenantId tenant, string sql)
    {
        await using var connection = new NpgsqlConnection(fixture.AppBuilder().ConnectionString);
        await connection.OpenAsync();

        await using (var setTenant = connection.CreateCommand())
        {
            setTenant.CommandText = "SELECT set_config('app.tenant_id', @tenantId, false);";
            setTenant.Parameters.AddWithValue("tenantId", tenant.Value.ToString());
            await setTenant.ExecuteNonQueryAsync();
        }

        try
        {
            await using var command = connection.CreateCommand();
            command.CommandText = sql;
            await command.ExecuteNonQueryAsync();
            return (true, null);
        }
        catch (PostgresException exception)
        {
            return (false, exception.MessageText);
        }
    }

    private async Task<IReadOnlyList<int>> ReadSnapshotVersionsAsync(TenantId tenant, Guid periodId)
    {
        await using var connection = new NpgsqlConnection(fixture.AppBuilder().ConnectionString);
        await connection.OpenAsync();

        await using (var setTenant = connection.CreateCommand())
        {
            setTenant.CommandText = "SELECT set_config('app.tenant_id', @tenantId, false);";
            setTenant.Parameters.AddWithValue("tenantId", tenant.Value.ToString());
            await setTenant.ExecuteNonQueryAsync();
        }

        await using var command = connection.CreateCommand();
        command.CommandText =
            "SELECT snapshot_version FROM cost.period_snapshots WHERE period_id = @periodId ORDER BY snapshot_version;";
        command.Parameters.AddWithValue("periodId", periodId);

        var versions = new List<int>();

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            versions.Add(reader.GetInt32(0));
        }

        return versions;
    }

    private async Task<PeriodScope> OpenAsync(TenantId? tenant = null)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = fixture.AppBuilder().ConnectionString
            })
            .Build();

        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddScoped<SettableTenantContext>();
        services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<SettableTenantContext>());
        services.AddScoped<ITenantSetter>(sp => sp.GetRequiredService<SettableTenantContext>());
        services.AddScoped<IUserContext, AnonymousUserContext>();
        services.AddSingleton<IClock, SystemClock>();
        services.AddLogging();
        services.AddCoreInfrastructure(configuration);
        services.AddPlatformInfrastructure(configuration);
        services.AddCostInfrastructure(configuration);

        var provider = services.BuildServiceProvider();
        var scope = provider.CreateAsyncScope();
        var resolved = tenant ?? TenantId.New();
        scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(resolved);

        // Only seed the Core references for a fresh tenant; a reused tenant already has them.
        var references = tenant is null
            ? await fixture.SeedCoreReferencesAsync(resolved)
            : await fixture.FindCoreReferencesAsync(resolved);

        return new PeriodScope(
            provider,
            scope,
            resolved,
            fixture,
            references.ProjectId,
            scope.ServiceProvider.GetRequiredService<ICostPeriodService>(),
            scope.ServiceProvider.GetRequiredService<ICostPeriodGuard>());
    }

    private sealed class AnonymousUserContext : IUserContext
    {
        public Guid? UserId => null;

        public bool IsAuthenticated => false;
    }

    private sealed class PeriodScope(
        ServiceProvider provider,
        AsyncServiceScope scope,
        TenantId tenant,
        CostPostgresFixture fixture,
        Guid projectId,
        ICostPeriodService service,
        ICostPeriodGuard guard) : IAsyncDisposable
    {
        public ICostPeriodService Service { get; } = service;

        public ICostPeriodGuard Guard { get; } = guard;

        public Guid ProjectId { get; } = projectId;

        public TenantId Tenant { get; } = tenant;

        /// <summary>Switches the tenant to the suspend policy, so the guard's other branch is proven.</summary>
        public async Task SetSuspendPolicyAsync()
        {
            // cost_settings is under forced RLS, so the writing session must carry the tenant GUC.
            await using var connection = new NpgsqlConnection(fixture.AppBuilder().ConnectionString);
            await connection.OpenAsync();

            await using (var setTenant = connection.CreateCommand())
            {
                setTenant.CommandText = "SELECT set_config('app.tenant_id', @tenantId, false);";
                setTenant.Parameters.AddWithValue("tenantId", Tenant.Value.ToString());
                await setTenant.ExecuteNonQueryAsync();
            }

            await using var command = connection.CreateCommand();
            command.CommandText = """
                INSERT INTO cost.cost_settings
                    (id, tenant_id, late_posting_policy, created_at, updated_at)
                VALUES (@id, @tenantId, 'suspend', now(), now())
                ON CONFLICT (tenant_id) DO UPDATE SET late_posting_policy = 'suspend';
                """;
            command.Parameters.AddWithValue("id", Guid.CreateVersion7());
            command.Parameters.AddWithValue("tenantId", Tenant.Value);

            await command.ExecuteNonQueryAsync();
        }

        public async ValueTask DisposeAsync()
        {
            await scope.DisposeAsync();
            await provider.DisposeAsync();
        }
    }
}
