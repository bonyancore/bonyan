using Construction.Persistence;
using Construction.Persistence.Interceptors;
using Construction.Procurement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Construction.Procurement.Infrastructure;

public static class ProcurementInfrastructureRegistration
{
    public static IServiceCollection AddProcurementInfrastructure(
        this IServiceCollection services,
        IConfiguration config)
    {
        services.AddPersistenceInfrastructure();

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
            .AddInterceptors(
                serviceProvider.GetRequiredService<AuditSaveChangesInterceptor>(),
                serviceProvider.GetRequiredService<TenantSessionInterceptor>(),
                serviceProvider.GetRequiredService<TenantTransactionInterceptor>()));

        return services;
    }
}
