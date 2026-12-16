extern alias WorkerHost;

using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Modules;
using Construction.Platform.Infrastructure.Entitlements;
using Construction.Platform.Infrastructure.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Construction.Api.Tests;

/// <summary>
/// PLT-110 startup verification: every mapped non-OpenAPI HTTP route endpoint must declare
/// <see cref="ModuleCodeEndpointMetadata"/> so <c>EntitlementGateMiddleware</c> can never silently skip a route.
/// </summary>
public sealed class EndpointModuleCodeStartupTests
{
    private static WebApplicationFactory<Program> CreateFactory() =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:Default"] = "Host=localhost;Database=construction;Username=app;Password=app_dev_pw"
                });
            });
        });

    [Fact]
    public void AllNonOpenApiRouteEndpoints_MustDeclareModuleCodeEndpointMetadata()
    {
        using var factory = CreateFactory();
        var dataSource = factory.Services.GetRequiredService<EndpointDataSource>();
        var routeEndpoints = dataSource.Endpoints.OfType<RouteEndpoint>().ToList();

        Assert.NotEmpty(routeEndpoints);

        var missing = new List<string>();
        foreach (var endpoint in routeEndpoints)
        {
            var pattern = endpoint.RoutePattern.RawText ?? string.Empty;

            // Only OpenAPI document endpoint is exempt
            if (pattern.StartsWith("/openapi/", StringComparison.OrdinalIgnoreCase)
                || pattern.StartsWith("openapi/", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var meta = endpoint.Metadata.GetMetadata<ModuleCodeEndpointMetadata>();
            if (meta is null || string.IsNullOrWhiteSpace(meta.ModuleCode))
            {
                missing.Add($"{endpoint.DisplayName} ({pattern})");
            }
        }

        Assert.True(
            missing.Count == 0,
            $"Route endpoints missing ModuleCodeEndpointMetadata:{Environment.NewLine}{string.Join(Environment.NewLine, missing)}");
    }

    [Fact]
    public void EntitlementsMeEndpoint_IsMappedUnderPlatformModule_AndRequiresAuthenticationOnly()
    {
        using var factory = CreateFactory();
        var dataSource = factory.Services.GetRequiredService<EndpointDataSource>();

        var meEndpoint = dataSource.Endpoints
            .OfType<RouteEndpoint>()
            .SingleOrDefault(e => string.Equals(
                e.RoutePattern.RawText,
                "/api/v1/platform/entitlements/me",
                StringComparison.OrdinalIgnoreCase));

        Assert.NotNull(meEndpoint);

        var moduleMeta = meEndpoint!.Metadata.GetMetadata<ModuleCodeEndpointMetadata>();
        Assert.NotNull(moduleMeta);
        Assert.Equal("platform", moduleMeta!.ModuleCode);

        var authorizeData = meEndpoint.Metadata.GetOrderedMetadata<IAuthorizeData>();
        Assert.NotEmpty(authorizeData);
        // Must NOT require platform.entitlement.read so any authenticated tenant user can load navigation
        Assert.All(authorizeData, a => Assert.Null(a.Policy));
    }

    [Fact]
    public void WorkerHost_AllRegisteredEventConsumersAndJobs_DeclareValidRelease1ModuleCodes()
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

        using var sp = services.BuildServiceProvider();

        var consumers = EventConsumerModuleCodeValidator.ValidateRegisteredConsumers(services, sp);
        Assert.Contains(consumers, c => c.ConsumerType == typeof(WorkerHost::Construction.Worker.Integration.ProjectCreatedMembershipHandler) && c.ModuleCode == "platform");
        Assert.Contains(consumers, c => c.ConsumerType == typeof(SensitivePermissionGrantedNotificationHandler) && c.ModuleCode == "platform");
        Assert.Contains(consumers, c => c.ConsumerType.Name == "ApprovalOutcomeConsumer" && c.ModuleCode == "procurement");
        Assert.Contains(consumers, c => c.ConsumerType.Name == "SupplierInvoiceMatchedConsumer" && c.ModuleCode == "cash");
        Assert.Contains(consumers, c => c.ConsumerType.Name == "SupplierInvoicePostedConsumer" && c.ModuleCode == "cash");
        Assert.Contains(consumers, c => c.ConsumerType.Name == "SupplierInvoiceDisputedConsumer" && c.ModuleCode == "cash");

        var jobs = EventConsumerModuleCodeValidator.ValidateRegisteredJobs(sp);
        Assert.True(jobs.Count >= 4);
        Assert.Contains(jobs, j => j.ModuleCode == "platform");
        Assert.Contains(jobs, j => j.JobType.Name == "ExceptionEvaluationJob" && j.ModuleCode == "reporting_basic");
        Assert.Contains(jobs, j => j.JobType.Name == "CashForecastRefreshJob" && j.ModuleCode == "cash");
        Assert.Contains(jobs, j => j.JobType.Name == "CashForecastDirtyRefreshJob" && j.ModuleCode == "cash");
    }

    [Fact]
    public void ApiHost_RegisteredTestConsumer_DeclaresPlatformModuleCode()
    {
        using var factory = CreateFactory();
        using var scope = factory.Services.CreateScope();
        var consumer = scope.ServiceProvider.GetRequiredService<TestConsumer>();
        Assert.Equal("platform", consumer.ModuleCode);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void EventConsumerValidator_Throws_WhenModuleCodeIsMissingOrBlank(string? invalidModuleCode)
    {
        var services = new ServiceCollection();
        services.AddSingleton<IEventHandler<DummyEvent>>(_ => new ConfigurableTestConsumer(invalidModuleCode!));
        using var sp = services.BuildServiceProvider();

        var ex = Assert.Throws<InvalidOperationException>(() =>
            EventConsumerModuleCodeValidator.ValidateRegisteredConsumers(services, sp));
        Assert.Contains("null, empty, or whitespace", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void EventConsumerValidator_Throws_WhenModuleCodeDoesNotExistInCatalog()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IEventHandler<DummyEvent>>(_ => new ConfigurableTestConsumer("nonexistent_module"));
        using var sp = services.BuildServiceProvider();

        var ex = Assert.Throws<InvalidOperationException>(() =>
            EventConsumerModuleCodeValidator.ValidateRegisteredConsumers(services, sp));
        Assert.Contains("does not exist in Release1ModuleCatalog", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    private sealed record DummyEvent(string Value);

    private sealed class ConfigurableTestConsumer(string moduleCode) : IEventHandler<DummyEvent>
    {
        public string ModuleCode => moduleCode;
        public Task HandleAsync(EventEnvelope<DummyEvent> envelope, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }
}
