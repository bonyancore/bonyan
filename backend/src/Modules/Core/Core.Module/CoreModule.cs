using Construction.Modules;
using Construction.Core.Api;
using Construction.Core.Contracts;
using Construction.Core.Infrastructure;
using Construction.Core.Infrastructure.Persistence;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Construction.Core;

public sealed class CoreModule : IModule
{
    public string Code => "core";

    public IReadOnlyCollection<PermissionDefinition> Permissions =>
    [
        new(CorePermissions.ZoneView, "View project zones"),
        new(CorePermissions.ZoneManage, "Create, rename, move, and archive project zones"),
    ];

    public IReadOnlyCollection<MigrationInfo> Migrations =>
    [
        new(CoreDbContext.Schema, typeof(CoreDbContext))
    ];

    public void AddServices(IServiceCollection services, IConfiguration config)
    {
        services.AddCoreInfrastructure(config);
    }

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        app.MapCoreEndpoints();
    }
}

