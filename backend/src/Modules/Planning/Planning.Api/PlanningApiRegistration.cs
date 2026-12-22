using Construction.Modules;
using Construction.Planning.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;

namespace Construction.Planning.Api;

public static class PlanningApiRegistration
{
    public static IEndpointRouteBuilder MapPlanningApi(this IEndpointRouteBuilder app)
    {
        _ = app.MapGroup("/api/v1/planning")
            .WithMetadata(new ModuleCodeEndpointMetadata(ModuleInfo.Code));
        app.MapPlanningEndpoints();
        app.MapBaselineEndpoints();
        app.MapDailyReportEndpoints();
        app.MapSiteRequestEndpoints();
        app.MapProgressEntryEndpoints();
        app.MapWorkPackageStageEndpoints();
        app.MapPlanningSettingsEndpoints();
        app.MapProgressCurveEndpoints();
        return app;
    }
}
