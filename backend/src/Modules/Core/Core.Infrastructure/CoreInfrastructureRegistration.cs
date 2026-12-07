using Construction.Core.Contracts;
using Construction.Core.Contracts.Queries;
using Construction.Core.Core.Application;
using Construction.Core.Core.Application.Ports;
using Construction.Core.Infrastructure.Adapters;
using Construction.Core.Infrastructure.Application;
using Construction.Core.Infrastructure.Outbox;
using Construction.Core.Infrastructure.Persistence;
using Construction.Core.Infrastructure.Readiness;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Persistence;
using Construction.Persistence.Interceptors;
using Construction.Platform.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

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

        services.AddScoped<IPartyDuplicateService, PartyDuplicateService>();
        services.AddScoped<IPartyService>(sp =>
        {
            var db = sp.GetRequiredService<CoreDbContext>();
            var tenantContext = sp.GetRequiredService<ITenantContext>();
            var clock = sp.GetRequiredService<IClock>();
            return new PartyService(
                db,
                sp.GetRequiredService<ICorePlatformGateway>(),
                new EfOutboxWriter(db, tenantContext, clock),
                tenantContext,
                sp.GetRequiredService<IPartyDuplicateService>(),
                // "Tenant config" (plan §Party.Create): until a tenant-settings store exists this is an application setting.
                config.GetValue("Core:Parties:RequireReview", false),
                clock);
        });
        services.AddScoped<Construction.Core.Contracts.Queries.IPartyDirectory, PartyDirectoryAdapter>();
        services.AddScoped<IPartyBankAccountService>(sp =>
        {
            var db = sp.GetRequiredService<CoreDbContext>();
            var tenantContext = sp.GetRequiredService<ITenantContext>();
            return new PartyBankAccountService(
                db,
                sp.GetRequiredService<ISecretProtector>(),
                sp.GetRequiredService<IFileEvidenceGateway>(),
                new EfOutboxWriter(db, tenantContext, sp.GetRequiredService<IClock>()),
                tenantContext);
        });
        services.AddScoped<IPartyMergeService>(sp =>
        {
            var db = sp.GetRequiredService<CoreDbContext>();
            var tenantContext = sp.GetRequiredService<ITenantContext>();
            return new PartyMergeService(
                db,
                tenantContext,
                // BR-COR-28: a merge can be undone for 90 days; configurable.
                TimeSpan.FromHours(config.GetValue("Core:Parties:MergeUndoGraceHours", 90 * 24.0)),
                new EfOutboxWriter(db, tenantContext, sp.GetRequiredService<IClock>()));
        });
        services.AddDataProtection();
        services.AddSingleton<ISecretProtector, Construction.Core.Infrastructure.Security.DataProtectionSecretProtector>();
        services.AddScoped<ReferenceUsageChecker>();
        services.AddScoped<IWorkPackageCostCodeValidator, WorkPackageCostCodeValidatorAdapter>();
        services.AddScoped<IZoneService, ZoneService>();
        services.AddScoped<IZoneDirectory, ZoneDirectoryAdapter>();
        services.AddScoped<IWorkPackageDirectory, WorkPackageDirectoryAdapter>();
        services.AddScoped<IUnitService, UnitService>();
        services.AddScoped<IBudgetReferenceReader, References.BudgetReferenceReader>();
        services.AddScoped<IUnitConverter, UnitConverterAdapter>();
        services.AddScoped<ICostCodeService>(sp =>
        {
            var db = sp.GetRequiredService<CoreDbContext>();
            var tenantContext = sp.GetRequiredService<ITenantContext>();
            var clock = sp.GetRequiredService<IClock>();
            return new CostCodeService(
                db,
                clock,
                tenantContext,
                sp.GetRequiredService<ILogger<CostCodeService>>(),
                new EfOutboxWriter(db, tenantContext, clock),
                sp.GetRequiredService<ReferenceUsageChecker>());
        });
        services.AddScoped<ICostCodeDirectory, CostCodeDirectoryAdapter>();
        // Register outbox event types and application services
        services.AddSingleton<IOutboxEventTypeRegistration, CoreOutboxEventTypeRegistration>();
        // Activation readiness (BR-COR-15). Other modules add their own IReadinessProvider.
        services.AddScoped<IReadinessProvider, CoreReadinessProvider>();
        services.AddScoped<ProjectReadinessEvaluator>();
        services.AddScoped<ISeedService, SeedService>();
        services.AddScoped<ITradeService>(sp =>
        {
            var db = sp.GetRequiredService<CoreDbContext>();
            var tenantContext = sp.GetRequiredService<ITenantContext>();
            var clock = sp.GetRequiredService<IClock>();
            return new TradeService(
                db,
                new EfOutboxWriter(db, tenantContext, clock),
                clock,
                tenantContext,
                sp.GetRequiredService<ProjectReadinessEvaluator>());
        });
        services.AddScoped<IProjectService>(sp =>
        {
            var db = sp.GetRequiredService<CoreDbContext>();
            var tenantContext = sp.GetRequiredService<ITenantContext>();
            var clock = sp.GetRequiredService<IClock>();
            return new ProjectService(
                db,
                new EfOutboxWriter(db, tenantContext, clock),
                sp.GetRequiredService<ICorePlatformGateway>(),
                clock,
                tenantContext,
                sp.GetRequiredService<Construction.Core.Contracts.Queries.IPartyDirectory>(),
                sp.GetRequiredService<ProjectReadinessEvaluator>(),
                sp.GetRequiredService<ReferenceUsageChecker>());
        });
        services.AddScoped<Construction.Core.Contracts.Queries.IProjectDirectory, ProjectDirectoryAdapter>();
        services.AddScoped<IWorkPackageDirectory, WorkPackageDirectoryAdapter>();
        services.AddScoped<IWorkPackageService>(sp =>
        {
            var db = sp.GetRequiredService<CoreDbContext>();
            var tenantContext = sp.GetRequiredService<ITenantContext>();
            var clock = sp.GetRequiredService<IClock>();
            return new WorkPackageService(
                db,
                new EfOutboxWriter(db, tenantContext, clock),
                clock,
                tenantContext,
                sp.GetRequiredService<ReferenceUsageChecker>());
        });

        return services;
    }
}

