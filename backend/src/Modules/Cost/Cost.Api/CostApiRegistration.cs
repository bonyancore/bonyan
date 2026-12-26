using Construction.Cost.Contracts;
using Construction.Modules;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;

namespace Construction.Cost.Api;

public static class CostApiRegistration
{
    public static IEndpointRouteBuilder MapCostEndpoints(this IEndpointRouteBuilder app)
    {
        _ = app.MapGroup("/api/v1/cost").WithMetadata(new ModuleCodeEndpointMetadata(ModuleInfo.Code));

        app.MapBudgetEndpoints();
        app.MapBudgetTransferEndpoints();
        app.MapPeriodEndpoints();
        app.MapLedgerEndpoints();
        app.MapPostingSuspenseEndpoints();
        app.MapEarnedValueEndpoints();
        app.MapFinancialsEndpoints();

        return app;
    }
}
