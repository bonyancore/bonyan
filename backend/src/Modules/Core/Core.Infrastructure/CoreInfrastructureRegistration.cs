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
using Construction.Platform.Contracts.Jobs;
using Construction.Platform.Core.Application.Imports;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Construction.Core.Infrastructure;

public static class CoreInfrastructureRegistration
{
    private static void RegisterImportMessages()
    {
        ImportErrorCodes.Register(CoreErrorCodes.UnitCodeRequired,
            "كود الوحدة مطلوب.", "The unit code is required.");
        ImportErrorCodes.Register(CoreErrorCodes.UnitCodeDuplicate,
            "كود الوحدة مكرر.", "The unit code already exists.");
        ImportErrorCodes.Register(CoreErrorCodes.UnitNameRequired,
            "اسم الوحدة بالعربية والإنجليزية مطلوب.", "Both Arabic and English unit names are required.");
        ImportErrorCodes.Register(CoreErrorCodes.UnitDimensionInvalid,
            "بعد الوحدة غير صالح.", "The unit dimension is not valid.");
        ImportErrorCodes.Register(CoreErrorCodes.UnitBaseUnitInvalid,
            "الوحدة الأساسية غير موجودة أو لا تصلح كأساس.", "The base unit does not exist or cannot be a base.");
        ImportErrorCodes.Register(CoreErrorCodes.UnitFactorInvalid,
            "معامل التحويل مطلوب ويجب أن يكون أكبر من صفر.", "The factor is required and must be greater than zero.");
        ImportErrorCodes.Register(CoreErrorCodes.UnitQuantityDecimalsInvalid,
            "عدد الخانات العشرية غير صالح.", "The number of decimals is not valid.");
        ImportErrorCodes.Register(CoreErrorCodes.CostCodeCodeRequired,
            "كود التكلفة مطلوب.", "The cost code is required.");
        ImportErrorCodes.Register(CoreErrorCodes.CostCodeCodeDuplicate,
            "كود التكلفة مكرر.", "The cost code already exists.");
        ImportErrorCodes.Register(CoreErrorCodes.CostCodeNameRequired,
            "اسم الكود بالعربية والإنجليزية مطلوب.", "Both Arabic and English names are required.");
        ImportErrorCodes.Register(CoreErrorCodes.CostCodeNotFound,
            "كود الأب غير موجود في النظام أو في صف سليم قبل هذا الصف.", "The parent code is not in the system or in an earlier valid row.");
        ImportErrorCodes.Register(CoreErrorCodes.CostCodeLevelInvalid,
            "لا يمكن أن يتجاوز الشجر 6 مستويات.", "The hierarchy cannot exceed 6 levels.");
        ImportErrorCodes.Register(CoreErrorCodes.CostCodeIsPostable,
            "كود يقبل التسجيل لا يمكن أن يكون له أبناء.", "A postable code cannot have children.");
        ImportErrorCodes.Register(CoreErrorCodes.CostCodeInactive,
            "كود الأب غير مفعل.", "The parent code is inactive.");
        ImportErrorCodes.Register(CoreErrorCodes.CostCodeCategoryRequired,
            "الفئة مطلوبة للكود الذي يقبل التسجيل.", "A postable code needs a category.");
        ImportErrorCodes.Register(CoreErrorCodes.CostCodeCategoryInvalid,
            "الفئة غير صالحة.", "The category is not valid.");
        ImportErrorCodes.Register(CoreErrorCodes.TradeNotFound,
            "التخصص غير موجود.", "The trade does not exist.");
        ImportErrorCodes.Register(CoreErrorCodes.TradeDisabled,
            "التخصص غير مفعل.", "The trade is disabled.");
        ImportErrorCodes.Register(CoreErrorCodes.TradeCodeRequired,
            "كود التخصص مطلوب.", "The trade code is required.");
        ImportErrorCodes.Register(CoreErrorCodes.TradeCodeDuplicate,
            "كود التخصص مكرر.", "The trade code already exists.");
        ImportErrorCodes.Register(CoreErrorCodes.TradeNameRequired,
            "اسم التخصص بالعربية والإنجليزية مطلوب.", "Both Arabic and English trade names are required.");
        ImportErrorCodes.Register(CoreErrorCodes.TradeUnitRequired,
            "الوحدة الأساسية مطلوبة.", "The primary unit is required.");
        ImportErrorCodes.Register(CoreErrorCodes.TradeUnitUnknown,
            "وحدة القياس غير موجودة.", "The unit does not exist.");
        ImportErrorCodes.Register(CoreErrorCodes.ProgressMethodInvalid,
            "طريقة قياس التقدم غير صالحة.", "The progress method is not valid.");
        ImportErrorCodes.Register(CoreErrorCodes.TradeSortOrderInvalid,
            "الترتيب غير صالح.", "The sort order is not valid.");
        ImportErrorCodes.Register(CoreErrorCodes.PartyNameRequired,
            "اسم الطرف بالعربية أو الإنجليزية مطلوب.", "An Arabic or English name is required.");
        ImportErrorCodes.Register(CoreErrorCodes.PartyTypeInvalid,
            "نوع الطرف غير صالح.", "The party kind is not valid.");
        ImportErrorCodes.Register(CoreErrorCodes.PartyDuplicateWarning,
            "يوجد طرف باسم مشابه.", "A party with a similar name exists.");
        ImportErrorCodes.Register("core.party_country_required",
            "كود الدولة مطلوب.", "The country code is required.");
        ImportErrorCodes.Register("core.party_role_invalid",
            "دور الطرف غير صالح.", "The party role is not valid.");
        ImportErrorCodes.Register("core.party_identifier_invalid",
            "رقم الهوية غير صالح.", "The identifier is not valid.");
        ImportErrorCodes.Register("core.party_duplicate_identifier",
            "رقم الهوية مسجل لطرف آخر أو مكرر في الملف.", "The identifier is already registered or repeated in the file.");
        ImportErrorCodes.Register("core.party_payment_terms_invalid",
            "أيام السداد يجب ألا تكون سالبة.", "Payment terms cannot be negative.");
        ImportErrorCodes.Register("core.party_contact_name_required",
            "اسم جهة الاتصال مطلوب مع الهاتف أو البريد.", "A contact name is required with a phone or email.");
        ImportErrorCodes.Register(CoreErrorCodes.MaterialCategoryNotFound,
            "تصنيف المادة غير موجود أو غير مفعل.", "The material category was not found or is inactive.");
        ImportErrorCodes.Register(CoreErrorCodes.MaterialNameRequired,
            "اسم المادة بالعربية والإنجليزية مطلوب.", "Both Arabic and English material names are required.");
        ImportErrorCodes.Register(CoreErrorCodes.UnitNotFound,
            "وحدة القياس غير موجودة أو غير مفعلة.", "The unit does not exist or is inactive.");
        ImportErrorCodes.Register(CoreErrorCodes.MaterialValidityInvalid,
            "أيام الصلاحية يجب ألا تقل عن 1.", "Validity days must be at least 1.");
        ImportErrorCodes.Register(CoreErrorCodes.MaterialSpecsInvalid,
            "خصائص المادة لا تطابق تعريف التصنيف.", "The specs do not match the category definition.");
        ImportErrorCodes.Register(CoreErrorCodes.MaterialDuplicateWarning,
            "توجد مادة مشابهة.", "A similar material exists.");
    }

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
                new EfOutboxWriter(db, tenantContext, sp.GetRequiredService<IClock>()),
                sp.GetServices<IPartyMergeParticipant>());
        });
        services.AddDataProtection();
        services.AddSingleton<ISecretProtector, Construction.Core.Infrastructure.Security.DataProtectionSecretProtector>();
        services.AddScoped<ReferenceUsageChecker>();
        services.AddScoped<IWorkPackageCostCodeValidator, WorkPackageCostCodeValidatorAdapter>();
        services.AddScoped<IZoneService, ZoneService>();
        services.AddScoped<IZoneDirectory, ZoneDirectoryAdapter>();
        services.AddScoped<IWorkPackageDirectory, WorkPackageDirectoryAdapter>();
        services.AddScoped<Construction.Core.Contracts.Queries.IProjectReportSource, Adapters.ProjectReportSource>();
        services.AddScoped<Construction.Core.Contracts.Queries.ICompanyProjectSource, Adapters.CompanyProjectSource>();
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
        services.AddScoped<IMaterialService>(sp =>
        {
            var db = sp.GetRequiredService<CoreDbContext>();
            var tenantContext = sp.GetRequiredService<ITenantContext>();
            var clock = sp.GetRequiredService<IClock>();
            return new MaterialService(
                db,
                sp.GetRequiredService<ICorePlatformGateway>(),
                clock,
                tenantContext,
                new EfOutboxWriter(db, tenantContext, clock),
                sp.GetRequiredService<IUnitConverter>(),
                // material_review_required is off unless switched on (no tenant-settings store yet).
                config.GetValue("Core:Materials:RequireReview", false),
                sp.GetServices<IMaterialMergeParticipant>());
        });
        services.AddScoped<IMaterialCatalog, MaterialCatalogAdapter>();
        // PLT-210: materials are importable through the platform pipeline (dry run, then commit).
        // COR-110: units first, then cost codes, parties and materials, which may refer to them.
        services.AddScoped<IImportTypeHandler>(sp => new Imports.UnitsImportHandler(
            sp.GetRequiredService<CoreDbContext>(),
            sp.GetRequiredService<ITenantContext>(),
            sp.GetRequiredService<IClock>()));
        services.AddScoped<IImportTypeHandler>(sp => new Imports.TradesImportHandler(
            sp.GetRequiredService<CoreDbContext>(),
            sp.GetRequiredService<ITenantContext>(),
            sp.GetRequiredService<IClock>()));
        services.AddScoped<IImportTypeHandler>(sp => new Imports.CostCodesImportHandler(
            sp.GetRequiredService<CoreDbContext>(),
            sp.GetRequiredService<ITenantContext>(),
            sp.GetRequiredService<IClock>()));
        services.AddScoped<IImportTypeHandler>(sp => new Imports.PartiesImportHandler(
            sp.GetRequiredService<CoreDbContext>(),
            sp.GetRequiredService<ITenantContext>(),
            sp.GetRequiredService<ICorePlatformGateway>(),
            sp.GetRequiredService<IClock>(),
            config.GetValue("Core:Parties:RequireReview", false)));
        services.AddScoped<IImportTypeHandler>(sp => new Imports.MaterialsImportHandler(
            sp.GetRequiredService<CoreDbContext>(),
            sp.GetRequiredService<ITenantContext>(),
            sp.GetRequiredService<ICorePlatformGateway>(),
            sp.GetRequiredService<IClock>(),
            config.GetValue("Core:Materials:RequireReview", false)));
        RegisterImportMessages();
        // Register outbox event types and application services
        services.AddSingleton<IOutboxEventTypeRegistration, CoreOutboxEventTypeRegistration>();
        // Activation readiness (BR-COR-15). Other modules add their own IReadinessProvider.
        services.AddScoped<IProjectMembersDirectory, ProjectMembersDirectory>();
        services.AddScoped<IMaterialImportStarter, MaterialImportStarter>();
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
        services.AddScoped<Construction.Platform.Contracts.Tasks.ITaskProjectLookup, CoreTaskProjectLookup>();
        services.AddScoped<Construction.Core.Contracts.Queries.IProjectDirectory, ProjectDirectoryAdapter>();
        services.AddScoped<Construction.Core.Contracts.Queries.ICoreCalendar, CoreCalendarAdapter>();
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

        // COR-E1 services & contract providers
        services.AddScoped<ICompanySettingsService, CompanySettingsService>();
        services.AddScoped<TaxCodeService>();
        services.AddScoped<ITaxCodeService>(sp => sp.GetRequiredService<TaxCodeService>());
        services.AddScoped<ITaxCodeProvider>(sp => sp.GetRequiredService<TaxCodeService>());
        services.AddScoped<FiscalCalendarService>();
        services.AddScoped<IFiscalCalendarService>(sp => sp.GetRequiredService<FiscalCalendarService>());
        services.AddScoped<IFiscalCalendar>(sp => sp.GetRequiredService<FiscalCalendarService>());
        services.AddScoped<ExchangeRateService>();
        services.AddScoped<IExchangeRateService>(sp => sp.GetRequiredService<ExchangeRateService>());
        services.AddScoped<IExchangeRateProvider>(sp => sp.GetRequiredService<ExchangeRateService>());
        services.AddScoped<IHolidayService, HolidayService>();
        services.AddScoped<ICoreHousekeepingService, CoreHousekeepingService>();

        // Spec 02 §9 background jobs (PLT-E12)
        services.AddSingleton<IJob, Jobs.CoreReadinessRefreshJob>();
        services.AddSingleton<IJob, Jobs.CorePartyQualificationExpiryJob>();
        services.AddSingleton<IJob, Jobs.CoreDuplicateScanJob>();
        services.AddSingleton<IJob, Jobs.CoreFxStaleCheckJob>();
        services.AddSingleton<IJob, Jobs.CoreFiscalYearReminderJob>();
        services.AddSingleton<IJob, Jobs.CoreSeedApplyJob>();

        return services;
    }
}

