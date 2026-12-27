using Construction.Cost.Contracts.Events;
using Construction.Cost.Core.Application.Budgets;
using Construction.Cost.Infrastructure.Outbox;
using Construction.Cost.Infrastructure.Persistence;
using Construction.Messaging;
using Construction.Platform.Contracts;
using Construction.Planning.Contracts.Events;
using Construction.Persistence;
using Construction.Persistence.Interceptors;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Construction.Cost.Infrastructure;

public static class CostInfrastructureRegistration
{
    /// <summary>
    /// Cost persistence. The Cost schema lives in its own database schema and its migration history
    /// in that schema, and every context is tenant-scoped (forced RLS in the database).
    /// </summary>
    public static IServiceCollection AddCostInfrastructure(
        this IServiceCollection services,
        IConfiguration config)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(config);

        services.AddPersistenceInfrastructure();

        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<ApprovalOutcomeEvent>, Outbox.ApprovalOutcomeConsumer>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<Construction.Procurement.Contracts.Events.PurchaseOrderIssuedV1>,
            Outbox.PurchaseOrderIssuedCostConsumer>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<Construction.Procurement.Contracts.Events.PurchaseOrderChangedV1>,
            Outbox.PurchaseOrderChangedCostConsumer>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<Construction.Procurement.Contracts.Events.PurchaseOrderCancelledV1>,
            Outbox.PurchaseOrderCancelledCostConsumer>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<Construction.Procurement.Contracts.Events.GoodsReceiptPostedV1>,
            Outbox.GoodsReceiptPostedCostConsumer>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<Construction.Procurement.Contracts.Events.GoodsReceiptReversedV1>,
            Outbox.GoodsReceiptReversedCostConsumer>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<Construction.Procurement.Contracts.Events.ReturnNotePostedV1>,
            Outbox.ReturnNotePostedCostConsumer>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<Construction.Procurement.Contracts.Events.ReturnNoteCancelledV1>,
            Outbox.ReturnNoteCancelledCostConsumer>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<Construction.Procurement.Contracts.Events.SupplierInvoiceMatchedV1>,
            Outbox.SupplierInvoiceMatchedCostConsumer>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<Construction.Procurement.Contracts.Events.PaymentExecutedV1>,
            Outbox.PaymentExecutedCostConsumer>());

        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<ProgressVerifiedV1>, Outbox.ProgressVerifiedConsumer>());

        // CST-208b: idempotent consumers for the Contracts lifecycle events that feed Cost.
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<Construction.Contracts.Contracts.Events.ContractSignedV1>,
            Outbox.ContractSignedCostConsumer>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<Construction.Contracts.Contracts.Events.VariationOrderApprovedV1>,
            Outbox.VariationApprovedCostConsumer>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<Construction.Contracts.Contracts.Events.PaymentApplicationCertifiedV1>,
            Outbox.PaymentApplicationCertifiedCostConsumer>());

        // PLT-209 Phase 4: budget events notify the tenant's budget audience.
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<BudgetApprovedV1>, Outbox.BudgetApprovedNotificationHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<BudgetRevisedV1>, Outbox.BudgetRevisedNotificationHandler>());

        // CST-206: the budget integration events this module publishes, registered with the shared
        // dispatcher so subscribers resolve the typed payload.
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IOutboxEventTypeRegistration, Outbox.CostOutboxEventTypeRegistration>());

        services.AddDbContext<CostDbContext>((sp, o) => o
            .UseNpgsql(
                config.GetConnectionString("Default"),
                n => n.MigrationsHistoryTable(
                    "__ef_migrations_history",
                    CostDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .AddInterceptors(
                sp.GetRequiredService<AuditSaveChangesInterceptor>(),
                sp.GetRequiredService<TenantSessionInterceptor>(),
                sp.GetRequiredService<TenantTransactionInterceptor>()));

        services.AddScoped<IBudgetService, Budgets.BudgetService>();
        services.AddScoped<IBudgetTransferService, Budgets.BudgetTransferService>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<Construction.Planning.Contracts.Events.ScheduleBaselinedV1>, Outbox.ScheduleBaselinedConsumer>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<Construction.Planning.Contracts.Events.ScheduleRevisedV1>, Outbox.ScheduleRevisedConsumer>());
        services.AddScoped<Construction.Cost.Contracts.Queries.ICostPositionQuery, EarnedValue.CostPositionQuery>();
        services.AddScoped<Construction.Cost.Contracts.Queries.ICostPortfolioQuery, Portfolio.CostPortfolioQuery>();
        services.AddScoped<Construction.Cost.Contracts.Queries.ICostTrendQuery, EarnedValue.CostTrendQuery>();
        services.AddScoped<Construction.Cost.Contracts.Queries.IApprovedBudgetWeights, Budgets.ApprovedBudgetWeights>();
        services.AddScoped<Construction.Cost.Contracts.Queries.IBudgetStatusQuery, Budgets.BudgetStatusQuery>();
        services.AddScoped<Construction.Cost.Contracts.Queries.ICostFinancialsQuery, Financials.CostFinancialsQuery>();

        // PLT-210: the first real import type. Platform owns the pipeline; this handler owns the rules.
        services.AddScoped<Construction.Platform.Contracts.IImportTypeHandler,
            Imports.BudgetLinesImportHandler>();
        Construction.Platform.Core.Application.Imports.ImportErrorCodes.Register(
            "cost.budget_not_editable",
            "الموازنة ليست مسودة، ولا يمكن تعديل بنودها.",
            "The budget is not a draft, so its lines cannot be edited.");
        Construction.Platform.Core.Application.Imports.ImportErrorCodes.Register(
            "cost.budget_not_found",
            "الموازنة غير موجودة.",
            "The budget was not found.");
        Construction.Platform.Core.Application.Imports.ImportErrorCodes.Register(
            "cost.budget_id_required",
            "معرّف الموازنة مطلوب لاستيراد البنود.",
            "A budget id is required to import budget lines.");
        Construction.Platform.Core.Application.Imports.ImportErrorCodes.Register(
            "cost.line_duplicate",
            "بند مكرر لنفس حزمة العمل وكود التكلفة.",
            "A duplicate line for the same work package and cost code.");
        // CST-205: periods, the posting guard and the tenant time zone the month key needs.
        services.AddScoped<Construction.Cost.Core.Application.Periods.ICostPeriodService,
            Periods.CostPeriodService>();
        services.AddScoped<Construction.Cost.Core.Application.Periods.ITenantTimeZone,
            Periods.PlatformTenantTimeZone>();
        services.AddScoped<Construction.Cost.Contracts.Periods.ICostPeriodGuard,
            Periods.CostPeriodGuard>();

        // CST-202: the single ledger write path, its read side and the tenant base currency the
        // amount_base column is expressed in.
        services.AddScoped<Construction.Cost.Core.Application.Ledger.ITenantBaseCurrency,
            Ledger.TenantBaseCurrency>();
        services.AddScoped<Ledger.LedgerWriter>();
        services.AddScoped<Construction.Cost.Contracts.Ledger.ILedgerWriter>(
            sp => sp.GetRequiredService<Ledger.LedgerWriter>());
        services.AddScoped<Construction.Cost.Contracts.Ledger.ILedgerReader,
            Ledger.LedgerReader>();
        services.AddScoped<Construction.Cost.Core.Application.Ledger.ICostLedgerOperationsService,
            Ledger.CostLedgerOperationsService>();

        // CST-207: project-scope lookups for IProjectContext enforcement across all Cost.Api endpoints.
        services.AddScoped<Construction.Cost.Core.Application.ICostProjectScopeReader,
            Persistence.CostProjectScopeReader>();

        // CST-204: earned value reads the approved budget, the accrued ledger and verified progress.
        services.AddScoped<Construction.Cost.Core.Application.EarnedValue.IEarnedValueService,
            EarnedValue.EarnedValueService>();

        services.TryAddEnumerable(ServiceDescriptor.Scoped<
            Construction.Platform.Contracts.Tasks.ITaskSourceTitleProvider,
            Tasks.CostTaskSourceTitleProvider>());

        services.TryAddEnumerable(ServiceDescriptor.Scoped<
            Construction.Platform.Contracts.Tasks.ITaskSourceAccessProvider,
            Tasks.CostTaskSourceAccessProvider>());

        return services;
    }
}
