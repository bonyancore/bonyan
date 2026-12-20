using Construction.Modules;
using Construction.Reporting.Api;
using Construction.Reporting.Contracts;
using Construction.Reporting.Infrastructure;
using Construction.Reporting.Infrastructure.Persistence;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Construction.Reporting;

public sealed class ReportingModule : IModule
{
    public string Code => ModuleInfo.Code;

    public IReadOnlyCollection<PermissionDefinition> Permissions =>
    [
        new(ReportingPermissions.DashboardView, "View the project dashboard"),
        new(ReportingPermissions.DashboardViewCost, "See cost figures on reports"),
        new(ReportingPermissions.ScorecardView, "View the trade scorecard"),
        new(ReportingPermissions.ExceptionView, "View reporting exceptions"),
        new(ReportingPermissions.ExceptionAcknowledge, "Acknowledge and snooze reporting exceptions"),
        new(ReportingPermissions.ExceptionDismiss, "Dismiss reporting exceptions"),
        new(ReportingPermissions.ExceptionRuleManage, "Manage exception rule thresholds and overrides"),
        new(ReportingPermissions.ApprovalBacklogView, "View the pending approval backlog"),
        new(ReportingPermissions.PortfolioView, "View the company portfolio")
    ];

    public IReadOnlyCollection<MigrationInfo> Migrations =>
    [
        new(ReportingDbContext.Schema, typeof(ReportingDbContext))
    ];

    public void AddServices(IServiceCollection services, IConfiguration config) =>
        services.AddReportingInfrastructure(config);

    public void MapEndpoints(IEndpointRouteBuilder app) => app.MapReportingApi();
}
