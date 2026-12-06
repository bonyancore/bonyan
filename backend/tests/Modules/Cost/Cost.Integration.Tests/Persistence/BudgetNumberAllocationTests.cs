using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Kernel.Users;
using Construction.Persistence.Tenancy;
using Construction.Platform.Contracts;
using Construction.Platform.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace Construction.Cost.Integration.Tests.Persistence;

/// <summary>
/// The BUD series on the caller's transaction (plan B2 step 9, decision D-201-6): the number is
/// allocated through the real platform allocator on the Cost connection, and a rollback releases it
/// so the next budget receives the same number — no gaps, no orphan numbers.
/// </summary>
public sealed class BudgetNumberAllocationTests(CostPostgresFixture fixture)
    : IClassFixture<CostPostgresFixture>
{
    [DockerFact]
    public async Task Allocation_OnTheCallersTransaction_CommitsAndAdvances()
    {
        var tenant = TenantId.New();

        await using var provider = BuildProvider();
        await using var connection = await OpenForTenantAsync(tenant);

        var first = await AllocateAsync(provider, connection, tenant, Guid.NewGuid());
        var second = await AllocateAsync(provider, connection, tenant, Guid.NewGuid());

        Assert.Equal("BUD-0001", first);
        Assert.Equal("BUD-0002", second);

        await using var count = connection.CreateCommand();
        count.CommandText = """
            SELECT count(*) FROM platform.number_allocations a
            JOIN platform.number_series s ON s.id = a.series_id
            WHERE s.code = 'BUD';
            """;
        Assert.Equal(2L, Convert.ToInt64(await count.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture));
    }

    [DockerFact]
    public async Task Allocation_RolledBack_IsReleasedToTheNextCaller()
    {
        var tenant = TenantId.New();
        await using var provider = BuildProvider();
        await using var connection = await OpenForTenantAsync(tenant);

        // Commit a first number so the released one is clearly not the starting value.
        Assert.Equal("BUD-0001", await AllocateAsync(provider, connection, tenant, Guid.NewGuid()));

        // Allocate inside a transaction that never commits.
        await using (var transaction = await connection.BeginTransactionAsync())
        {
            await SetTenantAsync(connection, transaction, tenant);
            var gateway = Resolve(provider, tenant);
            var doomed = await gateway.AllocateBudgetNumberAsync(
                connection, transaction, Guid.NewGuid(), CancellationToken.None);

            Assert.Equal("BUD-0002", doomed);
            await transaction.RollbackAsync();
        }

        // The number was not consumed: the next caller gets it again.
        var next = await AllocateAsync(provider, connection, tenant, Guid.NewGuid());
        Assert.Equal("BUD-0002", next);
    }

    [DockerFact]
    public async Task Allocation_IsTenantScoped()
    {
        var tenantA = TenantId.New();
        var tenantB = TenantId.New();

        await using var provider = BuildProvider();
        await using var a = await OpenForTenantAsync(tenantA);
        await using var b = await OpenForTenantAsync(tenantB);

        Assert.Equal("BUD-0001", await AllocateAsync(provider, a, tenantA, Guid.NewGuid()));
        Assert.Equal("BUD-0001", await AllocateAsync(provider, b, tenantB, Guid.NewGuid()));
    }

    private ServiceProvider BuildProvider()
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
        services.AddScoped<IUserContext>(_ => new FixedUserContext(Guid.NewGuid()));
        services.AddSingleton<IClock, SystemClock>();
        services.AddLogging();
        services.AddPlatformInfrastructure(configuration);

        return services.BuildServiceProvider();
    }

    private static ICostBudgetPlatformGateway Resolve(ServiceProvider provider, TenantId tenant)
    {
        var scope = provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenant);
        return scope.ServiceProvider.GetRequiredService<ICostBudgetPlatformGateway>();
    }

    private static async Task<string> AllocateAsync(
        ServiceProvider provider,
        NpgsqlConnection connection,
        TenantId tenant,
        Guid budgetId)
    {
        await using var transaction = await connection.BeginTransactionAsync();
        await SetTenantAsync(connection, transaction, tenant);

        var gateway = Resolve(provider, tenant);
        var number = await gateway.AllocateBudgetNumberAsync(
            connection, transaction, budgetId, CancellationToken.None);

        await transaction.CommitAsync();
        return number;
    }

    private async Task<NpgsqlConnection> OpenForTenantAsync(TenantId tenant)
    {
        var connection = new NpgsqlConnection(fixture.AppBuilder().ConnectionString);
        await connection.OpenAsync();

        await using var setTenant = connection.CreateCommand();
        setTenant.CommandText = "SELECT set_config('app.tenant_id', @tenant, false);";
        setTenant.Parameters.AddWithValue("tenant", tenant.Value.ToString());
        await setTenant.ExecuteNonQueryAsync();

        return connection;
    }

    private static async Task SetTenantAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        TenantId tenant)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT set_config('app.tenant_id', @tenant, true);";
        command.Parameters.AddWithValue("tenant", tenant.Value.ToString());
        await command.ExecuteNonQueryAsync();
    }

    private sealed class FixedUserContext(Guid userId) : IUserContext
    {
        public Guid? UserId { get; } = userId;

        public bool IsAuthenticated => true;
    }
}
