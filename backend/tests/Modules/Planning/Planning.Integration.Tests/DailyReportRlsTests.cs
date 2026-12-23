using System.Data.Common;
using System.Text.Json;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Core.Contracts.Queries;
using Construction.Cost.Contracts.Queries;
using Construction.Platform.Contracts;
using Construction.Platform.Contracts.Identity;
using Construction.Planning.Contracts.Dtos;
using Construction.Planning.Infrastructure.DailyReports;
using Construction.Planning.Infrastructure.SiteRequests;
using Construction.Planning.Infrastructure.Progress;
using Construction.Planning.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;

namespace Construction.Planning.Integration.Tests;

public sealed class DailyReportRlsTests
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    [LivePostgresFact]
    public async Task Stage_method_uses_locked_server_weights_and_freezes_configuration_after_progress()
    {
        await using var container = new PostgreSqlBuilder("postgres:18")
            .WithDatabase("planning_stage_test").WithUsername("postgres").WithPassword("postgres").Build();
        await container.StartAsync();
        await using var connection = new NpgsqlConnection(container.GetConnectionString());
        await connection.OpenAsync();
        var tenantId = Guid.NewGuid();
        var projectId = Guid.NewGuid();
        var wpId = Guid.NewGuid();
        var scheduleId = Guid.NewGuid();
        var activityId = Guid.NewGuid();
        await using (var bootstrap = connection.CreateCommand())
        {
            bootstrap.CommandText = """
                CREATE ROLE app NOLOGIN;
                CREATE SCHEMA core; CREATE SCHEMA platform;
                CREATE TABLE core.projects (tenant_id uuid NOT NULL, id uuid NOT NULL, UNIQUE (tenant_id, id));
                CREATE TABLE core.work_packages (tenant_id uuid NOT NULL, id uuid NOT NULL, project_id uuid NOT NULL, UNIQUE (tenant_id, id));
                CREATE TABLE core.zones (tenant_id uuid NOT NULL, id uuid NOT NULL, UNIQUE (tenant_id, id));
                CREATE TABLE platform.outbox (
                    id uuid PRIMARY KEY, tenant_id uuid NOT NULL, aggregate_type text NOT NULL,
                    aggregate_id uuid NOT NULL, aggregate_version bigint NOT NULL, type text NOT NULL,
                    payload jsonb NOT NULL, occurred_at timestamptz NOT NULL, attempts int NOT NULL DEFAULT 0,
                    next_attempt_at timestamptz NOT NULL DEFAULT now(), locked_by text, locked_until timestamptz,
                    dispatched_at timestamptz, dead_at timestamptz, correlation_id uuid NOT NULL,
                    causation_id uuid, actor_id uuid, project_id uuid);
                INSERT INTO core.projects VALUES (@tenant, @project);
                INSERT INTO core.work_packages VALUES (@tenant, @wp, @project);
                """;
            bootstrap.Parameters.AddWithValue("tenant", tenantId);
            bootstrap.Parameters.AddWithValue("project", projectId);
            bootstrap.Parameters.AddWithValue("wp", wpId);
            await bootstrap.ExecuteNonQueryAsync();
        }
        var options = new DbContextOptionsBuilder<PlanningDbContext>()
            .UseNpgsql(container.GetConnectionString(), npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history", "planning"))
            .UseSnakeCaseNamingConvention().Options;
        var tenant = new AsyncLocalTenantContext();
        tenant.SetTenant(new TenantId(tenantId));
        await using var db = new PlanningDbContext(options, tenant);
        await db.Database.MigrateAsync();
        await using (var seed = connection.CreateCommand())
        {
            seed.CommandText = """
                INSERT INTO planning.schedules
                    (id, tenant_id, project_id, name, start_date, data_date, is_dirty, status, revision, created_at, updated_at)
                VALUES (@schedule, @tenant, @project, 'schedule', DATE '2026-12-01', DATE '2026-12-01', false, 'active', 1, now(), now());
                INSERT INTO planning.activities
                    (id, tenant_id, schedule_id, project_id, work_package_id, wbs_code, activity_code,
                     name_en, type, duration_days, is_critical, is_pinned, is_deleted, created_at, updated_at)
                VALUES (@activity, @tenant, @schedule, @project, @wp, '1', 'A1', 'Activity', 'task', 5, false, false, false, now(), now());
                """;
            seed.Parameters.AddWithValue("tenant", tenantId);
            seed.Parameters.AddWithValue("project", projectId);
            seed.Parameters.AddWithValue("wp", wpId);
            seed.Parameters.AddWithValue("schedule", scheduleId);
            seed.Parameters.AddWithValue("activity", activityId);
            await seed.ExecuteNonQueryAsync();
        }
        var workPackages = new InMemoryWorkPackageDirectory();
        workPackages.Add(new WorkPackageReference(wpId, projectId, "active", "stage"));
        var stageService = new WorkPackageStageService(db, new AllowProject(), workPackages, tenant);
        var configured = await stageService.ConfigureAsync(projectId, wpId, new ConfigureWorkPackageStagesInput(
            [new("Structure", 40m), new("Finishes", 60m)]));
        Assert.True(configured.IsSuccess);
        var stages = configured.Value;
        Assert.Equal(100m, stages.Sum(x => x.WeightPct));

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        { ["Planning:TimeZone"] = "Africa/Cairo", ["Planning:PhotoRequiredForProgress"] = "false" }).Build();
        var settings = new Construction.Planning.Infrastructure.Settings.PlanningSettingsService(db, tenant,
            new AllowProject(), configuration);
        var progress = new ProgressEntryService(db, tenant, new AllowProject(), new FakeNumbers(), workPackages,
            new InMemoryApprovedBudgetWeights(), new FixedClock(new DateTimeOffset(2026, 12, 5, 10, 0, 0, TimeSpan.Zero)), configuration,
            settings, new AllowAllFiles());
        var created = await progress.CreateAsync(Guid.NewGuid(), new CreateProgressEntryInput(activityId,
            new DateOnly(2026, 12, 5), null, null, null,
            [new(stages[0].Id, 100m), new(stages[1].Id, 50m)]));
        Assert.True(created.IsSuccess);
        Assert.Equal("stage", created.Value.Method);
        Assert.Equal(70m, created.Value.ReportedPct);
        var changed = await stageService.ConfigureAsync(projectId, wpId, new ConfigureWorkPackageStagesInput(
            [new("Structure", 50m), new("Finishes", 50m)]));
        Assert.True(changed.IsFailure);
        Assert.Equal("planning.stage_configuration_frozen", changed.Error.Code);
        db.ChangeTracker.Clear();
        var retrievedStages = await stageService.GetAsync(projectId, wpId);
        Assert.True(retrievedStages.IsSuccess);
        Assert.Equal(stages.Select(x => x.Id), retrievedStages.Value.Select(x => x.Id));
    }

    [LivePostgresFact]
    public async Task Quantity_progress_verification_emits_verified_rollups_transactionally()
    {
        await using var container = new PostgreSqlBuilder("postgres:18")
            .WithDatabase("planning_progress_test").WithUsername("postgres").WithPassword("postgres").Build();
        await container.StartAsync();
        await using var connection = new NpgsqlConnection(container.GetConnectionString());
        await connection.OpenAsync();
        var tenantId = Guid.NewGuid();
        var projectId = Guid.NewGuid();
        var wpId = Guid.NewGuid();
        var scheduleId = Guid.NewGuid();
        var activityId = Guid.NewGuid();
        await using (var bootstrap = connection.CreateCommand())
        {
            bootstrap.CommandText = """
                CREATE ROLE app NOLOGIN;
                CREATE SCHEMA core; CREATE SCHEMA platform;
                CREATE TABLE core.projects (tenant_id uuid NOT NULL, id uuid NOT NULL, UNIQUE (tenant_id, id));
                CREATE TABLE core.work_packages (tenant_id uuid NOT NULL, id uuid NOT NULL, UNIQUE (tenant_id, id));
                CREATE TABLE core.zones (tenant_id uuid NOT NULL, id uuid NOT NULL, UNIQUE (tenant_id, id));
                CREATE TABLE platform.outbox (
                    id uuid PRIMARY KEY, tenant_id uuid NOT NULL, aggregate_type text NOT NULL,
                    aggregate_id uuid NOT NULL, aggregate_version bigint NOT NULL, type text NOT NULL,
                    payload jsonb NOT NULL, occurred_at timestamptz NOT NULL, attempts int NOT NULL DEFAULT 0,
                    next_attempt_at timestamptz NOT NULL DEFAULT now(), locked_by text, locked_until timestamptz,
                    dispatched_at timestamptz, dead_at timestamptz, correlation_id uuid NOT NULL,
                    causation_id uuid, actor_id uuid, project_id uuid);
                INSERT INTO core.projects VALUES (@tenant, @project);
                INSERT INTO core.work_packages VALUES (@tenant, @wp);
                """;
            bootstrap.Parameters.AddWithValue("tenant", tenantId);
            bootstrap.Parameters.AddWithValue("project", projectId);
            bootstrap.Parameters.AddWithValue("wp", wpId);
            await bootstrap.ExecuteNonQueryAsync();
        }
        var options = new DbContextOptionsBuilder<PlanningDbContext>()
            .UseNpgsql(container.GetConnectionString(), npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history", "planning"))
            .UseSnakeCaseNamingConvention().Options;
        var tenant = new AsyncLocalTenantContext();
        tenant.SetTenant(new TenantId(tenantId));
        await using var db = new PlanningDbContext(options, tenant);
        await db.Database.MigrateAsync();
        await using (var seed = connection.CreateCommand())
        {
            seed.CommandText = """
                INSERT INTO planning.schedules
                    (id, tenant_id, project_id, name, start_date, data_date, is_dirty, status, revision, created_at, updated_at)
                VALUES (@schedule, @tenant, @project, 'schedule', DATE '2026-12-01', DATE '2026-12-01', false, 'active', 1, now(), now());
                INSERT INTO planning.activities
                    (id, tenant_id, schedule_id, project_id, work_package_id, wbs_code, activity_code,
                     name_en, type, duration_days, planned_quantity, unit_code, is_critical, is_pinned, is_deleted, created_at, updated_at)
                VALUES (@activity, @tenant, @schedule, @project, @wp, '1', 'A1', 'Activity', 'task', 5, 100, 'm2', false, false, false, now(), now());
                """;
            seed.Parameters.AddWithValue("tenant", tenantId);
            seed.Parameters.AddWithValue("project", projectId);
            seed.Parameters.AddWithValue("wp", wpId);
            seed.Parameters.AddWithValue("schedule", scheduleId);
            seed.Parameters.AddWithValue("activity", activityId);
            await seed.ExecuteNonQueryAsync();
        }
        var workPackages = new InMemoryWorkPackageDirectory();
        workPackages.Add(new WorkPackageReference(wpId, projectId, "active", "quantity"));
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        { ["Planning:TimeZone"] = "Africa/Cairo", ["Planning:PhotoRequiredForProgress"] = "false" }).Build();
        var settings = new Construction.Planning.Infrastructure.Settings.PlanningSettingsService(db, tenant,
            new AllowProject(), configuration);
        var service = new ProgressEntryService(db, tenant, new AllowProject(), new FakeNumbers(), workPackages,
            new InMemoryApprovedBudgetWeights(), new FixedClock(new DateTimeOffset(2026, 12, 5, 10, 0, 0, TimeSpan.Zero)), configuration,
            settings, new AllowAllFiles());
        var author = Guid.NewGuid();
        var created = await service.CreateAsync(author, new CreateProgressEntryInput(activityId, new DateOnly(2026, 12, 5), 40m, "m2", null));
        Assert.True(created.IsSuccess);
        Assert.Null(created.Value.VerifiedPct);
        var rejectedSelfVerification = await service.VerifyAsync(author, created.Value.Id, created.Value.RowVersion, new(null));
        Assert.True(rejectedSelfVerification.IsFailure);
        db.ChangeTracker.Clear();
        var verified = await service.VerifyAsync(Guid.NewGuid(), created.Value.Id, created.Value.RowVersion, new(35m));
        Assert.True(verified.IsSuccess);
        Assert.Equal(35m, verified.Value.VerifiedPct);
        Assert.Equal(40m, verified.Value.ReportedPct);
        await using var query = connection.CreateCommand();
        query.CommandText = "SELECT payload ->> 'activityPctVerified', payload ->> 'wpPctVerified', payload ->> 'projectPctVerified', payload ->> 'weightBasis' FROM platform.outbox WHERE type='planning.progress.verified.v1'";
        await using var reader = await query.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal(35m, decimal.Parse(reader.GetString(0), System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(35m, decimal.Parse(reader.GetString(1), System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(35m, decimal.Parse(reader.GetString(2), System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal("equal", reader.GetString(3));
        Assert.False(await reader.ReadAsync());
    }
    [LivePostgresFact]
    public async Task Confirmed_site_request_emits_pricing_to_outbox_but_hides_prices_in_response()
    {
        await using var container = new PostgreSqlBuilder("postgres:18")
            .WithDatabase("planning_site_test").WithUsername("postgres").WithPassword("postgres").Build();
        await container.StartAsync();
        await using var connection = new NpgsqlConnection(container.GetConnectionString());
        await connection.OpenAsync();
        var tenantId = Guid.NewGuid();
        var projectId = Guid.NewGuid();
        var wpId = Guid.NewGuid();
        await using (var bootstrap = connection.CreateCommand())
        {
            bootstrap.CommandText = """
                CREATE ROLE app NOLOGIN;
                CREATE SCHEMA core;
                CREATE SCHEMA platform;
                CREATE TABLE core.projects (tenant_id uuid NOT NULL, id uuid NOT NULL, UNIQUE (tenant_id, id));
                CREATE TABLE core.work_packages (tenant_id uuid NOT NULL, id uuid NOT NULL, UNIQUE (tenant_id, id));
                CREATE TABLE core.zones (tenant_id uuid NOT NULL, id uuid NOT NULL, UNIQUE (tenant_id, id));
                CREATE TABLE platform.outbox (
                    id uuid PRIMARY KEY, tenant_id uuid NOT NULL, aggregate_type text NOT NULL,
                    aggregate_id uuid NOT NULL, aggregate_version bigint NOT NULL, type text NOT NULL,
                    payload jsonb NOT NULL, occurred_at timestamptz NOT NULL, attempts int NOT NULL DEFAULT 0,
                    next_attempt_at timestamptz NOT NULL DEFAULT now(), locked_by text, locked_until timestamptz,
                    dispatched_at timestamptz, dead_at timestamptz, correlation_id uuid NOT NULL,
                    causation_id uuid, actor_id uuid, project_id uuid);
                INSERT INTO core.projects VALUES (@tenant, @project);
                INSERT INTO core.work_packages VALUES (@tenant, @wp);
                """;
            bootstrap.Parameters.AddWithValue("tenant", tenantId);
            bootstrap.Parameters.AddWithValue("project", projectId);
            bootstrap.Parameters.AddWithValue("wp", wpId);
            await bootstrap.ExecuteNonQueryAsync();
        }
        var options = new DbContextOptionsBuilder<PlanningDbContext>()
            .UseNpgsql(container.GetConnectionString(), npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history", "planning"))
            .UseSnakeCaseNamingConvention().Options;
        var tenant = new AsyncLocalTenantContext();
        tenant.SetTenant(new TenantId(tenantId));
        await using var db = new PlanningDbContext(options, tenant);
        await db.Database.MigrateAsync();
        var workPackages = new InMemoryWorkPackageDirectory();
        workPackages.Add(new WorkPackageReference(wpId, projectId, "active", "quantity"));
        var clock = new FixedClock(new DateTimeOffset(2026, 12, 5, 10, 0, 0, TimeSpan.Zero));
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        { ["Planning:TimeZone"] = "Africa/Cairo" }).Build();
        var settings = new Construction.Planning.Infrastructure.Settings.PlanningSettingsService(db, tenant, new AllowProject(allowPrice: false), configuration);
        var budgetStatus = new InMemoryBudgetStatusQuery();
        var service = new SiteRequestService(db, tenant, new AllowProject(allowPrice: false), new FakeNumbers(),
            workPackages, new AllowZone(), new AllowCostCode(), clock, settings, budgetStatus,
            new Construction.Planning.Contracts.NullSiteRequestPurchaseRequestQuery());
        var author = Guid.NewGuid();
        var costCode = Guid.NewGuid();
        var date = new DateOnly(2026, 12, 6);
        var input = new CreateSiteRequestInput(projectId, wpId, null, null, Guid.NewGuid(), date,
            "material", "normal", "EGP", [new SiteRequestLineInput(costCode, null, "cement", 4, "bag", date, 20)]);
        var created = await service.CreateAsync(author, input);
        Assert.True(created.IsSuccess);
        Assert.Null(Assert.Single(created.Value.Lines).EstimatedUnitPrice);
        Assert.DoesNotContain("estimatedUnitPrice", JsonSerializer.Serialize(created.Value, JsonOptions));
        var submitted = await service.SubmitAsync(author, created.Value.Id, created.Value.RowVersion);
        Assert.True(submitted.IsSuccess);
        var sameUser = await service.ConfirmAsync(author, created.Value.Id, submitted.Value.RowVersion, new(null, false));
        Assert.True(sameUser.IsFailure);
        var confirmed = await service.ConfirmAsync(Guid.NewGuid(), created.Value.Id, submitted.Value.RowVersion, new(null, false));
        Assert.True(confirmed.IsSuccess);
        Assert.Null(Assert.Single(confirmed.Value.Lines).EstimatedUnitPrice);
        await using var query = connection.CreateCommand();
        query.CommandText = "SELECT payload ->> 'currency', payload -> 'lines' -> 0 ->> 'costCodeId', payload -> 'lines' -> 0 ->> 'estimatedUnitPrice' FROM platform.outbox WHERE type='planning.site_request.confirmed.v1'";
        await using var reader = await query.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal("EGP", reader.GetString(0));
        Assert.Equal(costCode.ToString(), reader.GetString(1));
        Assert.Equal(20m, decimal.Parse(reader.GetString(2), System.Globalization.CultureInfo.InvariantCulture));
        Assert.False(await reader.ReadAsync());
    }
    [LivePostgresFact]
    public async Task Submit_persists_report_and_event_and_rejects_duplicate_day()
    {
        await using var container = new PostgreSqlBuilder("postgres:18")
            .WithDatabase("planning_report_test").WithUsername("postgres").WithPassword("postgres").Build();
        await container.StartAsync();
        await using var connection = new NpgsqlConnection(container.GetConnectionString());
        await connection.OpenAsync();
        await using (var bootstrap = connection.CreateCommand())
        {
            bootstrap.CommandText = """
                CREATE ROLE app NOLOGIN;
                CREATE SCHEMA core;
                CREATE SCHEMA platform;
                CREATE TABLE core.projects (tenant_id uuid NOT NULL, id uuid NOT NULL, UNIQUE (tenant_id, id));
                CREATE TABLE core.work_packages (tenant_id uuid NOT NULL, id uuid NOT NULL, UNIQUE (tenant_id, id));
                CREATE TABLE core.zones (tenant_id uuid NOT NULL, id uuid NOT NULL, UNIQUE (tenant_id, id));
                CREATE TABLE platform.outbox (
                    id uuid PRIMARY KEY, tenant_id uuid NOT NULL, aggregate_type text NOT NULL,
                    aggregate_id uuid NOT NULL, aggregate_version bigint NOT NULL, type text NOT NULL,
                    payload jsonb NOT NULL, occurred_at timestamptz NOT NULL, attempts int NOT NULL DEFAULT 0,
                    next_attempt_at timestamptz NOT NULL DEFAULT now(), locked_by text, locked_until timestamptz,
                    dispatched_at timestamptz, dead_at timestamptz, correlation_id uuid NOT NULL,
                    causation_id uuid, actor_id uuid, project_id uuid);
                """;
            await bootstrap.ExecuteNonQueryAsync();
        }
        var options = new DbContextOptionsBuilder<PlanningDbContext>()
            .UseNpgsql(container.GetConnectionString(), npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history", "planning"))
            .UseSnakeCaseNamingConvention().Options;
        var tenant = new AsyncLocalTenantContext();
        tenant.SetTenant(TenantId.New());
        await using var db = new PlanningDbContext(options, tenant);
        await db.Database.MigrateAsync();
        var clock = new FixedClock(new DateTimeOffset(2026, 12, 5, 15, 0, 0, TimeSpan.Zero));
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        { ["Planning:TimeZone"] = "Africa/Cairo", ["Planning:PhotoRequiredForProgress"] = "false" }).Build();
        var settings = new Construction.Planning.Infrastructure.Settings.PlanningSettingsService(db, tenant, new AllowProject(), configuration);
        var progress = new Construction.Planning.Infrastructure.Progress.ProgressEntryService(db, tenant,
            new AllowProject(), new FakeNumbers(), new InMemoryWorkPackageDirectory(),
            new InMemoryApprovedBudgetWeights(), clock, configuration, settings, new AllowAllFiles());
        var service = new DailyReportService(db, tenant, new AllowProject(), new FakeNumbers(), clock, settings, progress);
        var actor = Guid.NewGuid();
        var request = new CreateDailyReportRequest(Guid.NewGuid(), new DateOnly(2026, 12, 5));
        await using (var seed = connection.CreateCommand())
        {
            seed.CommandText = "INSERT INTO core.projects (tenant_id, id) VALUES (@tenant, @project)";
            seed.Parameters.AddWithValue("tenant", tenant.Current.Value);
            seed.Parameters.AddWithValue("project", request.ProjectId);
            await seed.ExecuteNonQueryAsync();
        }
        var created = await service.CreateAsync(actor, request);
        Assert.True(created.IsSuccess);
        var edited = await service.EditAsync(actor, created.Value.Id, created.Value.RowVersion,
            new EditDailyReportRequest("clear", 8, false, "Concrete works"));
        Assert.True(edited.IsSuccess);
        var submitted = await service.SubmitAsync(actor, created.Value.Id, edited.Value.RowVersion);
        Assert.True(submitted.IsSuccess);
        Assert.Equal("submitted", submitted.Value.Status);
        Assert.False(submitted.Value.IsLate);
        db.ChangeTracker.Clear();
        var reloaded = await service.GetAsync(created.Value.Id);
        Assert.True(reloaded.IsSuccess);
        Assert.Equal("submitted", reloaded.Value.Status);
        await using var query = connection.CreateCommand();
        query.CommandText = "SELECT count(*) FROM platform.outbox WHERE type='planning.daily_report.submitted.v1'";
        Assert.Equal(1L, (long)(await query.ExecuteScalarAsync())!);
        var duplicate = await service.CreateAsync(actor, request);
        Assert.True(duplicate.IsFailure);
        Assert.Equal("planning.daily_report_exists", duplicate.Error.Code);
    }

    [LivePostgresFact]
    public async Task Migration_creates_daily_reports_with_tenant_isolation_and_unique_project_date()
    {
        await using var container = new PostgreSqlBuilder("postgres:18")
            .WithDatabase("planning_rls_test").WithUsername("postgres").WithPassword("postgres").Build();
        await container.StartAsync();
        await using var connection = new NpgsqlConnection(container.GetConnectionString());
        await connection.OpenAsync();
        await using (var bootstrap = connection.CreateCommand())
        {
            bootstrap.CommandText = """
                CREATE ROLE app NOLOGIN;
                CREATE SCHEMA core;
                CREATE TABLE core.projects (tenant_id uuid NOT NULL, id uuid NOT NULL, UNIQUE (tenant_id, id));
                CREATE TABLE core.work_packages (tenant_id uuid NOT NULL, id uuid NOT NULL, UNIQUE (tenant_id, id));
                CREATE TABLE core.zones (tenant_id uuid NOT NULL, id uuid NOT NULL, UNIQUE (tenant_id, id));
                """;
            await bootstrap.ExecuteNonQueryAsync();
        }
        var options = new DbContextOptionsBuilder<PlanningDbContext>()
            .UseNpgsql(container.GetConnectionString(), npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history", "planning"))
            .UseSnakeCaseNamingConvention().Options;
        await using (var db = new PlanningDbContext(options, new AsyncLocalTenantContext()))
            await db.Database.MigrateAsync();

        await using (var grant = connection.CreateCommand())
        {
            grant.CommandText = "GRANT USAGE ON SCHEMA planning TO app; GRANT SELECT, INSERT, UPDATE, DELETE ON planning.daily_reports TO app;";
            await grant.ExecuteNonQueryAsync();
        }
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        var project = Guid.NewGuid();
        await using (var seed = connection.CreateCommand())
        {
            seed.CommandText = "INSERT INTO core.projects (tenant_id, id) VALUES (@tenant, @project)";
            seed.Parameters.AddWithValue("tenant", tenantA);
            seed.Parameters.AddWithValue("project", project);
            await seed.ExecuteNonQueryAsync();
        }
        await using var tx = await connection.BeginTransactionAsync();
        await using var command = connection.CreateCommand();
        command.Transaction = tx;
        command.CommandText = "SET LOCAL ROLE app; SELECT set_config('app.tenant_id', @tenant, true);";
        command.Parameters.AddWithValue("tenant", tenantA.ToString());
        await command.ExecuteNonQueryAsync();
        command.Parameters.Clear();
        command.CommandText = """
            INSERT INTO planning.daily_reports
                (id, tenant_id, project_id, report_no, report_date, author_id, manpower_total,
                 work_stopped, is_late, status, created_at, updated_at)
            VALUES (@id, @tenant, @project, 'DR-0001', DATE '2026-12-05', @author, 0,
                    false, false, 'draft', now(), now());
            """;
        command.Parameters.AddWithValue("id", Guid.NewGuid());
        command.Parameters.AddWithValue("tenant", tenantA);
        command.Parameters.AddWithValue("project", project);
        command.Parameters.AddWithValue("author", Guid.NewGuid());
        await command.ExecuteNonQueryAsync();
        await tx.SaveAsync("before_duplicate");
        command.Parameters["id"].Value = Guid.NewGuid();
        var duplicate = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync());
        Assert.Equal(PostgresErrorCodes.UniqueViolation, duplicate.SqlState);
        await tx.RollbackAsync("before_duplicate");
        command.Parameters.Clear();
        command.CommandText = "SELECT set_config('app.tenant_id', @tenant, true);";
        command.Parameters.AddWithValue("tenant", tenantB.ToString());
        await command.ExecuteNonQueryAsync();
        command.Parameters.Clear();
        command.CommandText = "SELECT count(*) FROM planning.daily_reports;";
        Assert.Equal(0L, (long)(await command.ExecuteScalarAsync())!);
    }

    private sealed class LivePostgresFactAttribute : FactAttribute
    {
        public LivePostgresFactAttribute()
        {
            if (!string.Equals(Environment.GetEnvironmentVariable("INTEGRATION_TESTS_ENABLED"), "true", StringComparison.OrdinalIgnoreCase))
                Skip = "Set INTEGRATION_TESTS_ENABLED=true to run PostgreSQL integration tests.";
        }
    }

    private sealed class FixedClock(DateTimeOffset now) : IClock { public DateTimeOffset UtcNow => now; }
    private sealed class FakeNumbers : IPlanningNumberGateway
    {
        private int _next;
        public Task<string> AllocateAsync(DbConnection connection, DbTransaction transaction, string seriesCode,
            Guid recordId, CancellationToken cancellationToken = default) => Task.FromResult($"DR-{++_next:0000}");
    }
    private sealed class AllowAllFiles : IFileEvidenceGateway
    {
        public Task<FileEvidenceState?> GetStateAsync(DbConnection connection, DbTransaction transaction,
            Guid fileId, CancellationToken cancellationToken = default) =>
            Task.FromResult<FileEvidenceState?>(new FileEvidenceState(fileId, "available", "clean"));
    }
    private sealed class AllowProject(bool allowPrice = true) : IProjectContext
    {
        public Task<Result> EnsureAccessAsync(Guid projectId, bool isWrite, string? requiredPermissionCode = null,
            CancellationToken cancellationToken = default) => Task.FromResult(
                requiredPermissionCode == "procurement.price.view" && !allowPrice
                    ? Result.Failure(Error.Forbidden("platform.forbidden", "Price is hidden.")) : Result.Success());
        public Task<VisibleProjectsResult> GetVisibleProjectsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new VisibleProjectsResult(true, new HashSet<Guid>()));
        public Task<ProjectMemberEffectiveScope?> GetMemberScopeAsync(Guid projectId, CancellationToken cancellationToken = default) =>
            Task.FromResult<ProjectMemberEffectiveScope?>(null);
    }
    private sealed class AllowZone : IZoneDirectory
    {
        public Task<bool> IsActiveAsync(Guid projectId, Guid zoneId, CancellationToken ct = default) => Task.FromResult(true);
    }
    private sealed class AllowCostCode : ICostCodeDirectory
    {
        public Task<bool> IsPostableAsync(Guid costCodeId, CancellationToken ct = default) => Task.FromResult(true);
        public Task<Result<CostCodeInfo>> ValidatePostableAsync(Guid costCodeId, CancellationToken ct = default) =>
            Task.FromResult(Result.Success(new CostCodeInfo(costCodeId, "TEST", null, null)));
        public Task<CostCodeInfo?> GetAsync(Guid costCodeId, CancellationToken ct = default) =>
            Task.FromResult<CostCodeInfo?>(new CostCodeInfo(costCodeId, "TEST", null, null));
        public Task<CostCodeInfo?> ResolveAsync(string code, CancellationToken ct = default) =>
            Task.FromResult<CostCodeInfo?>(new CostCodeInfo(Guid.Empty, code, null, null));
        public Task<bool> AllowedForWorkPackageAsync(Guid workPackageId, Guid costCodeId, CancellationToken ct = default) =>
            Task.FromResult(true);
    }
}
