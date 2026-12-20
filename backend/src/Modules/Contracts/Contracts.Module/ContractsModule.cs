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
        new(ContractsPermissions.AmountsView, "View monetary contract values, unit rates, and amounts"),
        new(ContractsPermissions.MeasurementView, "View measurement sheets and lines"),
        new(ContractsPermissions.MeasurementEdit, "Create and edit draft measurement sheets and lines"),
        new(ContractsPermissions.MeasurementVerify, "Verify and reopen measurement sheets"),
        new(ContractsPermissions.MeasurementCorrect, "Enter negative correction quantities on measurement lines"),
        new(ContractsPermissions.PaymentApplicationView, "View payment applications and certificates"),
        new(ContractsPermissions.PaymentApplicationCreate, "Create draft and revised payment applications"),
        new(ContractsPermissions.PaymentApplicationUpdate, "Edit, recalculate, cancel, or request review on draft payment applications"),
        new(ContractsPermissions.PaymentApplicationReview, "Approve or reject internal payment application reviews"),
        new(ContractsPermissions.PaymentApplicationSubmit, "Submit reviewed payment applications to client or record client return"),
        new(ContractsPermissions.PaymentApplicationRecordCertification, "Record client payment certificates and variances"),
        new(ContractsPermissions.PaymentApplicationSkipSequence, "Skip sequential period enforcement when creating payment applications"),
        new(ContractsPermissions.RetentionView, "View contract retention balances, release rules, and gate status"),
        new(ContractsPermissions.RetentionRequestRelease, "Request a staged retention release when closeout gates are satisfied"),
        new(ContractsPermissions.RetentionApproveRelease, "Approve, reject, or cancel a retention release request"),
        new(ContractsPermissions.GuaranteeView, "View contract guarantee letters and renewal history"),
        new(ContractsPermissions.GuaranteeManage, "Create, update, renew, release, and call contract guarantees"),
        new(ContractsPermissions.VariationView, "View contract variation orders and pending exposure"),
        new(ContractsPermissions.VariationManage, "Create, edit, and submit draft contract variation orders"),
        new(ContractsPermissions.VariationApprove, "Approve or reject submitted contract variation orders")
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
        var group = app.MapGroup("").WithMetadata(metadata);
        group.MapMeasurementEndpoints();
        group.MapPaymentApplicationEndpoints();
        group.MapRetentionEndpoints();
        group.MapGuaranteeEndpoints();
        group.MapVariationEndpoints();
    }
}
