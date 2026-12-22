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
        new(CashPermissions.ReceivableManage, "Create and update cash receivable entries"),
        new(CashPermissions.PayableView,      "View project cash payables"),
        new(CashPermissions.PayablePlan,      "Plan and confirm payable payment dates"),
        new(CashPermissions.PayablePropose,   "Propose payable payment dates"),
        new(CashPermissions.ForecastView,     "View 13-week cash flow forecast"),
        new(CashPermissions.BankAccountView,  "View company bank accounts (masked unless manage)"),
        new(CashPermissions.BankAccountManage,"Create, update and deactivate company bank accounts"),
        new(CashPermissions.ChequeView,       "View issued and received post-dated cheques"),
        new(CashPermissions.ChequeManage,     "Register and update status of post-dated cheques"),
        new(CashPermissions.CommitmentView,   "View project cash commitments"),
        new(CashPermissions.CommitmentManage, "Create, settle and cancel cash commitments"),
        new(CashPermissions.PayrollView,      "View payroll plan category totals"),
        new(CashPermissions.PayrollManage,    "Create, approve, pay and cancel payroll plans"),
        new(CashPermissions.PlannedItemView,  "View manual planned cash inflows and outflows"),
        new(CashPermissions.PlannedItemManage,"Create, update, realize and cancel planned cash items"),
        new(CashPermissions.PaymentProposalView,   "View cash payment proposals"),
        new(CashPermissions.PaymentProposalManage, "Create, accept, reject and cancel payment proposals"),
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
