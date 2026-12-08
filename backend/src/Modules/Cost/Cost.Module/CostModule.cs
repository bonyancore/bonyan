using Construction.Cost.Api;
using Construction.Cost.Contracts;
using Construction.Cost.Infrastructure;
using Construction.Cost.Infrastructure.Persistence;
using Construction.Modules;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Construction.Cost;

public sealed class CostModule : IModule
{
    public string Code => ModuleInfo.Code;

    public IReadOnlyCollection<PermissionDefinition> Permissions =>
    [
        new(CostPermissions.BudgetView, "View project budgets and their lines"),
        new(CostPermissions.BudgetCreate, "Create a budget draft for a project"),
        new(CostPermissions.BudgetUpdate, "Edit the lines and totals of a budget draft"),
        new(CostPermissions.BudgetSubmit, "Submit a budget draft for approval"),
        new(CostPermissions.BudgetCancel, "Cancel a budget draft"),
        new(CostPermissions.BudgetApprove, "Approve or reject a submitted budget"),
        new(CostPermissions.BudgetImport, "Import budget lines from a spreadsheet"),
        new(CostPermissions.BudgetViewAmounts, "See the money on a budget (amounts are hidden without it)"),
        new(CostPermissions.PeriodView, "View project cost periods"),
        new(CostPermissions.PeriodPrepare, "Prepare a cost period for closing"),
        new(CostPermissions.PeriodClose, "Close a prepared cost period"),
        new(CostPermissions.PeriodReopen, "Reopen a closed cost period with a reason"),
    ];

    public IReadOnlyCollection<MigrationInfo> Migrations =>
    [
        new(CostDbContext.Schema, typeof(CostDbContext))
    ];

    public void AddServices(IServiceCollection services, IConfiguration config)
    {
        services.AddCostInfrastructure(config);
    }

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        app.MapCostEndpoints();
    }
}
