using Construction.Cash.Core.Application.Ports;
using Construction.Cash.Infrastructure.Application;
using Construction.Cash.Infrastructure.Integration.Inbound;
using Construction.Cash.Infrastructure.Persistence;
using Construction.Cash.Infrastructure.Persistence.Repositories;
using Construction.Messaging;
using Construction.Persistence;
using Construction.Persistence.Interceptors;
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

        services.AddScoped<IReceivableRepository, ReceivableRepository>();
        services.AddScoped<IPayableRepository, PayableRepository>();
        services.AddScoped<ICashForecastService, Application.CashForecastService>();

        // CSH-201: inbound procurement events
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<Construction.Procurement.Contracts.Events.SupplierInvoicePostedV1>,
            SupplierInvoicePostedConsumer>());

        return services;
    }
}
