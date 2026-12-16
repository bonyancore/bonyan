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
        new(PlanningPermissions.BaselineView, "View baselines and planned progress"),
        new(PlanningPermissions.BaselineCreate, "Create and refresh a draft baseline"),
        new(PlanningPermissions.BaselineApprove, "Approve a baseline"),
        new(PlanningPermissions.ScheduleManage, "Create and edit a project schedule"),
        new(PlanningPermissions.ActivityView, "View planning activities"),
        new(PlanningPermissions.ActivityManage, "Create, edit and remove planning activities"),
        new(PlanningPermissions.DailyReportCreate, "Create and submit daily reports"),
        new(PlanningPermissions.DailyReportView, "View daily reports"),
        new(PlanningPermissions.DailyReportReview, "Review and return daily reports"),
        new(PlanningPermissions.SiteRequestCreate, "Create and submit site requests"),
        new(PlanningPermissions.SiteRequestView, "View site requests"),
        new(PlanningPermissions.SiteRequestViewAll, "View all site requests in accessible projects"),
        new(PlanningPermissions.SiteRequestConfirm, "Confirm and review site requests"),
        new(PlanningPermissions.ProgressCreate, "Record progress"),
        new(PlanningPermissions.ProgressView, "View progress"),
        new(PlanningPermissions.ProgressVerify, "Verify and reject progress"),
        new(PlanningPermissions.ProgressConfigManage, "Configure work-package progress stages")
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
