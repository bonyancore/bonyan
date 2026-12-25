using Construction.Core;
using Construction.Core.Contracts.Events;
using Construction.Kernel.Tenancy;
using Construction.Kernel.Users;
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
    /// <summary>
    /// Production Worker host service registration entry point: registers ambient tenant and actor
    /// contexts (<see cref="AsyncLocalTenantContext"/>, <see cref="AsyncLocalUserContext"/>) before
    /// wiring all modules and worker jobs.
    /// </summary>
    public static IServiceCollection AddWorkerHostServices(
        this IServiceCollection services,
        IConfiguration config,
        bool allowInMemoryStores)
    {
        // Routing services are required by AddAuthorization (registered by PlatformModule)
        // even though the worker has no HTTP endpoints.
        services.AddRouting();

        // Ambient tenant is set per job/message by JobRunner and OutboxDispatcher; default fails closed.
        services.AddSingleton<AsyncLocalTenantContext>();
        services.AddSingleton<ITenantContext>(sp => sp.GetRequiredService<AsyncLocalTenantContext>());
        services.AddSingleton<ITenantSetter>(sp => sp.GetRequiredService<AsyncLocalTenantContext>());

        // PLT-114 / D5: Ambient actor is set from trusted event envelopes by OutboxDispatcher and
        // explicitly cleared to system scope by JobRunner; default fails closed (unauthenticated).
        services.AddSingleton<AsyncLocalUserContext>();
        services.AddSingleton<IUserContext>(sp => sp.GetRequiredService<AsyncLocalUserContext>());
        services.AddSingleton<IUserContextSetter>(sp => sp.GetRequiredService<AsyncLocalUserContext>());

        return services.AddAppModules(config, allowInMemoryStores);
    }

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
