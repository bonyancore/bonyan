using Construction.Core.Core.Application.Ports;
using Construction.Core.Infrastructure.Application;
using Construction.Core.Infrastructure.Persistence;
using Construction.Persistence;
using Construction.Persistence.Interceptors;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Construction.Core.Infrastructure;

public static class CoreInfrastructureRegistration
{
    public static IServiceCollection AddCoreInfrastructure(
        this IServiceCollection services,
        IConfiguration config)
    {
        services.AddPersistenceInfrastructure();

        services.AddDbContext<CoreDbContext>((sp, o) => o
            .UseNpgsql(
                config.GetConnectionString("Default"),
                n => n.MigrationsHistoryTable(
                    "__ef_migrations_history",
                    CoreDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .AddInterceptors(
                sp.GetRequiredService<AuditSaveChangesInterceptor>(),
                sp.GetRequiredService<TenantSessionInterceptor>(),
                sp.GetRequiredService<TenantTransactionInterceptor>()));

        // Register application services
        services.AddScoped<IProjectService, ProjectService>();
        services.AddScoped<IWorkPackageService, WorkPackageService>();

        return services;
    }
}

