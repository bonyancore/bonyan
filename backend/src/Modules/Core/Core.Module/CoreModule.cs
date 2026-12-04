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
        new(CorePermissions.PartyUnblock, "Unblock parties"),
        new(CorePermissions.PartyUnblockOwnerExecutive, "Unblock parties as owner executive"),
        new(CorePermissions.PartyBankAccountManage, "Manage party bank accounts"),
        new(CorePermissions.PartyBankAccountVerify, "Verify or reject party bank accounts"),
        new(CorePermissions.PartyMerge, "Merge parties and review duplicates"),
        new(CorePermissions.ZoneView, "View project zones"),
        new(CorePermissions.ZoneManage, "Create, rename, move, and archive project zones"),
        new(CorePermissions.ProjectView, "View core projects"),
        new(CorePermissions.ProjectCreate, "Create core projects"),
        new(CorePermissions.ProjectManage, "Manage core project lifecycle and details"),
        new(CorePermissions.ProjectClose, "Begin closing and close core projects"),
        new(CorePermissions.ProjectReopen, "Reopen closed core projects"),
        new(CorePermissions.WorkPackageView, "View core work packages"),
        new(CorePermissions.WorkPackageManage, "Create and manage core work packages"),
        new(CorePermissions.UnitView, "View units of measure and run conversions"),
        new(CorePermissions.UnitManage, "Create, update, deactivate and convert units of measure"),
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

