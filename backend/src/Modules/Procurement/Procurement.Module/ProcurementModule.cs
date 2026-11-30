using Construction.Modules;
using Construction.Procurement.Infrastructure;
using Construction.Procurement.Infrastructure.Persistence;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Construction.Procurement;

public sealed class ProcurementModule : IModule
{
    public string Code => "procurement";

    public IReadOnlyCollection<PermissionDefinition> Permissions => [];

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
        // Procurement endpoints are added with the API ticket.
    }
}
