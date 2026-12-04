using Construction.Modules;
using Construction.Planning.Api;
using Construction.Planning.Contracts;
using Construction.Planning.Infrastructure;
using Construction.Planning.Infrastructure.Persistence;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Construction.Planning;

public sealed class PlanningModule : IModule
{
    public string Code => ModuleInfo.Code;

    public IReadOnlyCollection<PermissionDefinition> Permissions =>
    [
        new(PlanningPermissions.ScheduleView, "View the project schedule and activities"),
        new(PlanningPermissions.ScheduleManage, "Create and edit a project schedule"),
        new(PlanningPermissions.ActivityView, "View planning activities"),
        new(PlanningPermissions.ActivityManage, "Create, edit and remove planning activities")
    ];

    public IReadOnlyCollection<MigrationInfo> Migrations =>
    [
        new(PlanningDbContext.Schema, typeof(PlanningDbContext))
    ];

    public void AddServices(IServiceCollection services, IConfiguration config) =>
        services.AddPlanningInfrastructure(config);

    public void MapEndpoints(IEndpointRouteBuilder app) =>
        app.MapPlanningApi();
}
