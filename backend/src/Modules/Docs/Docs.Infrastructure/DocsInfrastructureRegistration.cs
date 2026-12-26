using Construction.Docs.Core.Application;
using Construction.Docs.Infrastructure.Application;
using Construction.Docs.Infrastructure.Outbox;
using Construction.Docs.Infrastructure.Persistence;
using Construction.Messaging;
using Construction.Persistence;
using Construction.Persistence.Interceptors;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Construction.Docs.Infrastructure;

public static class DocsInfrastructureRegistration
{
    public static IServiceCollection AddDocsInfrastructure(this IServiceCollection services, IConfiguration config)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(config);

        services.AddPersistenceInfrastructure();
        services.AddDbContext<DocsDbContext>((sp, options) => options
            .UseNpgsql(config.GetConnectionString("Default"), npgsql =>
                npgsql.MigrationsHistoryTable("__ef_migrations_history", DocsDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .AddInterceptors(
                sp.GetRequiredService<AuditSaveChangesInterceptor>(),
                sp.GetRequiredService<TenantSessionInterceptor>(),
                sp.GetRequiredService<TenantTransactionInterceptor>()));
        services.AddScoped<IDocumentService, DocumentService>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IOutboxEventTypeRegistration, DocsOutboxEventTypeRegistration>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<
            Construction.Platform.Contracts.Tasks.ITaskSourceTitleProvider,
            Tasks.DocsTaskSourceTitleProvider>());

        services.TryAddEnumerable(ServiceDescriptor.Scoped<
            Construction.Platform.Contracts.Tasks.ITaskSourceAccessProvider,
            Tasks.DocsTaskSourceAccessProvider>());

        return services;
    }
}
