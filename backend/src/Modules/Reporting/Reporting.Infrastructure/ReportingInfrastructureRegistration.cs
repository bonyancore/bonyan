using Construction.Core.Contracts.Events;
using Construction.Messaging;
using Construction.Persistence;
using Construction.Persistence.Interceptors;
using Construction.Planning.Contracts.Events;
using Construction.Platform.Contracts.Jobs;
using Construction.Reporting.Core.Application;
using Construction.Reporting.Infrastructure.Consumers;
using Construction.Reporting.Infrastructure.Jobs;
using Construction.Reporting.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Construction.Reporting.Infrastructure;

public static class ReportingInfrastructureRegistration
{
    public static IServiceCollection AddReportingInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddPersistenceInfrastructure();
        services.AddDbContext<ReportingDbContext>((provider, options) => options
            .UseNpgsql(
                configuration.GetConnectionString("Default"),
                npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history", ReportingDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .AddInterceptors(
                provider.GetRequiredService<AuditSaveChangesInterceptor>(),
                provider.GetRequiredService<TenantSessionInterceptor>(),
                provider.GetRequiredService<TenantTransactionInterceptor>()));
        services.AddScoped<IDashboardQuery, DashboardQuery>();
        services.AddScoped<ICompanyPortfolioQuery, CompanyPortfolioQuery>();
        services.AddScoped<ProjectionBackfill>();
        services.AddScoped<ExceptionRuleLoader>();
        services.AddScoped<IExceptionEngine, ExceptionEngine>();
        services.AddScoped<IExceptionService, ExceptionService>();
        services.AddSingleton<IJob, ExceptionEvaluationJob>();

        Consume<ProjectCreatedV1, ProjectCreatedProjection>(services);
        Consume<ProjectActivatedV1, ProjectActivatedProjection>(services);
        Consume<ProjectStatusChangedV1, ProjectStatusChangedProjection>(services);
        Consume<WorkPackageCreatedV1, WorkPackageCreatedProjection>(services);
        Consume<WorkPackageArchivedV1, WorkPackageArchivedProjection>(services);
        Consume<WorkPackageUpdatedV1, WorkPackageUpdatedProjection>(services);
        Consume<ProgressVerifiedV1, ProgressVerifiedProjection>(services);
        services.TryAddEnumerable(ServiceDescriptor.Scoped<
            Construction.Platform.Contracts.Tasks.ITaskSourceTitleProvider,
            Tasks.ReportingTaskSourceTitleProvider>());

        services.TryAddEnumerable(ServiceDescriptor.Scoped<
            Construction.Platform.Contracts.Tasks.ITaskSourceAccessProvider,
            Tasks.ReportingTaskSourceAccessProvider>());

        return services;
    }

    private static void Consume<TEvent, TConsumer>(IServiceCollection services)
        where TEvent : IIntegrationEvent
        where TConsumer : class, IEventHandler<TEvent> =>
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IEventHandler<TEvent>, TConsumer>());
}
