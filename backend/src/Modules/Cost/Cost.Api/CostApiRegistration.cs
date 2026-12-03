using Construction.Cost.Contracts;
using Construction.Modules;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;

namespace Construction.Cost.Api;

public static class CostApiRegistration
{
    public static IEndpointRouteBuilder MapCostEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/cost").WithMetadata(new ModuleCodeEndpointMetadata(ModuleInfo.Code));
        _ = group;
        return app;
    }
}
