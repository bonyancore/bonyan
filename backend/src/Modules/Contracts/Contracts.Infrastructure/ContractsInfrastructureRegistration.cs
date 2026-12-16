using Construction.Contracts.Core.Application;
using Construction.Contracts.Infrastructure.Imports;
using Construction.Contracts.Infrastructure.Outbox;
using Construction.Contracts.Infrastructure.Persistence;
using Construction.Contracts.Infrastructure.Services;
using Construction.Messaging;
using Construction.Persistence;
using Construction.Persistence.Interceptors;
using Construction.Platform.Contracts;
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
        services.AddScoped<IImportTypeHandler, BoqImportHandler>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IImportErrorMessageProvider, ContractsImportErrorMessageProvider>());

        return services;
    }
}
