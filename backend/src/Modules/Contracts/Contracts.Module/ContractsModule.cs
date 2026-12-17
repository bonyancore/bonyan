using Construction.Contracts.Api;
using Construction.Contracts.Contracts;
using Construction.Contracts.Infrastructure;
using Construction.Contracts.Infrastructure.Persistence;
using Construction.Modules;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Construction.Contracts.Module;

public sealed class ContractsModule : IModule
{
    public string Code => ModuleInfo.Code;

    public IReadOnlyCollection<PermissionDefinition> Permissions =>
    [
        new(ContractsPermissions.ContractView, "View client contracts and versions"),
        new(ContractsPermissions.ContractCreate, "Create draft client contracts"),
        new(ContractsPermissions.ContractUpdate, "Edit draft client contracts and lifecycle transitions"),
        new(ContractsPermissions.ContractSign, "Sign draft client contracts"),
        new(ContractsPermissions.ContractAmend, "Create contract amendment versions"),
        new(ContractsPermissions.ContractTerminate, "Terminate active client contracts"),
        new(ContractsPermissions.BoqView, "View contract BOQ items and hierarchy"),
        new(ContractsPermissions.BoqManage, "Create, update, and delete BOQ items on draft contracts"),
        new(ContractsPermissions.BoqImport, "Import BOQ items from Excel or CSV"),
        new(ContractsPermissions.AmountsView, "View monetary contract values, unit rates, and amounts")
    ];

    public IReadOnlyCollection<MigrationInfo> Migrations =>
    [
        new(ContractsDbContext.Schema, typeof(ContractsDbContext))
    ];

    public void AddServices(IServiceCollection services, IConfiguration config) =>
        services.AddContractsInfrastructure(config);

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var metadata = new ModuleCodeEndpointMetadata(ModuleInfo.Code);
        app.MapContractEndpoints().WithMetadata(metadata);
        app.MapBoqEndpoints().WithMetadata(metadata);
    }
}
