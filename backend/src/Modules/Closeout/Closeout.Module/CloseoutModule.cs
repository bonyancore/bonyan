using Construction.Closeout.Api;
using Construction.Closeout.Contracts;
using Construction.Closeout.Infrastructure;
using Construction.Closeout.Infrastructure.Persistence;
using Construction.Modules;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Construction.Closeout;

public sealed class CloseoutModule : IModule
{
    public string Code => "closeout";

    public IReadOnlyCollection<PermissionDefinition> Permissions =>
    [
        new(CloseoutPermissions.View, "View closeout punch items"),
        new(CloseoutPermissions.Manage, "Raise and close closeout punch items")
    ];

    public IReadOnlyCollection<MigrationInfo> Migrations =>
    [
        new(CloseoutDbContext.Schema, typeof(CloseoutDbContext))
    ];

    public void AddServices(IServiceCollection services, IConfiguration config) =>
        services.AddCloseoutInfrastructure(config);

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        app.MapPunchItemEndpoints();
        app.MapHandoverEndpoints();
    }
}
