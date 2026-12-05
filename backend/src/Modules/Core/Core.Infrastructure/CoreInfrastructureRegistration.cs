using Construction.Core.Contracts;
using Construction.Core.Contracts.Queries;
using Construction.Core.Core.Application.Ports;
using Construction.Core.Infrastructure.Adapters;
using Construction.Core.Infrastructure.Application;
using Construction.Core.Infrastructure.Outbox;
using Construction.Core.Infrastructure.Persistence;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Persistence;
using Construction.Persistence.Interceptors;
using Construction.Platform.Contracts;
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

        services.AddScoped<IPartyService>(sp =>
        {
            var db = sp.GetRequiredService<CoreDbContext>();
            var tenantContext = sp.GetRequiredService<ITenantContext>();
            var clock = sp.GetRequiredService<IClock>();
            return new PartyService(
                db,
                sp.GetRequiredService<ICorePlatformGateway>(),
                new EfOutboxWriter(db, tenantContext, clock),
                clock,
                tenantContext,
                sp.GetRequiredService<IPartyDuplicateDetector>());
        });
        services.AddScoped<Construction.Core.Contracts.Queries.IPartyDirectory, PartyDirectoryAdapter>();
        services.AddScoped<IPartyBankAccountService>(sp => new PartyBankAccountService(
            sp.GetRequiredService<CoreDbContext>(),
            sp.GetRequiredService<ISecretProtector>(),
            sp.GetRequiredService<IFileEvidenceGateway>(),
            sp.GetRequiredService<IClock>(),
            sp.GetRequiredService<ITenantContext>()));
        services.AddScoped<IPartyMergeService, PartyMergeService>();
        services.AddScoped<IPartyDuplicateDetector, PartyDuplicateDetector>();
        services.AddDataProtection();
        services.AddSingleton<ISecretProtector, Construction.Core.Infrastructure.Security.DataProtectionSecretProtector>();
        services.AddScoped<IZoneService, ZoneService>();
        services.AddScoped<IZoneDirectory, ZoneDirectoryAdapter>();
        services.AddScoped<IUnitService, UnitService>();
        services.AddScoped<IBudgetReferenceReader, References.BudgetReferenceReader>();
        services.AddScoped<IUnitConverter, UnitConverterAdapter>();
        services.AddScoped<ICostCodeService, CostCodeService>();
        services.AddScoped<ICostCodeDirectory, CostCodeDirectoryAdapter>();
        // Register outbox event types and application services
        services.AddSingleton<IOutboxEventTypeRegistration, CoreOutboxEventTypeRegistration>();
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
                tenantContext);
        });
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
                tenantContext);
        });

        return services;
    }
}

