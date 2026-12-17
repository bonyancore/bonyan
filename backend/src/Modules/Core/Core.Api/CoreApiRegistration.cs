using Microsoft.AspNetCore.Routing;

namespace Construction.Core.Api;

public static class CoreApiRegistration
{
    public static IEndpointRouteBuilder MapCoreEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPartyEndpoints();
        app.MapZoneEndpoints();
        app.MapProjectEndpoints();
        app.MapWorkPackageEndpoints();
        app.MapUnitEndpoints();
        app.MapCostCodeEndpoints();
        app.MapTradeEndpoints();
        app.MapMaterialEndpoints();
        app.MapCoreE1Endpoints();
        return app;
    }
}
