using Construction.Cost.Api;
using Construction.Cost.Contracts;
using Construction.Cost.Infrastructure;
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
    ];

    /// <summary>
    /// The Cost persistence slice of CST-201 adds <c>CostDbContext</c> and its schema here.
    /// </summary>
    public IReadOnlyCollection<MigrationInfo> Migrations => [];

    public void AddServices(IServiceCollection services, IConfiguration config)
    {
        services.AddCostInfrastructure(config);
    }

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        app.MapCostEndpoints();
    }
}
