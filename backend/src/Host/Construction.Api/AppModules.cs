using Construction.Modules;
using Construction.Core;
using Construction.Cost;
using Construction.Cash;
using Construction.Procurement;
using Construction.Platform;
using Construction.Planning;
using Construction.Reporting;
using Construction.Docs;
using Construction.Contracts.Module;
using Construction.Closeout;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Construction.Api;

public static class AppModules
{
    public static IServiceCollection AddAppModules(this IServiceCollection services, IConfiguration config)
    {
        services.AddModule<PlatformModule>(config);
        services.AddModule<ProcurementModule>(config);
        services.AddModule<CoreModule>(config);
        services.AddModule<CostModule>(config);
        services.AddModule<CashModule>(config);
        services.AddModule<PlanningModule>(config);
        services.AddModule<ReportingModule>(config);
        services.AddModule<DocsModule>(config);
        services.AddModule<ContractsModule>(config);
        services.AddModule<CloseoutModule>(config);
        return services;
    }

    public static IEndpointRouteBuilder MapAppModules(this IEndpointRouteBuilder app)
    {
        app.MapModuleEndpoints();
        return app;
    }
}
