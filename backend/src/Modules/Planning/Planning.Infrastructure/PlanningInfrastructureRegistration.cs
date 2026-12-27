using Construction.Persistence;
using Construction.Persistence.Interceptors;
using Construction.Messaging;
using Construction.Planning.Contracts;
using Construction.Planning.Core.Application.Schedules;
using Construction.Planning.Core.Application.DailyReports;
using Construction.Planning.Core.Application.SiteRequests;
using Construction.Planning.Core.Application.Progress;
using Construction.Planning.Core.Application.Baselines;
using Construction.Planning.Infrastructure.Persistence;
using Construction.Planning.Infrastructure.Schedules;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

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
        services.AddScoped<IBaselineService, Baselines.BaselineService>();
        services.AddScoped<IPlannedProgressQuery, Baselines.PlannedProgressQuery>();
        services.AddScoped<IDailyReportService, DailyReports.DailyReportService>();
        services.AddScoped<Core.Application.Settings.IPlanningSettingsService, Settings.PlanningSettingsService>();
        services.AddSingleton<Platform.Contracts.Jobs.IJob, Jobs.PlanningDailyReportLockJob>();
        services.AddSingleton<Platform.Contracts.Jobs.IJob, Jobs.PlanningProgressSnapshotJob>();
        services.AddScoped<Progress.ProgressSnapshotService>();
        services.AddScoped<IProgressSnapshotService>(sp => sp.GetRequiredService<Progress.ProgressSnapshotService>());
        services.AddScoped<IProgressCurveQuery>(sp => sp.GetRequiredService<Progress.ProgressSnapshotService>());
        services.AddScoped<Platform.Contracts.IImportTypeHandler, Imports.ScheduleActivitiesImportHandler>();
        services.AddScoped<ISiteRequestService, SiteRequests.SiteRequestService>();
        services.TryAddScoped<Construction.Planning.Contracts.ISiteRequestPurchaseRequestQuery, Construction.Planning.Contracts.NullSiteRequestPurchaseRequestQuery>();
        services.AddScoped<IProgressEntryService, Progress.ProgressEntryService>();
        services.AddScoped<IVerifiedProgressQuery>(sp => (IVerifiedProgressQuery)sp.GetRequiredService<IProgressEntryService>());
        services.AddScoped<IWorkPackageStageService, Progress.WorkPackageStageService>();
        services.AddScoped<IPlanningCoreReferenceValidator, PlanningCoreReferenceValidator>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IOutboxEventTypeRegistration,
            Outbox.PlanningOutboxEventTypeRegistration>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<Construction.Planning.Contracts.Events.SiteRequestConfirmedV1>,
            Tasks.SiteRequestConfirmedTaskHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<Construction.Planning.Contracts.Events.SiteRequestCompletedV1>,
            Tasks.SiteRequestCompletedTaskHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<Construction.Planning.Contracts.Events.SiteRequestCancelledV1>,
            Tasks.SiteRequestCancelledTaskHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<Construction.Planning.Contracts.Events.SiteRequestConfirmedV1>,
            Notifications.SiteRequestConfirmedNotificationHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<Construction.Planning.Contracts.Events.SiteRequestCompletedV1>,
            Notifications.SiteRequestCompletedNotificationHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<Construction.Planning.Contracts.Events.SiteRequestCancelledV1>,
            Notifications.SiteRequestCancelledNotificationHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<
            Construction.Platform.Contracts.Tasks.ITaskSourceTitleProvider,
            Tasks.PlanningTaskSourceTitleProvider>());

        services.TryAddEnumerable(ServiceDescriptor.Scoped<
            Construction.Platform.Contracts.Tasks.ITaskSourceAccessProvider,
            Tasks.PlanningTaskSourceAccessProvider>());

        return services;
    }
}
