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
        new(CorePermissions.ProjectView),
        new(CorePermissions.ProjectCreate),
        new(CorePermissions.ProjectManage),
        new(CorePermissions.ProjectClose),
        new(CorePermissions.ProjectReopen),
        new(CorePermissions.WorkPackageView),
        new(CorePermissions.WorkPackageManage),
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

