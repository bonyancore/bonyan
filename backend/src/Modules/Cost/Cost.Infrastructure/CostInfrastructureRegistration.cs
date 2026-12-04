using Construction.Cost.Core.Application.Budgets;
using Construction.Cost.Infrastructure.Outbox;
using Construction.Cost.Infrastructure.Persistence;
using Construction.Messaging;
using Construction.Platform.Contracts;
using Construction.Persistence;
using Construction.Persistence.Interceptors;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Construction.Cost.Infrastructure;

public static class CostInfrastructureRegistration
{
    /// <summary>
    /// Cost persistence. The Cost schema lives in its own database schema and its migration history
    /// in that schema, and every context is tenant-scoped (forced RLS in the database).
    /// </summary>
    public static IServiceCollection AddCostInfrastructure(
        this IServiceCollection services,
        IConfiguration config)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(config);

        services.AddPersistenceInfrastructure();

        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<ApprovalOutcomeEvent>, Outbox.ApprovalOutcomeConsumer>());

        // CST-206: the budget integration events this module publishes, registered with the shared
        // dispatcher so subscribers resolve the typed payload.
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IOutboxEventTypeRegistration, Outbox.CostOutboxEventTypeRegistration>());

        services.AddDbContext<CostDbContext>((sp, o) => o
            .UseNpgsql(
                config.GetConnectionString("Default"),
                n => n.MigrationsHistoryTable(
                    "__ef_migrations_history",
                    CostDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .AddInterceptors(
                sp.GetRequiredService<AuditSaveChangesInterceptor>(),
                sp.GetRequiredService<TenantSessionInterceptor>(),
                sp.GetRequiredService<TenantTransactionInterceptor>()));

        services.AddScoped<IBudgetService, Budgets.BudgetService>();

        return services;
    }
}
