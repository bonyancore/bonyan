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
        new(CorePermissions.PartyView, "View parties"),
        new(CorePermissions.PartyCreate, "Create parties"),
        new(CorePermissions.PartyManage, "Manage party details, roles, identifiers, contacts and lifecycle"),
        new(CorePermissions.PartyApprove, "Approve or reject parties"),
        new(CorePermissions.PartyBlock, "Block parties"),
        new(CorePermissions.PartyRequestBlock, "Ask for a party to be blocked"),
        new(CorePermissions.PartyMerge, "Merge parties and review duplicates"),
        new(CorePermissions.PartyBankView, "View party bank account numbers unmasked"),
        new(CorePermissions.ZoneView, "View project zones"),
        new(CorePermissions.ZoneManage, "Create, rename, move, and archive project zones"),
        new(CorePermissions.ProjectView, "View core projects"),
        new(CorePermissions.ProjectCreate, "Create core projects"),
        new(CorePermissions.ProjectManage, "Manage core project lifecycle and details"),
        new(CorePermissions.ProjectActivateOverride, "Activate a project with open readiness blockers"),
        new(CorePermissions.ProjectClose, "Begin closing and close core projects"),
        new(CorePermissions.ProjectReopen, "Reopen closed core projects"),
        new(CorePermissions.CostVisibilityView, "View contract values, payment terms, credit limits, ratings and exchange rates"),
        new(CorePermissions.TradeView, "View the trade library"),
        new(CorePermissions.TradeManage, "Create and edit the trade library"),
        new(CorePermissions.TemplateView, "View trade templates"),
        new(CorePermissions.TemplateApply, "Apply a trade template to a project"),
        new(CorePermissions.TemplateManage, "Create and edit trade templates"),
        new(CorePermissions.SeedRun, "Seed the tenant's reference data"),
        new(CorePermissions.WorkPackageView, "View core work packages"),
        new(CorePermissions.WorkPackageManage, "Create and manage core work packages"),
        new(CorePermissions.UnitView, "View units of measure and run conversions"),
        new(CorePermissions.UnitManage, "Create, update, deactivate and convert units of measure"),
        new(CorePermissions.CostCodeView, "View cost codes"),
        new(CorePermissions.CostCodeManage, "Create, update and deactivate cost codes"),
        new(CorePermissions.MaterialView, "View materials"),
        new(CorePermissions.MaterialCreate, "Propose new materials"),
        new(CorePermissions.MaterialManage, "Update materials, aliases and alternatives"),
        new(CorePermissions.MaterialManageCatalog, "Manage material categories and attributes"),
        new(CorePermissions.MaterialApprove, "Approve or reject materials"),
        new(CorePermissions.MaterialMerge, "Merge duplicate materials"),
        new(CorePermissions.UnitImport, "Import units of measure from a file"),
        new(CorePermissions.CostCodeImport, "Import cost codes from a file"),
        new(CorePermissions.PartyImport, "Import parties from a file"),
        new(CorePermissions.MaterialImport, "Import materials from a file"),
        new(CorePermissions.TradeImport, "Import trades from a file"),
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

