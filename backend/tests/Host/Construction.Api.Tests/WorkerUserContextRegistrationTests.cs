extern alias WorkerHost;

using Construction.Kernel.Tenancy;
using Construction.Kernel.Users;
using Construction.Platform.Infrastructure.Jobs.Runner;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Xunit;
using WorkerAppModules = WorkerHost::Construction.Worker.AppModules;

namespace Construction.Api.Tests;

public sealed class WorkerUserContextRegistrationTests
{
    [Fact]
    public void WorkerHost_AddWorkerHostServices_RegistersAsyncLocalUserContext_AsSingletonUserContextAndSetter()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = "Host=localhost;Database=worker_plt114_test;Username=app;Password=test",
                ["Platform:Jobs:Store"] = "InMemory",
                ["Modules:Platform"] = "true",
                ["Identity:JwtSigningKey"] = "WorkerPlt114SigningKeyMustBeAtLeast32BytesLong!"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(config);
        services.AddSingleton<IHostEnvironment>(new StubHostEnvironment("Test"));

        // Boot the ACTUAL Construction.Worker host registration entry point.
        WorkerAppModules.AddWorkerHostServices(services, config, allowInMemoryStores: true);

        using var sp = services.BuildServiceProvider();

        var rootUserContext = sp.GetRequiredService<IUserContext>();
        var rootUserSetter = sp.GetRequiredService<IUserContextSetter>();

        Assert.IsType<AsyncLocalUserContext>(rootUserContext);
        Assert.IsNotType<NullUserContext>(rootUserContext);
        Assert.Same(rootUserContext, rootUserSetter);

        // Verify scoped consumers (e.g., AuditSaveChangesInterceptor, AuditLogSaveChangesInterceptor)
        // observe ambient actor scopes set via IUserContextSetter across child DI scopes.
        var actorId = Guid.NewGuid();
        using (rootUserSetter.BeginScope(actorId))
        {
            using var childScope = sp.CreateScope();
            var scopedUserContext = childScope.ServiceProvider.GetRequiredService<IUserContext>();
            Assert.Same(rootUserContext, scopedUserContext);
            Assert.True(scopedUserContext.IsAuthenticated);
            Assert.Equal(actorId, scopedUserContext.UserId);
        }

        Assert.False(rootUserContext.IsAuthenticated);
        Assert.Null(rootUserContext.UserId);

        // Verify JobRunner and ITenantSetter resolve cleanly without captive-dependency issues.
        Assert.NotNull(sp.GetRequiredService<JobRunner>());
        Assert.IsType<AsyncLocalTenantContext>(sp.GetRequiredService<ITenantContext>());
        Assert.Same(sp.GetRequiredService<ITenantContext>(), sp.GetRequiredService<ITenantSetter>());
    }

    private sealed class StubHostEnvironment(string environmentName) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;
        public string ApplicationName { get; set; } = "Construction.Worker.Tests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}

