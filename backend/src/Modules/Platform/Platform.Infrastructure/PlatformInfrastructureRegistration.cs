
using System.Data.Common;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Kernel.Users;
using Construction.Messaging;
using Construction.Persistence;
using Construction.Persistence.Interceptors;

using Construction.Platform.Contracts;
using Construction.Platform.Contracts.Jobs;
using Construction.Platform.Core.Application.Outbox;
using Construction.Platform.Infrastructure.Application;
using Construction.Platform.Infrastructure.Jobs.Outbox;
using Construction.Platform.Infrastructure.Jobs.Runner;
using Construction.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Npgsql;

namespace Construction.Platform.Infrastructure;

public static class PlatformInfrastructureRegistration
{
    public static IServiceCollection AddPlatformInfrastructure(
        this IServiceCollection services, IConfiguration config)
    {
        services.AddPersistenceInfrastructure();
        services.TryAddScoped<IUserContext, NullUserContext>();

        // Time comes from the shared kernel clock, never DateTime.UtcNow. Registered here because the
        // dead-letter admin service and the outbox dispatcher both resolve it on the API path; the
        // Worker path (AddPlatformWorkerJobs) adds the same service, so TryAdd keeps one descriptor.
        services.TryAddSingleton<IClock>(_ => new SystemClock(TimeProvider.System));

        // PLT-106 Identity & Authentication configuration and services
        services.AddOptions<Identity.IdentityOptions>()
            .Bind(config.GetSection(Identity.IdentityOptions.SectionName))
            .PostConfigure<Microsoft.Extensions.Hosting.IHostEnvironment>((options, env) =>
            {
                if (env.IsDevelopment() && string.IsNullOrWhiteSpace(options.JwtSigningKey))
                {
                    options.JwtSigningKey = Identity.IdentityOptions.DevelopmentDefaultSigningKey;
                }
            })
            .Validate<Microsoft.Extensions.Hosting.IHostEnvironment>((options, env) =>
            {
                if (env.IsDevelopment())
                {
                    return true;
                }

                if (string.IsNullOrWhiteSpace(options.JwtSigningKey))
                {
                    return false;
                }

                if (string.Equals(options.JwtSigningKey, Identity.IdentityOptions.DevelopmentDefaultSigningKey, StringComparison.Ordinal))
                {
                    return false;
                }

                if (System.Text.Encoding.UTF8.GetByteCount(options.JwtSigningKey) < 32)
                {
                    return false;
                }

                return true;
            }, "Identity:JwtSigningKey must be configured in non-Development environments (min 256 bits) and cannot use the development fallback.")
            .ValidateOnStart();

        services.AddScoped<Construction.Platform.Core.Domain.Identity.IPasswordHasher, Identity.Argon2idPasswordHasher>();
        services.AddSingleton<Construction.Platform.Core.Domain.Identity.IPasswordPolicyValidator, Identity.PasswordPolicyValidator>();
        services.AddScoped<Construction.Platform.Core.Domain.Identity.ITokenService, Identity.JwtTokenService>();
        services.AddScoped<Construction.Platform.Core.Domain.Identity.IIdentityService, Identity.IdentityService>();
        services.AddScoped<Construction.Platform.Core.Application.Identity.IUserManagementService, Identity.UserManagementService>();
        services.AddScoped<Construction.Platform.Core.Application.Identity.IRefreshTokenOwnerLookup, Identity.RefreshTokenOwnerLookup>();

        // PLT-107: Dynamic RBAC authorization, double-key cache, policy provider, provisioning, and role management
        services.AddMemoryCache();
        services.AddHttpContextAccessor();
        services.AddScoped<Construction.Platform.Core.Application.Identity.IAuthorizationContext, Identity.AuthorizationContext>();
        services.AddScoped<Construction.Platform.Core.Application.Identity.ITenantRoleProvisioner, Identity.TenantRoleProvisioner>();
        services.AddScoped<Construction.Platform.Core.Application.Identity.IRoleService, Identity.RoleService>();
        // PLT-108: Project membership service and request-scoped IProjectContext
        services.AddScoped<Construction.Platform.Core.Application.Identity.IProjectMembershipService, Identity.ProjectMembershipService>();
        services.AddScoped<Construction.Platform.Contracts.Identity.IProjectContext, Identity.ProjectContext>();
        // PLT-110: Module catalogue & runtime entitlement service (double-key cache + transactional mutation)
        services.AddScoped<Entitlements.EntitlementService>();
        services.AddScoped<Construction.Platform.Contracts.Entitlements.IEntitlementService>(
            sp => sp.GetRequiredService<Entitlements.EntitlementService>());
        services.AddScoped<Construction.Platform.Core.Application.Entitlements.IEntitlementManagementService>(
            sp => sp.GetRequiredService<Entitlements.EntitlementService>());
        services.AddScoped<Microsoft.AspNetCore.Authorization.IAuthorizationHandler, Identity.PermissionAuthorizationHandler>();
        services.AddScoped<Microsoft.AspNetCore.Authorization.IAuthorizationHandler, Operators.OperatorPermissionAuthorizationHandler>();
        services.AddSingleton<Microsoft.AspNetCore.Authorization.IAuthorizationPolicyProvider, Identity.PlatformAuthorizationPolicyProvider>();

        // PLT-111: Operator authentication, TOTP MFA, bootstrap, and control-plane services
        services.AddOptions<Operators.OperatorMfaOptions>()
            .Bind(config.GetSection(Operators.OperatorMfaOptions.SectionName))
            .Validate<IHostEnvironment>((options, env) =>
            {
                if (env.IsDevelopment())
                {
                    return true;
                }

                return !string.IsNullOrWhiteSpace(options.MfaEncryptionKey)
                    && !string.Equals(options.MfaEncryptionKey, Operators.OperatorMfaOptions.DevelopmentDefaultMfaKey, StringComparison.Ordinal)
                    && System.Text.Encoding.UTF8.GetByteCount(options.MfaEncryptionKey) >= 32;
            }, "Identity:MfaEncryptionKey must be configured in non-Development environments (min 32 bytes).")
            .ValidateOnStart();

        services.AddOptions<Operators.OperatorBootstrapOptions>()
            .Bind(config.GetSection(Operators.OperatorBootstrapOptions.SectionName));

        services.AddSingleton<Operators.TotpService>();
        services.AddScoped<Construction.Platform.Core.Application.Operators.IOperatorAuthService, Operators.OperatorAuthService>();
        services.AddScoped<Operators.IOperatorBootstrapper, Operators.OperatorBootstrapper>();
        services.AddHostedService<Operators.OperatorBootstrapHostedService>();
        services.TryAddScoped<Construction.Platform.Core.Application.Operators.IUsageMeterReader, Operators.NullUsageMeterReader>();
        services.AddScoped<Construction.Platform.Core.Application.Operators.IOperatorTenantService, Operators.OperatorTenantService>();
        services.AddScoped<Construction.Platform.Core.Application.Operators.IOperatorCatalogService, Operators.OperatorCatalogService>();
        services.AddScoped<Construction.Platform.Core.Application.Operators.IOperatorPlanAndEntitlementService, Operators.OperatorPlanAndEntitlementService>();

        // PLT-107: Production PostgreSQL approver directory (replaces FakeApproverDirectory)
        services.AddScoped<Construction.Platform.Core.Application.Approvals.IApproverDirectory,
            Construction.Platform.Infrastructure.Approvals.PostgresApproverDirectory>();

        // One implementation backs both the dead-letter admin endpoints and the lag metric, so the
        // tenant-scoped RLS transaction is written once.
        // PLT-111 / PLT-209: Resend transactional email and invitation options.
        // Uses ResendEmailSender when Notifications:Resend:ApiKey is configured; otherwise stays fail-closed (UnavailableEmailSender).
        // Rejects the Resend test sender (@resend.dev) in non-Development environments.
        services.AddOptions<Notifications.ResendOptions>()
            .Bind(config.GetSection(Notifications.ResendOptions.SectionName))
            .Validate<IHostEnvironment>((options, env) =>
            {
                if (env.IsDevelopment())
                {
                    return true;
                }

                if (string.IsNullOrWhiteSpace(options.ApiKey))
                {
                    return true;
                }

                return !string.IsNullOrWhiteSpace(options.SenderEmail)
                    && !Notifications.ResendOptions.IsTestSender(options.SenderEmail);
            }, "Notifications:Resend:SenderEmail must be a verified non-@resend.dev address in non-Development environments when Notifications:Resend:ApiKey is configured.")
            .ValidateOnStart();

        services.AddOptions<Notifications.InvitationOptions>()
            .Bind(config.GetSection(Notifications.InvitationOptions.SectionName));

        var resendApiKey = config[$"{Notifications.ResendOptions.SectionName}:ApiKey"];
        if (!string.IsNullOrWhiteSpace(resendApiKey))
        {
            services.TryAddSingleton<Construction.Platform.Core.Application.Notifications.IEmailSender,
                Construction.Platform.Infrastructure.Notifications.ResendEmailSender>();
        }
        else
        {
            services.TryAddSingleton<Construction.Platform.Core.Application.Notifications.IEmailSender,
                Construction.Platform.Infrastructure.Notifications.UnavailableEmailSender>();
        }
        services.TryAddSingleton<Construction.Platform.Core.Application.Notifications.INotificationRecipientResolver,
            Construction.Platform.Infrastructure.Notifications.PostgresNotificationRecipientResolver>();
        services.TryAddSingleton<Construction.Platform.Core.Application.Notifications.INotificationAudienceResolver,
            Construction.Platform.Infrastructure.Notifications.PostgresNotificationAudienceResolver>();
        services.TryAddSingleton<Construction.Platform.Infrastructure.Notifications.PostgresNotificationBackplane>();
        services.TryAddSingleton<Construction.Platform.Core.Application.Notifications.INotificationBroadcaster>(
            sp => sp.GetRequiredService<Construction.Platform.Infrastructure.Notifications.PostgresNotificationBackplane>());
        services.AddHostedService(
            sp => sp.GetRequiredService<Construction.Platform.Infrastructure.Notifications.PostgresNotificationBackplane>());
        services.AddScoped<Construction.Platform.Infrastructure.Notifications.PostgresNotificationService>(sp =>
            new Construction.Platform.Infrastructure.Notifications.PostgresNotificationService(
                sp.GetRequiredService<IConfiguration>(),
                sp.GetRequiredService<ITenantContext>(),
                sp.GetRequiredService<Construction.Platform.Core.Application.Notifications.INotificationRecipientResolver>(),
                sp.GetRequiredService<Construction.Platform.Core.Application.Notifications.IEmailSender>(),
                sp.GetRequiredService<Construction.Platform.Core.Application.Notifications.INotificationBroadcaster>(),
                clock: null,
                auditLog: sp.GetRequiredService<Construction.Platform.Core.Application.Audit.IAuditLog>(),
                userContext: sp.GetRequiredService<IUserContext>()));
        services.AddScoped<Construction.Platform.Infrastructure.Notifications.NotificationDigestService>();
        services.AddScoped<Construction.Platform.Core.Application.Notifications.INotificationSender>(
            sp => sp.GetRequiredService<Construction.Platform.Infrastructure.Notifications.PostgresNotificationService>());
        services.AddScoped<Construction.Platform.Core.Application.Notifications.INotificationReader>(
            sp => sp.GetRequiredService<Construction.Platform.Infrastructure.Notifications.PostgresNotificationService>());
        services.AddScoped<Construction.Platform.Core.Application.Notifications.INotificationDispatcher>(
            sp => sp.GetRequiredService<Construction.Platform.Infrastructure.Notifications.PostgresNotificationService>());
        services.AddScoped<Approvals.PostgresApprovalService>();
        services.AddScoped<Construction.Platform.Core.Application.Approvals.IApprovalService>(
            sp => sp.GetRequiredService<Approvals.PostgresApprovalService>());
        services.AddScoped<IPendingApprovalQuery>(
            sp => sp.GetRequiredService<Approvals.PostgresApprovalService>());
        // PLT-220: Platform Tasks inbox, lifecycle, comments, watchers and approval projection.
        services.AddScoped<Tasks.PostgresTaskService>();
        services.AddScoped<Construction.Platform.Core.Application.Tasks.ITaskService>(
            sp => sp.GetRequiredService<Tasks.PostgresTaskService>());
        services.AddScoped<Construction.Platform.Contracts.Tasks.ITaskQuery>(
            sp => sp.GetRequiredService<Tasks.PostgresTaskService>());
        services.AddScoped<Construction.Platform.Contracts.Tasks.ISystemTaskGateway>(
            sp => sp.GetRequiredService<Tasks.PostgresTaskService>());
        services.AddScoped<Construction.Platform.Contracts.Tasks.ITaskSourceTitleLookup,
            Tasks.CompositeTaskSourceTitleLookup>();
        services.AddScoped<Construction.Platform.Contracts.Tasks.ITaskSourceAccessLookup,
            Tasks.CompositeTaskSourceAccessLookup>();
        services.AddScoped<Construction.Platform.Contracts.IPortfolioPlatformQuery, Portfolio.PortfolioPlatformQuery>();
        services.AddScoped<IApprovalTrendQuery>(
            sp => sp.GetRequiredService<Approvals.PostgresApprovalService>());
        services.AddScoped<IProcurementPlatformGateway, Approvals.ProcurementPlatformGateway>();
        services.AddScoped<ICorePlatformGateway, Core.CorePlatformGateway>();
        services.AddScoped<ICostBudgetPlatformGateway, Cost.CostPlatformGateway>();
        services.AddScoped<IPlanningNumberGateway, Planning.PlanningNumberGateway>();
        // PLT-207: fail-closed provider-neutral adapters. When UploadThing credentials are configured
        // (Files:UploadThing:Token or ApiKey+AppId), register UploadThingObjectStorage. Program.cs swaps
        // the in-memory storage and fake access checker only in Development.
        services.AddOptions<Files.UploadThingOptions>()
            .Bind(config.GetSection(Files.UploadThingOptions.SectionName));
        services.AddHttpClient(Files.UploadThingObjectStorage.HttpClientName);
        var uploadThingOptions = config.GetSection(Files.UploadThingOptions.SectionName).Get<Files.UploadThingOptions>()
            ?? new Files.UploadThingOptions();
        if (string.IsNullOrWhiteSpace(uploadThingOptions.Token))
        {
            uploadThingOptions.Token = config["UPLOADTHING_TOKEN"];
        }

        if (uploadThingOptions.IsConfigured)
        {
            services.PostConfigure<Files.UploadThingOptions>(opt =>
            {
                if (string.IsNullOrWhiteSpace(opt.Token))
                {
                    opt.Token = config["UPLOADTHING_TOKEN"];
                }
            });
            services.TryAddSingleton<Construction.Platform.Core.Application.Files.IObjectStorage,
                Construction.Platform.Infrastructure.Files.UploadThingObjectStorage>();
        }
        else
        {
            services.TryAddSingleton<Construction.Platform.Core.Application.Files.IObjectStorage,
                Construction.Platform.Infrastructure.Files.UnavailableObjectStorage>();
        }
        var scannerProvider = config[Files.ClamAvOptions.ProviderSectionKey];
        if (string.Equals(scannerProvider, Files.ClamAvOptions.ProviderName, StringComparison.OrdinalIgnoreCase))
        {
            services.AddOptions<Files.ClamAvOptions>()
                .Bind(config.GetSection(Files.ClamAvOptions.SectionName))
                .ValidateDataAnnotations()
                .Validate(o => !string.IsNullOrWhiteSpace(o.Host),
                    "Files:ClamAV:Host is required when Files:Scanner:Provider is 'ClamAV'.")
                .Validate(o => o.Port is >= 1 and <= 65535,
                    "Files:ClamAV:Port must be between 1 and 65535.")
                .Validate(o => o.TimeoutSeconds is >= 1 and <= 300,
                    "Files:ClamAV:TimeoutSeconds must be between 1 and 300.")
                .Validate(o => o.MaxStreamBytes > 0,
                    "Files:ClamAV:MaxStreamBytes must be positive.")
                .Validate(o => o.ChunkSizeBytes is >= 1024 and <= 1024 * 1024,
                    "Files:ClamAV:ChunkSizeBytes must be between 1024 and 1048576.")
                .ValidateOnStart();
            services.TryAddSingleton<Construction.Platform.Core.Application.Files.IFileScanner,
                Construction.Platform.Infrastructure.Files.ClamAvFileScanner>();
        }
        else
        {
            services.TryAddSingleton<Construction.Platform.Core.Application.Files.IFileScanner,
                Construction.Platform.Infrastructure.Files.UnavailableFileScanner>();
        }
        services.TryAddSingleton<Construction.Platform.Core.Application.Files.IFileAccessChecker,
            Construction.Platform.Infrastructure.Files.PostgresFileAccessChecker>();
        services.AddOptions<Files.FileAdapterReadiness>()
            .Configure<IHostEnvironment,
                Construction.Platform.Core.Application.Files.IObjectStorage,
                Construction.Platform.Core.Application.Files.IFileScanner,
                Construction.Platform.Core.Application.Files.IFileAccessChecker>((readiness, env, storage, scanner, access) =>
                readiness.Ready = Files.FileAdapterReadinessRule.IsReady(env, storage, scanner, access))
            .Validate(r => r.Ready,
                "File object storage, malware scanner and file access checker must be configured with real adapters outside Development (PLT-207).")
            .ValidateOnStart();
        services.AddScoped<Construction.Platform.Infrastructure.Files.PostgresFileService>();
        services.AddScoped<Construction.Platform.Core.Application.Files.IFileService>(
            sp => sp.GetRequiredService<Construction.Platform.Infrastructure.Files.PostgresFileService>());
        services.AddScoped<Construction.Platform.Contracts.IRecordFileQuery,
            Construction.Platform.Infrastructure.Files.RecordFileQuery>();
        services.AddScoped<Construction.Platform.Contracts.IFileEvidenceGateway,
            Construction.Platform.Infrastructure.Files.FileEvidenceGateway>();

        // PLT-109: Append-only hash-chained audit writer, query/verify service, record-level access, and backfill runner.
        services.AddOptions<Audit.AuditOptions>()
            .Bind(config.GetSection(Audit.AuditOptions.SectionName));
        services.AddScoped<Audit.PostgresAuditLog>();
        services.AddScoped<Construction.Platform.Core.Application.Audit.IAuditLog>(
            sp => sp.GetRequiredService<Audit.PostgresAuditLog>());
        services.AddScoped<Construction.Platform.Contracts.Audit.IAuditWriter>(
            sp => sp.GetRequiredService<Audit.PostgresAuditLog>());
        services.AddScoped<Construction.Kernel.Audit.IAuditTrailWriter>(
            sp => sp.GetRequiredService<Audit.PostgresAuditLog>());
        services.AddScoped<Construction.Platform.Core.Application.Audit.IAuditQueryService,
            Audit.PostgresAuditQueryService>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<
            Construction.Platform.Contracts.Audit.IAuditRecordAccessChecker,
            Audit.PlatformAuditRecordAccessChecker>());
        services.AddScoped<Construction.Platform.Core.Application.Audit.IAuditRecordAccessEvaluator,
            Audit.CompositeAuditRecordAccessChecker>();
        services.AddScoped<Audit.AuditChainBackfillRunner>();
        services.AddScoped<Audit.AuditChainBackfillOrchestrator>();
        services.AddScoped<Construction.Platform.Core.Application.NumberSeries.INumberSeriesStore,
            Construction.Platform.Infrastructure.NumberSeries.PostgresNumberSeriesStore>();
        services.AddSingleton<Construction.Platform.Core.Application.NumberSeries.INumberAllocator,
            Construction.Platform.Infrastructure.NumberSeries.PostgresNumberAllocator>();

        services.AddScoped<DeadLetterService>();
        services.AddScoped<Construction.Web.Idempotency.IIdempotencyStore,
            Construction.Platform.Infrastructure.Idempotency.PostgresIdempotencyStore>();
        services.AddScoped<IDeadLetterStore>(sp => sp.GetRequiredService<DeadLetterService>());
        services.AddScoped<IOutboxMetricsStore>(sp => sp.GetRequiredService<DeadLetterService>());

        services.AddDbContext<PlatformDbContext>((sp, o) => o
            .UseNpgsql(
                config.GetConnectionString("Default"),
                n => n.MigrationsHistoryTable(
                    "__ef_migrations_history",
                    PlatformDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .AddPersistenceInterceptors(sp));

        // Transactional outbox writer shares the module DbContext / caller transaction.
        services.AddScoped<IOutbox>(sp => new EfOutboxWriter(
            sp.GetRequiredService<PlatformDbContext>(),
            sp.GetRequiredService<ITenantContext>()));

        // PostgreSQL store for processed events (PLT-201).
        var connectionString = config.GetConnectionString("Default")
            ?? throw new InvalidOperationException(
                "Connection string 'Default' is not configured.");

        services.AddSingleton<IProcessedEventStore>(_ =>
            new DbProcessedEventStore(
                cancellationToken =>
                    Task.FromResult<DbConnection>(
                        new NpgsqlConnection(connectionString)),
                transactionBegun: SingleContextTransactionGuardInterceptor.ForgetPreviousOwner));

        // PLT-210 import pipeline. The API host serves the import endpoints, so the reader and the
        // service belong to the shared infrastructure registration, not to the Worker-only block;
        // registering them only for jobs left every import endpoint without a resolvable service.
        services.AddSingleton(new Imports.Parsing.ImportLimits());
        services.AddSingleton<Construction.Platform.Core.Application.Imports.IImportFileReader,
            Imports.ImportFileReader>();
        services.AddScoped<Construction.Platform.Contracts.IImportService,
            Imports.ImportService>();
        services.AddScoped<Construction.Platform.Contracts.IContractsNumberGateway,
            Contracts.ContractsNumberGateway>();
        services.AddScoped<Construction.Platform.Contracts.IContractsPlatformGateway,
            Contracts.ContractsPlatformGateway>();
        services.AddSingleton<Construction.Platform.Contracts.IContractsNotificationGateway,
            Contracts.ContractsNotificationGateway>();
        services.AddSingleton<Construction.Platform.Contracts.INotificationProducerGateway,
            Notifications.NotificationProducerGateway>();
        services.AddScoped<Construction.Platform.Contracts.Identity.IProjectVisibilityService,
            Identity.ProjectVisibilityService>();

        return services;
    }

    /// <summary>
    /// Registers Platform jobs and the hand-written job runner (PLT-203).
    /// Only call from Worker when Modules:Platform is enabled.
    /// </summary>
    public static IServiceCollection AddPlatformWorkerJobs(
        this IServiceCollection services, IConfiguration config, bool allowInMemoryStores = false)
    {
        var moduleOptions = BindModuleOptions(config);
        services.AddSingleton(moduleOptions);
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<IClock>(_ => new SystemClock(TimeProvider.System));
        // Note: PLT-203 gap — DictionaryTenantJobEnablement is non-persistent;
        // replace with database-backed enablement when tenant job configuration table is added.
        services.AddSingleton<ITenantJobEnablement>(
            _ => new DictionaryTenantJobEnablement());
        services.AddSingleton<IJob, PlatformHeartbeatJob>();
        services.AddSingleton<IJob, IdempotencyPurgeJob>();
        services.AddSingleton<IJob, DeadLetterPurgeJob>();
        services.AddSingleton<IJob, ProcessedEventsPurgeJob>();
        services.AddSingleton<IJob, NotificationDispatchJob>();
        services.AddSingleton<IJob, NotificationDigestJob>();
        services.AddSingleton<IJob, Construction.Platform.Infrastructure.Jobs.Runner.FileScanJob>();
        services.AddSingleton<IJob, Imports.Jobs.ImportParseJob>();
        services.AddSingleton<IJob, Imports.Jobs.ImportPurgeJob>();
        services.AddHostedService<Imports.ImportTypeSynchronizer>();
        services.AddSingleton<IJob, AuditChainVerifyJob>();
        services.AddSingleton<IJob, TaskSnoozeReleaseJob>();

        // PLT-220: approval request/outcome projection into Platform tasks.
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<Approvals.ApprovalRequestedEventV1>,
            Tasks.ApprovalTaskRequestedHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<Construction.Platform.Contracts.ApprovalOutcomeEvent>,
            Tasks.ApprovalOutcomeTaskHandler>());

        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<Identity.SensitivePermissionGrantedEvent>,
            Identity.SensitivePermissionGrantedNotificationHandler>());

        // PLT-209 Phase 3: approval requested and decision notifications.
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<Approvals.ApprovalRequestedEventV1>,
            Notifications.ApprovalRequestedNotificationHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<Construction.Platform.Contracts.ApprovalOutcomeEvent>,
            Notifications.ApprovalDecisionNotificationHandler>());

        // PLT-209 Phase 5: only the Platform events that exist today. Suspension and provisioning
        // events have no producer yet and are a D1 follow-up.
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<Construction.Platform.Contracts.Operators.UserInvitedEvent>,
            Notifications.UserInvitedNotificationHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<Construction.Platform.Contracts.Operators.PlanChangedEvent>,
            Notifications.TenantPlanChangedNotificationHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<Construction.Platform.Contracts.Entitlements.EntitlementChangedEvent>,
            Notifications.EntitlementChangedNotificationHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IEventHandler<Files.FileScanOutcomeEvent>,
            Files.FileScanNotificationHandler>());

        services.AddSingleton<IOutboxConsumerRegistry>(sp =>
        {
            var registry = new CompositeOutboxConsumerRegistry(
                sp,
                sp.GetService<Microsoft.Extensions.Logging.ILogger<CompositeOutboxConsumerRegistry>>());
            RegisterPlatformOutboxEvents(registry);
            foreach (var registration in sp.GetServices<IOutboxEventTypeRegistration>())
            {
                registration.RegisterEventTypes(registry);
            }
            return registry;
        });
        services.AddSingleton<IOutboxRepository>(sp =>
        {
            var conf = sp.GetRequiredService<IConfiguration>();
            var connStr = conf.GetConnectionString("OutboxDispatcher")
                ?? conf.GetConnectionString("Default")
                ?? throw new InvalidOperationException("Connection string is not configured.");
            return new PostgresOutboxRepository(_ => Task.FromResult<DbConnection>(new NpgsqlConnection(connStr)));
        });

        // Production default is PostgreSQL. The in-memory adapters exist for tests and for an
        // explicitly-enabled development run, and are refused outside Development/Test (§8.5).
        var useInMemory = UseInMemoryAdapter(config, "Platform:Jobs:Store", allowInMemoryStores);
        services.AddSingleton<IJobRunStore>(_ => useInMemory
            ? new InMemoryJobRunStore()
            : new PostgresJobRunStore(JobConnectionFactory(config)));
        services.AddSingleton<IJobLock>(_ => useInMemory
            ? new InMemoryJobLock()
            : new PostgresJobLock(JobConnectionFactory(config)));

        services.AddSingleton(sp => new JobCatalog(
            sp.GetServices<IJob>(),
            sp.GetRequiredService<ModuleJobOptions>()));
        services.AddSingleton<JobRunner>();

        return services;
    }

    /// <summary>
    /// Explicitly registers Platform integration event payload types with <see cref="IOutboxConsumerRegistry"/>
    /// so <see cref="CompositeOutboxConsumerRegistry"/> resolves typed <see cref="IEventHandler{TEvent}"/> consumers
    /// rather than logging and discarding unregistered event types.
    /// </summary>
    public static void RegisterPlatformOutboxEvents(IOutboxConsumerRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        registry.RegisterEventType(
            Identity.SensitivePermissionGrantedEvent.EventTypeName,
            typeof(Identity.SensitivePermissionGrantedEvent));
        registry.RegisterEventType(
            AuditChainBrokenEvent.EventTypeName,
            typeof(AuditChainBrokenEvent));
        registry.RegisterEventType(ApprovalOutcomeEvent.ApprovedEventType, typeof(ApprovalOutcomeEvent));
        registry.RegisterEventType(ApprovalOutcomeEvent.RejectedEventType, typeof(ApprovalOutcomeEvent));
        registry.RegisterEventType(
            Approvals.ApprovalRequestedEventV1.EventTypeName,
            typeof(Approvals.ApprovalRequestedEventV1));
        registry.RegisterEventType(
            Construction.Platform.Contracts.Operators.UserInvitedEvent.EventTypeName,
            typeof(Construction.Platform.Contracts.Operators.UserInvitedEvent));
        registry.RegisterEventType(
            Construction.Platform.Contracts.Operators.PlanChangedEvent.EventTypeName,
            typeof(Construction.Platform.Contracts.Operators.PlanChangedEvent));
        registry.RegisterEventType(
            Construction.Platform.Contracts.Entitlements.EntitlementChangedEvent.EventTypeName,
            typeof(Construction.Platform.Contracts.Entitlements.EntitlementChangedEvent));
        registry.RegisterEventType(
            Files.FileScanOutcomeEvent.EventTypeName,
            typeof(Files.FileScanOutcomeEvent));
    }

    /// <summary>
    /// Chooses a test adapter only when the configuration explicitly asks for it; refusing in
    /// production stops an in-memory store from silently replacing database persistence.
    /// </summary>
    private static bool UseInMemoryAdapter(IConfiguration config, string key, bool allowInMemory)
    {
        if (!string.Equals(config[key], "InMemory", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (!allowInMemory)
        {
            throw new InvalidOperationException(
                $"'{key}=InMemory' is only allowed in Development or Test; refusing in this environment.");
        }

        return true;
    }

    private static Func<CancellationToken, Task<DbConnection>> JobConnectionFactory(IConfiguration config)
    {
        var connectionString = config.GetConnectionString("Default")
            ?? throw new InvalidOperationException("Connection string 'Default' is not configured.");

        return _ => Task.FromResult<DbConnection>(new NpgsqlConnection(connectionString));
    }

    public static ModuleJobOptions BindModuleOptions(IConfiguration config)
    {
        static bool Flag(IConfiguration c, string key, bool defaultValue)
        {
            var raw = c[key];
            return bool.TryParse(raw, out var v) ? v : defaultValue;
        }

        return new ModuleJobOptions
        {
            Platform = Flag(config, "Modules:Platform", true),
            Cost = Flag(config, "Modules:Cost", false),
            Cash = Flag(config, "Modules:Cash", false),
            Reporting = Flag(config, "Modules:Reporting", false),
            Core = Flag(config, "Modules:Core", false),
            Contracts = Flag(config, "Modules:Contracts", false),
            Planning = Flag(config, "Modules:Planning", false),
            Procurement = Flag(config, "Modules:Procurement", false)
        };
    }
}
