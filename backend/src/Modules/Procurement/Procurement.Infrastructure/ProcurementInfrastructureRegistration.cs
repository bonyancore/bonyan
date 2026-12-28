using Construction.Persistence;
using Construction.Persistence.Interceptors;
using Construction.Messaging;
using Construction.Core.Contracts.Events;
using Construction.Cost.Contracts.Events;
using Construction.Platform.Contracts;
using Construction.Planning.Contracts.Events;
using Construction.Procurement.Contracts;
using Construction.Procurement.Contracts.Events;
using Construction.Procurement.Core.Application.Ports;
using Construction.Procurement.Infrastructure.Application;
using Construction.Procurement.Infrastructure.Documents;
using Construction.Procurement.Infrastructure.Outbox;
using Construction.Procurement.Infrastructure.Persistence;
using Construction.Procurement.Infrastructure.SiteRequests;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace Construction.Procurement.Infrastructure;

public static class ProcurementInfrastructureRegistration
{
    public static IServiceCollection AddProcurementInfrastructure(
        this IServiceCollection services,
        IConfiguration config)
    {
        services.AddPersistenceInfrastructure();
        services.AddHttpContextAccessor();
        services.AddHttpClient("procurement.core_party_api");
        services.AddScoped<ICorePartyApiClient>(sp => new CorePartyApiClient(
            sp.GetRequiredService<IHttpClientFactory>(),
            sp.GetRequiredService<IHttpContextAccessor>(),
            config,
            sp.GetService<IHostEnvironment>(),
            sp));
        services.AddScoped<Contracts.IProcurementDocumentGateway, ProcurementDocumentGateway>();

        services.AddScoped<IPurchaseRequestService, PurchaseRequestService>();
        services.AddScoped<Construction.Planning.Contracts.ISiteRequestPurchaseRequestQuery, SiteRequestPurchaseRequestQuery>();
        services.AddScoped<IPurchaseOrderService, PurchaseOrderService>();
        services.AddSingleton<IPurchaseOrderPdfRenderer, PurchaseOrderPdfRenderer>();
        services.AddScoped<IRfqService, RfqService>();
        services.AddScoped<IPaymentBatchService, PaymentBatchService>();
        services.AddScoped<ISupplierProfileService, SupplierProfileService>();
        services.AddScoped<IGoodsReceiptService, GoodsReceiptService>();
        services.AddScoped<IReturnNoteService, ReturnNoteService>();
        services.AddScoped<ISupplierInvoiceService, SupplierInvoiceService>();
        services.AddScoped<Construction.Procurement.Contracts.IProcurementPortfolioQuery, Portfolio.ProcurementPortfolioQuery>();
        services.AddScoped<Construction.Procurement.Contracts.IProcurementPipelineQuery, Pipeline.ProcurementPipelineQuery>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<ApprovalOutcomeEvent>, ApprovalOutcomeConsumer>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<SiteRequestConfirmedV1>, SiteRequestConfirmedConsumer>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<Construction.Procurement.Contracts.PurchaseRequestApprovedEvent>,
            Tasks.PurchaseRequestApprovedTaskHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<PurchaseRequestCancelledV1>,
            Tasks.PurchaseRequestCancelledTaskHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<SupplierInvoiceMatchedV1>,
            Tasks.SupplierInvoiceDisputeResolvedTaskHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<Construction.Procurement.Contracts.Events.SupplierInvoiceDisputedV1>,
            Tasks.SupplierInvoiceDisputedTaskHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<WorkPackageCreatedV1>, WorkPackageCreatedConsumer>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<WorkPackageUpdatedV1>, WorkPackageUpdatedConsumer>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<WorkPackageArchivedV1>, WorkPackageArchivedConsumer>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<PartyCreatedV1>, SupplierPartyCreatedConsumer>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<PartyUpdatedV1>, SupplierPartyUpdatedConsumer>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<PartyBlockedV1>, SupplierPartyBlockedConsumer>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<PartyUnblockedV1>, SupplierPartyUnblockedConsumer>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<BudgetApprovedV1>, BudgetApprovedConsumer>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<BudgetRevisedV1>, BudgetRevisedConsumer>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<PurchaseOrderIssuedV1>, Notifications.PurchaseOrderIssuedNotificationHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<PurchaseOrderChangedV1>, Notifications.PurchaseOrderChangedNotificationHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<PurchaseRequestApprovedEvent>, Notifications.PurchaseRequestApprovedNotificationHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<PurchaseRequestCancelledV1>, Notifications.PurchaseRequestCancelledNotificationHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<SupplierInvoiceDisputedV1>, Notifications.SupplierInvoiceDisputedNotificationHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<SupplierInvoicePostedV1>, Notifications.SupplierInvoicePostedNotificationHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<PaymentScheduledV1>, Notifications.PaymentScheduledNotificationHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<GoodsReceiptPostedV1>, Notifications.GoodsReceiptPostedNotificationHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IOutboxEventTypeRegistration, ProcurementOutboxEventTypeRegistration>());

        services.AddDbContext<ProcurementDbContext>((serviceProvider, options) => options
            .UseNpgsql(
                config.GetConnectionString("Default")
                    ?? throw new InvalidOperationException("Connection string 'Default' is not configured."),
                postgres => postgres.MigrationsHistoryTable(
                    "__ef_migrations_history",
                    ProcurementDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .AddPersistenceInterceptors(serviceProvider));

        services.TryAddEnumerable(ServiceDescriptor.Scoped<
            Construction.Platform.Contracts.Tasks.ITaskSourceTitleProvider,
            Tasks.ProcurementTaskSourceTitleProvider>());

        services.TryAddEnumerable(ServiceDescriptor.Scoped<
            Construction.Platform.Contracts.Tasks.ITaskSourceAccessProvider,
            Tasks.ProcurementTaskSourceAccessProvider>());

        return services;
    }
}
