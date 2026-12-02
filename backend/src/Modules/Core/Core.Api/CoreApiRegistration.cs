using Microsoft.AspNetCore.Routing;

namespace Construction.Core.Api;

public static class CoreApiRegistration
{
    public static IEndpointRouteBuilder MapCoreEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapZoneEndpoints();
        return app;
    }
}
