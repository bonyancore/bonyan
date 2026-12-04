using Construction.Persistence;
using Construction.Persistence.Interceptors;
using Construction.Planning.Contracts;
using Construction.Planning.Core.Application.Schedules;
using Construction.Planning.Infrastructure.Persistence;
using Construction.Planning.Infrastructure.Schedules;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Construction.Planning.Infrastructure;

public static class PlanningInfrastructureRegistration
{
    public static IServiceCollection AddPlanningInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddPersistenceInfrastructure();

        services.AddDbContext<PlanningDbContext>((provider, options) => options
            .UseNpgsql(
                configuration.GetConnectionString("Default"),
                npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history", PlanningDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .AddInterceptors(
                provider.GetRequiredService<AuditSaveChangesInterceptor>(),
                provider.GetRequiredService<TenantSessionInterceptor>(),
                provider.GetRequiredService<TenantTransactionInterceptor>()));

        services.AddScoped<IScheduleService, PlanningScheduleService>();
        services.AddScoped<IPlanningCoreReferenceValidator, PlanningCoreReferenceValidator>();
        return services;
    }
}
