using Construction.Closeout.Core.Application;
using Construction.Closeout.Infrastructure.Application;
using Construction.Closeout.Infrastructure.Outbox;
using Construction.Closeout.Infrastructure.Persistence;
using Construction.Closeout.Infrastructure.Tasks;
using Construction.Messaging;
using Construction.Persistence;
using Construction.Persistence.Interceptors;
using Construction.Platform.Contracts.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Construction.Closeout.Infrastructure;

public static class CloseoutInfrastructureRegistration
{
    public static IServiceCollection AddCloseoutInfrastructure(this IServiceCollection services, IConfiguration config)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(config);

        services.AddPersistenceInfrastructure();
        services.AddDbContext<CloseoutDbContext>((sp, options) => options
            .UseNpgsql(config.GetConnectionString("Default"), npgsql =>
                npgsql.MigrationsHistoryTable("__ef_migrations_history", CloseoutDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .AddInterceptors(
                sp.GetRequiredService<AuditSaveChangesInterceptor>(),
                sp.GetRequiredService<TenantSessionInterceptor>(),
                sp.GetRequiredService<TenantTransactionInterceptor>()));
        services.AddScoped<IPunchItemService, PunchItemService>();
        services.AddScoped<IHandoverPackageService, HandoverPackageService>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IOutboxEventTypeRegistration, CloseoutOutboxEventTypeRegistration>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ITaskSourceTitleProvider, CloseoutTaskSourceTitleProvider>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ITaskSourceAccessProvider, CloseoutTaskSourceAccessProvider>());
        return services;
    }
}
