using Construction.Contracts.Core.Application;
using Construction.Contracts.Infrastructure.Imports;
using Construction.Contracts.Infrastructure.Outbox;
using Construction.Contracts.Infrastructure.Persistence;
using Construction.Contracts.Infrastructure.Services;
using Construction.Messaging;
using Construction.Persistence;
using Construction.Planning.Contracts.Events;
using Construction.Platform.Contracts;
using Construction.Platform.Contracts.Jobs;
using Construction.Persistence.Interceptors;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Construction.Contracts.Infrastructure;

public static class ContractsInfrastructureRegistration
{
    public static IServiceCollection AddContractsInfrastructure(
        this IServiceCollection services,
        IConfiguration config)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(config);

        services.AddPersistenceInfrastructure();
        services.TryAddSingleton(TimeProvider.System);

        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IOutboxEventTypeRegistration, ContractsOutboxEventTypeRegistration>());

        services.AddDbContext<ContractsDbContext>((sp, o) => o
            .UseNpgsql(
                config.GetConnectionString("Default"),
                n => n.MigrationsHistoryTable(
                    "__ef_migrations_history",
                    ContractsDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .AddInterceptors(
                sp.GetRequiredService<AuditSaveChangesInterceptor>(),
                sp.GetRequiredService<TenantSessionInterceptor>(),
                sp.GetRequiredService<TenantTransactionInterceptor>()));

        services.AddScoped<IContractService, ContractService>();
        services.AddScoped<IBoqService, BoqService>();
        services.AddScoped<IBoqImportService, BoqImportService>();
        services.AddScoped<IMeasurementService, MeasurementService>();
        services.AddScoped<IPaymentApplicationService, PaymentApplicationService>();
        services.AddScoped<IRetentionService, RetentionService>();
        services.TryAddScoped<
            Construction.Contracts.Contracts.IRetentionReleaseReceivableQuery,
            Construction.Contracts.Contracts.NullRetentionReleaseReceivableQuery>();
        services.TryAddScoped<
            Construction.Contracts.Contracts.IPaymentApplicationReceivableQuery,
            Construction.Contracts.Contracts.NullPaymentApplicationReceivableQuery>();
        services.AddScoped<Construction.Contracts.Contracts.IContractsPortfolioQuery, Portfolio.ContractsPortfolioQuery>();
        services.AddScoped<IGuaranteeService, GuaranteeService>();
        services.AddScoped<IVariationService, VariationService>();
        services.AddScoped<IImportTypeHandler, BoqImportHandler>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IImportErrorMessageProvider, ContractsImportErrorMessageProvider>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<ProgressVerifiedV1>, Consumers.ProgressFeedHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<ApprovalOutcomeEvent>, Consumers.ContractsApprovalOutcomeConsumer>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<Consumers.CloseoutHandoverCompletedV1>, Consumers.CloseoutHandoverCompletedConsumer>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<Construction.Closeout.Contracts.Events.CloseoutPunchItemRaisedV1>, Consumers.CloseoutPunchItemRaisedConsumer>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<Construction.Closeout.Contracts.Events.CloseoutPunchItemClosedV1>, Consumers.CloseoutPunchItemClosedConsumer>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<Construction.Contracts.Contracts.Events.PaymentApplicationSubmittedV1>,
            Tasks.PaymentApplicationSubmittedTaskHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<Construction.Contracts.Contracts.Events.GuaranteeExpiringV1>,
            Tasks.GuaranteeExpiringTaskHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<Construction.Contracts.Contracts.Events.PaymentApplicationCertifiedV1>,
            Tasks.PaymentApplicationCertifiedTaskHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<Construction.Contracts.Contracts.Events.PaymentApplicationCancelledV1>,
            Tasks.PaymentApplicationCancelledTaskHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<Construction.Closeout.Contracts.Events.CloseoutPunchItemRaisedV1>,
            Tasks.CloseoutPunchItemRaisedTaskHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<Construction.Closeout.Contracts.Events.CloseoutPunchItemClosedV1>,
            Tasks.CloseoutPunchItemClosedTaskHandler>());
        services.AddSingleton<IJob, Jobs.GuaranteeExpiryScanJob>();

        services.TryAddEnumerable(ServiceDescriptor.Scoped<
            Construction.Platform.Contracts.Tasks.ITaskSourceTitleProvider,
            Tasks.ContractsTaskSourceTitleProvider>());

        services.TryAddEnumerable(ServiceDescriptor.Scoped<
            Construction.Platform.Contracts.Tasks.ITaskSourceAccessProvider,
            Tasks.ContractsTaskSourceAccessProvider>());

        return services;
    }
}
