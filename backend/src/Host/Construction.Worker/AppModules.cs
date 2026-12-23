using Construction.Core;
using Construction.Core.Contracts.Events;
using Construction.Messaging;
using Construction.Modules;
using Construction.Platform;
using Construction.Platform.Infrastructure;
using Construction.Platform.Infrastructure.Jobs.Runner;
using Construction.Platform.Contracts.Jobs;
using Construction.Cash;
using Construction.Cost;
using Construction.Procurement;
using Construction.Planning;
using Construction.Reporting;
using Construction.Docs;
using Construction.Contracts.Module;
using Construction.Closeout;
using Construction.Worker.Integration;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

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
        services.AddModule<PlanningModule>(config);
        services.AddModule<CashModule>(config);
        services.AddModule<ReportingModule>(config);
        services.AddModule<DocsModule>(config);
        services.AddModule<ContractsModule>(config);
        services.AddModule<CloseoutModule>(config);

        var modules = PlatformInfrastructureRegistration.BindModuleOptions(config);
        if (modules.Platform)
        {
            services.AddPlatformWorkerJobs(config, allowInMemoryStores);
            services.TryAddEnumerable(ServiceDescriptor.Singleton<
                IEventHandler<ProjectCreatedV1>,
                ProjectCreatedMembershipHandler>());
            services.AddHostedService<JobSchedulerHostedService>();
            services.AddHostedService<OutboxDispatcherHostedService>();
        }

        if (modules.Cash)
        {
            services.AddSingleton<IJob, CashForecastRefreshJob>();
            services.AddSingleton<IJob, CashForecastDirtyRefreshJob>();
        }

        return services;
    }
}
