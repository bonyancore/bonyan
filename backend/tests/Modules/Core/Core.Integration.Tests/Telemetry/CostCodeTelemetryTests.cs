using System.Collections.Concurrent;
using System.Diagnostics.Metrics;
using Construction.Core.Contracts;
using Construction.Core.Contracts.Dtos;
using Construction.Core.Contracts.Queries;
using Construction.Core.Core.Application.Ports;
using Construction.Core.Core.Domain.CostCodes;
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
/// Verifies that the cost code service and directory emit the logs and metrics the DoD asks for.
/// </summary>
[Trait("Category", "Integration")]
public sealed class CostCodeTelemetryTests(CorePostgresFixture fixture) : IClassFixture<CorePostgresFixture>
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

    [DockerFact]
    public async Task CreateCostCode_EmitsInformationLog_AndIncrementsCounter()
    {
        var loggerProvider = new CapturingLoggerProvider();
        await using var provider = BuildProvider(loggerProvider);

        var tenantId = TenantId.New();
        var code = $"9{Guid.NewGuid():N}"[..6];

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
            var service = scope.ServiceProvider.GetRequiredService<ICostCodeService>();

            var result = await service.CreateAsync(
                Guid.NewGuid(),
                new CreateCostCodeRequest(
                    Code: code,
                    NameAr: $"بند {code}",
                    NameEn: $"Cost code {code}",
                    ParentId: null,
                    IsPostable: true,
                    Category: CostCodeCategories.Material,
                    TradeId: null,
                    DefaultUnitCode: null,
                    SortOrder: 1));

            Assert.True(result.IsSuccess);
        }

        Assert.Contains(
            loggerProvider.Entries,
            e => e.Level == LogLevel.Information &&
                 e.Message.Contains(code, StringComparison.Ordinal));

        Assert.Contains(captured, m => m.Name == "core.cost_codes.created" && m.Value == 1);
    }

    [DockerFact]
    public async Task Directory_RejectingGroupingNode_IncrementsRejectionCounter()
    {
        var loggerProvider = new CapturingLoggerProvider();
        await using var provider = BuildProvider(loggerProvider);

        var tenantId = TenantId.New();
        var parentCode = $"8{Guid.NewGuid():N}"[..6];
        Guid parentId;

        using (var scope = provider.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenantId);
            var service = scope.ServiceProvider.GetRequiredService<ICostCodeService>();

            var parent = await service.CreateAsync(
                Guid.NewGuid(),
                new CreateCostCodeRequest(
                    Code: parentCode,
                    NameAr: $"مجموعة {parentCode}",
                    NameEn: $"Group {parentCode}",
                    ParentId: null,
                    IsPostable: true,
                    Category: CostCodeCategories.Material,
                    TradeId: null,
                    DefaultUnitCode: null,
                    SortOrder: 1));
            Assert.True(parent.IsSuccess);
            parentId = parent.Value.Id;

            // Giving the parent a child turns it into a grouping node, which is not postable.
            var child = await service.CreateAsync(
                Guid.NewGuid(),
                new CreateCostCodeRequest(
                    Code: $"{parentCode}.01",
                    NameAr: "بند فرعي",
                    NameEn: "Child code",
                    ParentId: parentId,
                    IsPostable: true,
                    Category: CostCodeCategories.Material,
                    TradeId: null,
                    DefaultUnitCode: null,
                    SortOrder: 1));
            Assert.True(child.IsSuccess);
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
            var directory = scope.ServiceProvider.GetRequiredService<ICostCodeDirectory>();

            var result = await directory.ValidatePostableAsync(parentId);

            Assert.True(result.IsFailure);
            Assert.Equal(CoreErrorCodes.CostCodeIsPostable, result.Error.Code);
        }

        Assert.Contains(captured, m => m.Name == "core.cost_codes.directory_rejections" && m.Value == 1);
    }
}
