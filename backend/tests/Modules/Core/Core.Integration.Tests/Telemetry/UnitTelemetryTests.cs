using System.Collections.Concurrent;
using System.Diagnostics.Metrics;
using Construction.Core.Contracts.Dtos;
using Construction.Core.Core.Application.Ports;
using Construction.Core.Core.Domain.Units;
using Construction.Core.Infrastructure;
using Construction.Core.Infrastructure.Persistence;
using Construction.Core.Integration.Tests.Persistence;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Kernel.Users;
using Construction.Persistence.Tenancy;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Construction.Core.Integration.Tests.Telemetry;

/// <summary>
/// Verifies that the unit service actually emits the logs and metrics the DoD asks for.
/// These are behavioural assertions on the emitted signal, not on the code shape: if a log
/// statement is removed or a counter stops firing, these tests fail.
/// </summary>
[Trait("Category", "Integration")]
public sealed class UnitTelemetryTests(CorePostgresFixture fixture) : IClassFixture<CorePostgresFixture>
{
    private ServiceProvider BuildProvider(CapturingLoggerProvider loggerProvider)
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = fixture.AppConnectionString
            })
            .Build();

        var services = new ServiceCollection();
        services.AddScoped<SettableTenantContext>();
        services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<SettableTenantContext>());
        services.AddScoped<ITenantSetter>(sp => sp.GetRequiredService<SettableTenantContext>());
        services.AddScoped<IUserContext>(_ => new TelemetryFixedUserContext(Guid.NewGuid()));
        services.AddSingleton<IClock, SystemClock>();
        services.AddLogging(b => b.AddProvider(loggerProvider));
        services.AddCoreInfrastructure(config);

        return services.BuildServiceProvider();
    }

    private static CreateUnitRequest NewUnitRequest(string code, string dimension = UnitDimensions.Mass) =>
        new(
            Code: code,
            NameAr: $"وحدة {code}",
            NameEn: $"Unit {code}",
            Dimension: dimension,
            SortOrder: 1,
            QuantityDecimals: 2,
            BaseUnitCode: null,
            ToBaseFactor: null,
            SymbolAr: null,
            SymbolEn: null);

    [DockerFact]
    public async Task CreateUnit_EmitsInformationLog_AndIncrementsCounter()
    {
        var loggerProvider = new CapturingLoggerProvider();
        await using var provider = BuildProvider(loggerProvider);

        var tenantId = TenantId.New();
        var code = $"tlm{Guid.NewGuid():N}"[..10];

        var captured = new ConcurrentBag<(string Name, long Value)>();
        using var listener = new MeterListener
        {
            InstrumentPublished = (instrument, l) =>
            {
                if (instrument.Meter.Name == "Construction.Core")
                {
                    l.EnableMeasurementEvents(instrument);
                }
            }
        };
        listener.SetMeasurementEventCallback<long>((instrument, value, _, _) =>
            captured.Add((instrument.Name, value)));
        listener.Start();

        using (var scope = provider.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenantId);
            var service = scope.ServiceProvider.GetRequiredService<IUnitService>();

            var result = await service.CreateAsync(Guid.NewGuid(), NewUnitRequest(code));

            Assert.True(result.IsSuccess);
        }

        Assert.Contains(
            loggerProvider.Entries,
            e => e.Level == LogLevel.Information &&
                 e.Message.Contains(code, StringComparison.Ordinal));

        Assert.Contains(captured, m => m.Name == "core.units.created" && m.Value == 1);
    }

    [DockerFact]
    public async Task AddConversion_EmitsInformationLog_AndIncrementsCounter()
    {
        var loggerProvider = new CapturingLoggerProvider();
        await using var provider = BuildProvider(loggerProvider);

        var tenantId = TenantId.New();
        var baseCode = $"tlm{Guid.NewGuid():N}"[..10];
        var childCode = $"tlm{Guid.NewGuid():N}"[..10];

        using (var scope = provider.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenantId);
            var service = scope.ServiceProvider.GetRequiredService<IUnitService>();

            var baseUnit = await service.CreateAsync(Guid.NewGuid(), NewUnitRequest(baseCode));
            Assert.True(baseUnit.IsSuccess);

            var childUnit = await service.CreateAsync(
                Guid.NewGuid(),
                NewUnitRequest(childCode) with { BaseUnitCode = baseCode, ToBaseFactor = 50m });
            Assert.True(childUnit.IsSuccess);
        }

        var captured = new ConcurrentBag<(string Name, long Value)>();
        using var listener = new MeterListener
        {
            InstrumentPublished = (instrument, l) =>
            {
                if (instrument.Meter.Name == "Construction.Core")
                {
                    l.EnableMeasurementEvents(instrument);
                }
            }
        };
        listener.SetMeasurementEventCallback<long>((instrument, value, _, _) =>
            captured.Add((instrument.Name, value)));
        listener.Start();

        using (var scope = provider.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenantId);
            var service = scope.ServiceProvider.GetRequiredService<IUnitService>();

            var result = await service.AddConversionAsync(
                Guid.NewGuid(),
                new CreateUnitConversionRequest(
                    FromUnitCode: childCode,
                    ToUnitCode: baseCode,
                    Factor: 0.02m,
                    Kind: UnitConversionKinds.Pack,
                    MaterialId: null,
                    Note: null));

            Assert.True(result.IsSuccess);
        }

        Assert.Contains(
            loggerProvider.Entries,
            e => e.Level == LogLevel.Information &&
                 e.Message.Contains("Added conversion", StringComparison.Ordinal));

        Assert.Contains(captured, m => m.Name == "core.unit_conversions.added" && m.Value == 1);
    }

    [DockerFact]
    public async Task RetireUnitInUse_EmitsWarningLog_AndIncrementsRefusalCounter()
    {
        var loggerProvider = new CapturingLoggerProvider();
        await using var provider = BuildProvider(loggerProvider);

        var tenantId = TenantId.New();
        var unitCode = $"tlm{Guid.NewGuid():N}"[..10];
        Guid unitId;

        using (var scope = provider.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenantId);
            var service = scope.ServiceProvider.GetRequiredService<IUnitService>();
            var created = await service.CreateAsync(Guid.NewGuid(), NewUnitRequest(unitCode));
            Assert.True(created.IsSuccess);
            unitId = created.Value.Id;
        }

        // A work package that references the unit blocks retirement.
        using (var scope = provider.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenantId);
            var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            var project = await SeedProjectAsync(db, tenantId);
            await SeedWorkPackageReferencingUnitAsync(db, tenantId, project.Id, unitCode);
        }

        var captured = new ConcurrentBag<(string Name, long Value)>();
        using var listener = new MeterListener
        {
            InstrumentPublished = (instrument, l) =>
            {
                if (instrument.Meter.Name == "Construction.Core")
                {
                    l.EnableMeasurementEvents(instrument);
                }
            }
        };
        listener.SetMeasurementEventCallback<long>((instrument, value, _, _) =>
            captured.Add((instrument.Name, value)));
        listener.Start();

        using (var scope = provider.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenantId);
            var service = scope.ServiceProvider.GetRequiredService<IUnitService>();

            var result = await service.DeactivateAsync(unitId);

            Assert.True(result.IsFailure);
            Assert.Equal("core.unit_in_use", result.Error.Code);
        }

        Assert.Contains(
            loggerProvider.Entries,
            e => e.Level == LogLevel.Warning &&
                 e.Message.Contains("Refused to retire unit", StringComparison.Ordinal));

        Assert.Contains(captured, m => m.Name == "core.units.retire_refused_in_use" && m.Value == 1);
    }

    private static async Task<Construction.Core.Core.Domain.Projects.Project> SeedProjectAsync(
        CoreDbContext db, TenantId tenantId)
    {
        var clientParty = TestParties.New(tenantId);
        db.Parties.Add(clientParty);
        await db.SaveChangesAsync();
        var project = Construction.Core.Core.Domain.Projects.Project.Create(
            Guid.NewGuid(),
            tenantId,
            $"PRJ-TLM-{Guid.NewGuid():N}"[..16],
            "مشروع قياس",
            Construction.Core.Core.Domain.Projects.ProjectType.Infrastructure,
            "USD",
            clientPartyId: clientParty.Id,
            plannedStartDate: DateOnly.FromDateTime(DateTime.Today),
            plannedEndDate: DateOnly.FromDateTime(DateTime.Today.AddDays(30)));
        project.CreatedAt = DateTime.UtcNow;
        project.UpdatedAt = DateTime.UtcNow;

        db.Projects.Add(project);
        await db.SaveChangesAsync();
        return project;
    }

    private static async Task SeedWorkPackageReferencingUnitAsync(
        CoreDbContext db, TenantId tenantId, Guid projectId, string unitCode)
    {
        var workPackage = Construction.Core.Core.Domain.WorkPackages.WorkPackage.Create(
            Guid.NewGuid(),
            tenantId,
            projectId,
            Construction.Core.Core.Domain.Projects.ProjectStatus.Setup,
            Guid.NewGuid(),
            $"WP-TLM-{Guid.NewGuid():N}"[..16],
            "بند قياس",
            "Telemetry Work Package",
            Construction.Core.Core.Domain.WorkPackages.ProgressMethod.Quantity,
            isTimeRelated: false,
            zoneId: null,
            parentId: null,
            defaultUnitCode: unitCode,
            responsibleUserId: null);
        workPackage.CreatedAt = DateTime.UtcNow;
        workPackage.UpdatedAt = DateTime.UtcNow;

        db.WorkPackages.Add(workPackage);
        await db.SaveChangesAsync();
    }
}
