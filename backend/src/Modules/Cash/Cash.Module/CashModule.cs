using Construction.Cash.Api;
using Construction.Cash.Contracts;
using Construction.Cash.Infrastructure;
using Construction.Cash.Infrastructure.Persistence;
using Construction.Modules;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Construction.Cash;

public sealed class CashModule : IModule
{
    public string Code => "cash";

    public IReadOnlyCollection<PermissionDefinition> Permissions =>
    [
        new(CashPermissions.ReceivableView,   "View project cash receivables"),
        new(CashPermissions.ReceivableCreate, "Create cash receivable entries"),
        new(CashPermissions.ReceivableUpdate, "Update cash receivable status"),
        new(CashPermissions.PayableView,      "View project cash payables"),
        new(CashPermissions.PayableCreate,    "Create cash payable entries"),
        new(CashPermissions.PayableUpdate,    "Update cash payable status"),
        new(CashPermissions.ForecastView,     "View 13-week cash flow forecast"),
    ];

    public IReadOnlyCollection<MigrationInfo> Migrations =>
    [
        new(CashDbContext.Schema, typeof(CashDbContext))
    ];

    public void AddServices(IServiceCollection services, IConfiguration config)
    {
        services.AddCashInfrastructure(config);
    }

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        app.MapCashEndpoints();
    }
}
