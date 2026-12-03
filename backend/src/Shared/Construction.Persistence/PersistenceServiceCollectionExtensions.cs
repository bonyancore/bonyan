using Construction.Kernel;
using Construction.Persistence.Interceptors;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Construction.Persistence;

public static class PersistenceServiceCollectionExtensions
{
    /// <summary>
    /// Registers persistence infrastructure interceptors and default clock as services in DI.
    /// Scoped interceptors are wired to each module's DbContext options via <see cref="AddPersistenceInterceptors"/>.
    /// </summary>
    public static IServiceCollection AddPersistenceInfrastructure(this IServiceCollection services)
    {
        services.TryAddSingleton<IClock, SystemClock>();
        services.TryAddScoped<AuditSaveChangesInterceptor>();
        services.TryAddScoped<AuditLogSaveChangesInterceptor>();
        services.TryAddScoped<ContextStateCommandInterceptor>();
        services.TryAddScoped<TenantSessionInterceptor>();
        services.TryAddScoped<SingleContextTransactionGuardInterceptor>();
        services.TryAddScoped<TenantTransactionInterceptor>();
        return services;
    }

    /// <summary>
    /// Wires all persistence interceptors in the exact verified PLT-109 lifecycle order:
    /// 1. AuditSaveChangesInterceptor (stamps CreatedAt/UpdatedAt)
    /// 2. AuditLogSaveChangesInterceptor (captures stamped snapshots, writes audit rows on caller tx)
    /// 3. ContextStateCommandInterceptor (blocks EF commands on terminal contexts)
    /// 4. TenantSessionInterceptor (session app.tenant_id on connection open)
    /// 5. SingleContextTransactionGuardInterceptor (strictly BEFORE TenantTransactionInterceptor)
    /// 6. TenantTransactionInterceptor (closed PLT-104: TransactionStarted[Async] set_config only)
    /// </summary>
    public static DbContextOptionsBuilder AddPersistenceInterceptors(
        this DbContextOptionsBuilder optionsBuilder,
        IServiceProvider serviceProvider)
    {
        ArgumentNullException.ThrowIfNull(optionsBuilder);
        ArgumentNullException.ThrowIfNull(serviceProvider);

        return optionsBuilder.AddInterceptors(
            serviceProvider.GetRequiredService<AuditSaveChangesInterceptor>(),
            serviceProvider.GetRequiredService<AuditLogSaveChangesInterceptor>(),
            serviceProvider.GetRequiredService<ContextStateCommandInterceptor>(),
            serviceProvider.GetRequiredService<TenantSessionInterceptor>(),
            serviceProvider.GetRequiredService<SingleContextTransactionGuardInterceptor>(),
            serviceProvider.GetRequiredService<TenantTransactionInterceptor>());
    }
}
