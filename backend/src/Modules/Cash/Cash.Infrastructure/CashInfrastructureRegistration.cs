using Construction.Cash.Contracts.Events;
using Construction.Cash.Core.Application.Ports;
using Construction.Cash.Infrastructure.Application;
using Construction.Cash.Infrastructure.Integration.Inbound;
using Construction.Cash.Infrastructure.Outbox;
using Construction.Cash.Infrastructure.Persistence;
using Construction.Cash.Infrastructure.Persistence.Repositories;
using Construction.Messaging;
using Construction.Persistence;
using Construction.Persistence.Interceptors;
using Construction.Platform.Contracts.Jobs;
using Construction.Procurement.Contracts.Events;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Construction.Cash.Infrastructure;

public static class CashInfrastructureRegistration
{
    public static IServiceCollection AddCashInfrastructure(
        this IServiceCollection services,
        IConfiguration config)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(config);

        services.AddPersistenceInfrastructure();
        services.TryAddSingleton(TimeProvider.System);

        services.AddDbContext<CashDbContext>((sp, o) => o
            .UseNpgsql(
                config.GetConnectionString("Default"),
                n => n.MigrationsHistoryTable(
                    "__ef_migrations_history",
                    CashDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .AddInterceptors(
                sp.GetRequiredService<AuditSaveChangesInterceptor>(),
                sp.GetRequiredService<TenantSessionInterceptor>(),
                sp.GetRequiredService<TenantTransactionInterceptor>()));

        // Query + repository ports
        services.AddScoped<IReceivableRepository, ReceivableRepository>();
        services.AddScoped<IReceivableReceiptRepository, ReceivableReceiptRepository>();
        services.AddScoped<IPayableRepository, PayableRepository>();
        services.AddScoped<IPayablePlanAuditRepository, PayablePlanAuditRepository>();
        services.AddScoped<IForecastDirtyTracker, ForecastDirtyTracker>();
        services.AddScoped<IForecastDirtyRepository, ForecastDirtyRepository>();
        services.AddScoped<ICashQuery, CashQueryService>();
        services.AddScoped<ICashForecastProjectDirectory, CashForecastProjectDirectory>();
        services.AddScoped<IForecastSettingsRepository, ForecastSettingsRepository>();
        services.AddScoped<ICashForecastService, CashForecastService>();
        services.AddScoped<IReceivableDeltaService, ReceivableDeltaService>();
        services.AddScoped<IBankStatementService, BankStatementService>();
        services.AddScoped<Construction.Cash.Contracts.ICashPortfolioQuery, Portfolio.CashPortfolioQuery>();
        services.AddScoped<
            Construction.Contracts.Contracts.IRetentionReleaseReceivableQuery,
            Portfolio.RetentionReleaseReceivableQuery>();
        services.AddScoped<
            Construction.Contracts.Contracts.IPaymentApplicationReceivableQuery,
            Portfolio.PaymentApplicationReceivableQuery>();

        // CSH-201: inbound — PRC-410 posted invoice carries the real DueDate (BR-CSH-18);
        // matched handles reversal/restore and disputed freezes the payable (BR-CSH-21).
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<SupplierInvoicePostedV1>,
            SupplierInvoicePostedConsumer>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<SupplierInvoiceMatchedV1>,
            SupplierInvoiceMatchedConsumer>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<SupplierInvoiceDisputedV1>,
            SupplierInvoiceDisputedConsumer>());
        // PRC-411: payment scheduling and execution events update the supplier-invoice payable.
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<PaymentScheduledV1>,
            PaymentScheduledConsumer>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<PaymentExecutedV1>,
            PaymentExecutedConsumer>());
        // PRC-409: supplier returns refresh the project cash forecast.
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<ReturnNotePostedV1>,
            ReturnNotePostedCashConsumer>());
        // G14: client certification creates a receivable for the certified payable.
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<Construction.Contracts.Contracts.Events.PaymentApplicationCertifiedV1>,
            PaymentApplicationCertifiedCashConsumer>());
        // G15: approved retention release creates a receivable for the released amount.
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<Construction.Contracts.Contracts.Events.RetentionReleasedV1>,
            RetentionReleasedCashConsumer>());
        // G16: approved addition variation creates a receivable for the approved amount.
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<Construction.Contracts.Contracts.Events.VariationOrderApprovedV1>,
            VariationApprovedCashConsumer>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<ReturnNoteCancelledV1>,
            ReturnNoteCancelledCashConsumer>());
        // CSH-207: approval outcomes are the only path that applies a receivable write-off.
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<Construction.Platform.Contracts.ApprovalOutcomeEvent>,
            CashApprovalOutcomeConsumer>());

        // CSH-208: daily tenant-scoped scheduled alerts (overdue receivables, due payables, cheques).
        services.AddSingleton<IJob, Jobs.CashScheduledAlertJob>();

        // CSH-202: outbound — register cash event types with the shared outbox dispatcher
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IOutboxEventTypeRegistration,
            CashOutboxEventTypeRegistration>());

        // PLT-209 Phase 4: forecast and shortfall events notify the tenant's forecast audience.
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<ForecastRefreshedV1>, Outbox.ForecastRefreshedNotificationHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<ShortfallDetectedV1>, Outbox.ShortfallDetectedNotificationHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<ShortfallDetectedV1>,
            Tasks.CashShortfallTaskHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<ForecastRefreshedV1>,
            Tasks.CashForecastRefreshedTaskHandler>());

        services.TryAddEnumerable(ServiceDescriptor.Scoped<
            Construction.Platform.Contracts.Tasks.ITaskSourceTitleProvider,
            Tasks.CashTaskSourceTitleProvider>());

        services.TryAddEnumerable(ServiceDescriptor.Scoped<
            Construction.Platform.Contracts.Tasks.ITaskSourceAccessProvider,
            Tasks.CashTaskSourceAccessProvider>());

        return services;
    }
}
