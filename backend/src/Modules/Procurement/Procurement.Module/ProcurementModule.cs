using Construction.Modules;
using Construction.Procurement.Infrastructure;
using Construction.Procurement.Infrastructure.Persistence;
using Construction.Procurement.Api;
using Construction.Procurement.Contracts;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Construction.Procurement;

public sealed class ProcurementModule : IModule
{
    public string Code => "procurement";

    public IReadOnlyCollection<PermissionDefinition> Permissions =>
    [
        new(PurchaseRequestPermissions.Create, "Create and submit purchase requests"),
        new(PurchaseRequestPermissions.View, "View purchase requests"),
        new(PurchaseRequestPermissions.ViewPrice, "View estimated purchase prices"),
        new(SupplierPermissions.View, "View supplier profiles"),
        new(SupplierPermissions.Manage, "Manage supplier profiles"),
        new(SupplierPermissions.OverrideStatus, "Override supplier status restrictions")
    ];

    public IReadOnlyCollection<MigrationInfo> Migrations =>
    [
        new(ProcurementDbContext.Schema, typeof(ProcurementDbContext))
    ];

    public void AddServices(IServiceCollection services, IConfiguration config)
    {
        services.AddProcurementInfrastructure(config);
    }

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        app.MapPurchaseRequestEndpoints();
        app.MapSupplierEndpoints();
    }
}
