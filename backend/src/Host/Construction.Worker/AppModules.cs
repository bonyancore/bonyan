using Construction.Modules;
using Construction.Platform;
using Construction.Platform.Infrastructure;
using Construction.Platform.Infrastructure.Jobs.Runner;
using Construction.Core;
using Construction.Cost;
using Construction.Procurement;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Construction.Worker;

internal static class AppModules
{
    public static IServiceCollection AddAppModules(
        this IServiceCollection services,
        IConfiguration config,
        bool allowInMemoryStores)
    {
        services.AddModule<PlatformModule>(config);
        services.AddModule<ProcurementModule>(config);
        services.AddModule<CoreModule>(config);
        services.AddModule<CostModule>(config);

        var modules = PlatformInfrastructureRegistration.BindModuleOptions(config);
        if (modules.Platform)
        {
            services.AddPlatformWorkerJobs(config, allowInMemoryStores);
            services.AddHostedService<JobSchedulerHostedService>();
            services.AddHostedService<OutboxDispatcherHostedService>();
        }

        return services;
    }
}
