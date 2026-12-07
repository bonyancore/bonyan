using Construction.Persistence;
using Construction.Persistence.Interceptors;
using Construction.Messaging;
using Construction.Core.Contracts.Events;
using Construction.Platform.Contracts;
using Construction.Planning.Contracts.Events;
using Construction.Procurement.Core.Application.Ports;
using Construction.Procurement.Infrastructure.Application;
using Construction.Procurement.Infrastructure.Outbox;
using Construction.Procurement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Construction.Procurement.Infrastructure;

public static class ProcurementInfrastructureRegistration
{
    public static IServiceCollection AddProcurementInfrastructure(
        this IServiceCollection services,
        IConfiguration config)
    {
        services.AddPersistenceInfrastructure();

        services.AddScoped<IPurchaseRequestService, PurchaseRequestService>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<ApprovalOutcomeEvent>, ApprovalOutcomeConsumer>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<SiteRequestConfirmedV1>, SiteRequestConfirmedConsumer>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<WorkPackageCreatedV1>, WorkPackageCreatedConsumer>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IOutboxEventTypeRegistration, ProcurementOutboxEventTypeRegistration>());

        var connectionString = config.GetConnectionString("Default")
            ?? throw new InvalidOperationException(
                "Connection string 'Default' is not configured.");

        services.AddDbContext<ProcurementDbContext>((serviceProvider, options) => options
            .UseNpgsql(
                connectionString,
                postgres => postgres.MigrationsHistoryTable(
                    "__ef_migrations_history",
                    ProcurementDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .AddPersistenceInterceptors(serviceProvider));

        return services;
    }
}
