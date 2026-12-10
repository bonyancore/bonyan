using Construction.Cost.Infrastructure;
using Construction.Cost.Infrastructure.Persistence;
using Construction.Core.Infrastructure;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Kernel.Users;
using Construction.Messaging;
using Construction.Persistence.Tenancy;
using Construction.Planning.Contracts.Events;
using Construction.Platform.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace Construction.Cost.Integration.Tests.EarnedValue;

public sealed class ProgressVerifiedConsumerTests(CostPostgresFixture fixture)
    : IClassFixture<CostPostgresFixture>
{
    [DockerFact]
    public async Task Real_verified_progress_event_is_idempotent_and_tenant_isolated_in_postgres()
    {
        var tenant = TenantId.New();
        var references = await fixture.SeedCoreReferencesAsync(tenant);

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

        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenant);

        var payload = new ProgressVerifiedV1(
            ProgressRecordId: Guid.CreateVersion7(),
            Version: 1,
            WorkPackageId: references.WorkPackageId,
            ActivityId: Guid.CreateVersion7(),
            ZoneId: null,
            EntryDate: new DateOnly(2026, 12, 1),
            VerifiedQty: null,
            VerifiedCumulativeQty: null,
            UnitCode: null,
            ActivityPctVerified: 40m,
            WpPctVerified: 40m,
            ProjectPctVerified: 40m,
            WeightBasis: "budget",
            AsOfDate: new DateOnly(2026, 12, 1),
            VerifiedBy: Guid.CreateVersion7(),
            SelfVerified: false,
            AutoVerified: false,
            SupersedesProgressRecordId: null);
        var envelope = EventEnvelope<ProgressVerifiedV1>.Create(
            payload,
            tenant.Value,
            projectId: references.ProjectId,
            occurredAt: new DateTimeOffset(2026, 12, 8, 12, 0, 0, TimeSpan.Zero));
        var consumer = scope.ServiceProvider.GetRequiredService<IEventHandler<ProgressVerifiedV1>>();

        await consumer.HandleAsync(envelope);
        await consumer.HandleAsync(envelope);

        var db = scope.ServiceProvider.GetRequiredService<CostDbContext>();
        var projected = await db.VerifiedProgressPoints.AsNoTracking()
            .SingleAsync(x => x.EventId == envelope.EventId);
        Assert.Equal(references.ProjectId, projected.ProjectId);
        Assert.Equal(references.WorkPackageId, projected.WorkPackageId);
        Assert.Equal(40m, projected.Percentage);
        Assert.Equal(new DateOnly(2026, 12, 1), projected.AsOfDate);

        var otherTenant = TenantId.New();
        await using var connection = new NpgsqlConnection(fixture.AppBuilder().ConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();

        await using (var setTenant = connection.CreateCommand())
        {
            setTenant.Transaction = transaction;
            setTenant.CommandText = "SELECT set_config('app.tenant_id', @tenantId, true);";
            setTenant.Parameters.AddWithValue("tenantId", otherTenant.Value.ToString());
            await setTenant.ExecuteNonQueryAsync();
        }

        await using var query = connection.CreateCommand();
        query.Transaction = transaction;
        query.CommandText = "SELECT count(*) FROM cost.wp_progress_points WHERE event_id = @eventId;";
        query.Parameters.AddWithValue("eventId", envelope.EventId);
        Assert.Equal(0L, (long)(await query.ExecuteScalarAsync() ?? -1L));
        await transaction.RollbackAsync();
    }

    private sealed class AnonymousUserContext : IUserContext
    {
        public Guid? UserId => null;

        public bool IsAuthenticated => false;
    }
}
