using System.Data.Common;
using Construction.Core.Contracts.Queries;
using Construction.Cost.Contracts.Queries;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts;
using Construction.Platform.Contracts.Identity;
using Construction.Planning.Contracts;
using Construction.Planning.Contracts.Dtos;
using Construction.Planning.Infrastructure.Imports;
using Construction.Planning.Infrastructure.Persistence;
using Construction.Planning.Infrastructure.Progress;
using Construction.Planning.Infrastructure.Settings;
using Construction.Planning.Core.Application.Progress;
using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace Construction.Planning.Integration.Tests;

public sealed class PlanningProgressPolicyTests
{
    private static readonly DateOnly Today = new(2026, 12, 5);

    [LivePostgresFact]
    public async Task Auto_verify_and_photo_policy_are_applied_from_project_settings()
    {
        await using var container = await StartContainerAsync("planning_policy_test");
        await using var connection = new NpgsqlConnection(container.GetConnectionString());
        await connection.OpenAsync();
        var (tenantId, projectId, wpId, scheduleId, activityId) = await BootstrapProgressAsync(connection);
        await using var db = await CreateDbAsync(container.GetConnectionString(), tenantId);
        var workPackages = new InMemoryWorkPackageDirectory();
        workPackages.Add(new WorkPackageReference(wpId, projectId, "active", "quantity"));
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        { ["Planning:TimeZone"] = "Africa/Cairo" }).Build();
        var settings = new PlanningSettingsService(db, CurrentTenant(tenantId), new AllowProject(), configuration);
        var updated = await settings.UpdateAsync(Guid.NewGuid(), projectId, 0, new UpdatePlanningSettingsRequest(
            "Africa/Cairo", 10, ProgressAllowOver100: false, VerificationRequired: false,
            PhotoRequiredForProgress: true, PhotoRequiredMinDeltaPct: 5m));
        Assert.True(updated.IsSuccess);

        var service = new ProgressEntryService(db, CurrentTenant(tenantId), new AllowProject(), new FakeNumbers(),
            workPackages, new InMemoryApprovedBudgetWeights(), new FixedClock(), configuration, settings,
            new FakeFileGateway(usable: true));
        var missingPhoto = await service.CreateAsync(Guid.NewGuid(), new CreateProgressEntryInput(
            activityId, Today, 40m, "m2", null));
        Assert.True(missingPhoto.IsFailure);
        Assert.Equal("planning.progress_photo_required", missingPhoto.Error.Code);

        var photoId = Guid.NewGuid();
        var created = await service.CreateAsync(Guid.NewGuid(), new CreateProgressEntryInput(
            activityId, Today, 40m, "m2", null, PhotoFileIds: [photoId]));
        Assert.True(created.IsSuccess);
        Assert.Equal("verified", created.Value.Status);
        Assert.True(created.Value.AutoVerified);
        Assert.Equal(40m, created.Value.VerifiedPct);
        Assert.Equal([photoId], created.Value.PhotoFileIds);

        await using (var query = connection.CreateCommand())
        {
            query.CommandText = "SELECT payload ->> 'autoVerified' FROM platform.outbox WHERE type='planning.progress.verified.v1'";
            Assert.Equal("true", await query.ExecuteScalarAsync());
        }

        var unusableService = new ProgressEntryService(db, CurrentTenant(tenantId), new AllowProject(), new FakeNumbers(),
            workPackages, new InMemoryApprovedBudgetWeights(), new FixedClock(), configuration, settings,
            new FakeFileGateway(usable: false));
        var invalidPhoto = await unusableService.CreateAsync(Guid.NewGuid(), new CreateProgressEntryInput(
            activityId, Today, 10m, "m2", null, PhotoFileIds: [Guid.NewGuid()]));
        Assert.True(invalidPhoto.IsFailure);
        Assert.Equal("planning.progress_photo_invalid", invalidPhoto.Error.Code);
    }

    [LivePostgresFact]
    public async Task Backward_stage_progress_requires_reason_and_snapshot_curve_is_captured_with_rls()
    {
        await using var container = await StartContainerAsync("planning_snapshot_test");
        await using var connection = new NpgsqlConnection(container.GetConnectionString());
        await connection.OpenAsync();
        var (tenantId, projectId, wpId, _, activityId) = await BootstrapProgressAsync(connection, quantity: null);
        await using var db = await CreateDbAsync(container.GetConnectionString(), tenantId);
        var workPackages = new InMemoryWorkPackageDirectory();
        workPackages.Add(new WorkPackageReference(wpId, projectId, "active", "stage"));
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        { ["Planning:TimeZone"] = "Africa/Cairo" }).Build();
        var tenant = CurrentTenant(tenantId);
        var settings = new PlanningSettingsService(db, tenant, new AllowProject(), configuration);
        var configured = await new WorkPackageStageService(db, new AllowProject(), workPackages, tenant)
            .ConfigureAsync(projectId, wpId, new ConfigureWorkPackageStagesInput([new("First", 50m), new("Second", 50m)]));
        Assert.True(configured.IsSuccess);
        var stages = configured.Value;
        var updated = await settings.UpdateAsync(Guid.NewGuid(), projectId, 0, new UpdatePlanningSettingsRequest(
            "Africa/Cairo", 10, ProgressAllowOver100: false, VerificationRequired: false,
            PhotoRequiredForProgress: false));
        Assert.True(updated.IsSuccess);

        var service = new ProgressEntryService(db, tenant, new AllowProject(), new FakeNumbers(), workPackages,
            new InMemoryApprovedBudgetWeights(), new FixedClock(), configuration, settings, new FakeFileGateway(true));
        var first = await service.CreateAsync(Guid.NewGuid(), new CreateProgressEntryInput(activityId, Today,
            null, null, null, [new(stages[0].Id, 100m), new(stages[1].Id, 40m)]));
        Assert.True(first.IsSuccess);
        Assert.Equal(70m, first.Value.ReportedPct);
        Assert.True(first.Value.AutoVerified);

        var backwardStages = new[] { new StageProgressInput(stages[0].Id, 80m), new StageProgressInput(stages[1].Id, 0m) };
        var backwardWithoutReason = await service.CreateAsync(Guid.NewGuid(), new CreateProgressEntryInput(
            activityId, Today, null, null, null, backwardStages));
        Assert.True(backwardWithoutReason.IsFailure);
        Assert.Equal("planning.backward_reason_required", backwardWithoutReason.Error.Code);
        db.ChangeTracker.Clear();
        var backward = await service.CreateAsync(Guid.NewGuid(), new CreateProgressEntryInput(
            activityId, Today, null, null, null, backwardStages, Reason: "Rework after inspection"));
        Assert.True(backward.IsSuccess);
        Assert.Equal(40m, backward.Value.ReportedPct);
        Assert.Equal("Rework after inspection", backward.Value.Reason);

        var snapshots = new ProgressSnapshotService(db, tenant, new AllowProject(), workPackages,
            new InMemoryApprovedBudgetWeights(), new FakePlannedProgress(55m), new FixedClock());
        var captured = await snapshots.CaptureAsync(projectId, Today);
        Assert.True(captured.IsSuccess);
        var curve = await snapshots.GetCurveAsync(projectId, Today, Today);
        Assert.True(curve.IsSuccess);
        var point = Assert.Single(curve.Value);
        Assert.Equal(55m, point.PlannedPct);
        Assert.Equal(40m, point.ReportedPct);
        Assert.Equal(40m, point.VerifiedPct);

        await using (var grant = connection.CreateCommand())
        {
            grant.CommandText = "GRANT USAGE ON SCHEMA planning TO app; GRANT SELECT ON planning.progress_snapshots TO app;";
            await grant.ExecuteNonQueryAsync();
        }
        await using var tx = await connection.BeginTransactionAsync();
        await using var command = connection.CreateCommand();
        command.Transaction = tx;
        command.CommandText = "SET LOCAL ROLE app; SELECT set_config('app.tenant_id', @tenant, true);";
        command.Parameters.AddWithValue("tenant", Guid.NewGuid().ToString());
        await command.ExecuteNonQueryAsync();
        command.Parameters.Clear();
        command.CommandText = "SELECT count(*) FROM planning.progress_snapshots;";
        Assert.Equal(0L, (long)(await command.ExecuteScalarAsync())!);
        command.CommandText = "SELECT set_config('app.tenant_id', @tenant, true);";
        command.Parameters.AddWithValue("tenant", tenantId.ToString());
        await command.ExecuteNonQueryAsync();
        command.Parameters.Clear();
        command.CommandText = "SELECT count(*) FROM planning.progress_snapshots;";
        Assert.Equal(1L, (long)(await command.ExecuteScalarAsync())!);
    }

    [LivePostgresFact]
    public async Task Schedule_import_handler_validates_and_commits_activities()
    {
        await using var container = await StartContainerAsync("planning_import_test");
        await using var connection = new NpgsqlConnection(container.GetConnectionString());
        await connection.OpenAsync();
        var tenantId = Guid.NewGuid();
        var projectId = Guid.NewGuid();
        var wpId = Guid.NewGuid();
        var scheduleId = Guid.NewGuid();
        await using (var bootstrap = connection.CreateCommand())
        {
            bootstrap.CommandText = """
                CREATE ROLE app NOLOGIN;
                CREATE SCHEMA core;
                CREATE TABLE core.projects (tenant_id uuid NOT NULL, id uuid NOT NULL, UNIQUE (tenant_id, id));
                CREATE TABLE core.work_packages (tenant_id uuid NOT NULL, id uuid NOT NULL, UNIQUE (tenant_id, id));
                CREATE TABLE core.zones (tenant_id uuid NOT NULL, id uuid NOT NULL, UNIQUE (tenant_id, id));
                INSERT INTO core.projects VALUES (@tenant, @project);
                INSERT INTO core.work_packages VALUES (@tenant, @wp);
                """;
            bootstrap.Parameters.AddWithValue("tenant", tenantId);
            bootstrap.Parameters.AddWithValue("project", projectId);
            bootstrap.Parameters.AddWithValue("wp", wpId);
            await bootstrap.ExecuteNonQueryAsync();
        }
        await using var db = await CreateDbAsync(container.GetConnectionString(), tenantId);
        await using (var seed = connection.CreateCommand())
        {
            seed.CommandText = """
                INSERT INTO planning.schedules
                    (id, tenant_id, project_id, name, start_date, data_date, is_dirty, status, revision, created_at, updated_at)
                VALUES (@schedule, @tenant, @project, 'schedule', DATE '2026-12-01', DATE '2026-12-01', false, 'active', 1, now(), now());
                """;
            seed.Parameters.AddWithValue("schedule", scheduleId);
            seed.Parameters.AddWithValue("tenant", tenantId);
            seed.Parameters.AddWithValue("project", projectId);
            await seed.ExecuteNonQueryAsync();
        }

        var handler = new ScheduleActivitiesImportHandler(db, CurrentTenant(tenantId), new FixedClock(),
            new AllowReferences());
        var rows = new List<ImportRowInput>
        {
            new(2, new Dictionary<string, string?>(), new Dictionary<string, object?>
            {
                ["wbsCode"] = "1", ["activityCode"] = "S1", ["nameEn"] = "Summary", ["type"] = "summary",
                ["durationDays"] = 0
            }),
            new(3, new Dictionary<string, string?>(), new Dictionary<string, object?>
            {
                ["wbsCode"] = "1.1", ["activityCode"] = "A1", ["nameEn"] = "Excavation", ["type"] = "task",
                ["durationDays"] = 5, ["workPackageId"] = wpId, ["parentWbs"] = "1",
                ["plannedQuantity"] = 100m, ["unitCode"] = "m3",
                ["plannedStart"] = new DateOnly(2026, 12, 5), ["plannedFinish"] = new DateOnly(2026, 12, 10)
            })
        };
        var context = new ImportContext(new TenantId(tenantId), Guid.NewGuid(), projectId,
            ImportMode.AllOrNothing, new Dictionary<string, string> { ["scheduleId"] = scheduleId.ToString() });
        var validation = await handler.ValidateAsync(rows, context);
        Assert.False(validation.HasErrors, string.Join(", ", validation.Issues.Select(x => x.Code)));

        var duplicateRows = new List<ImportRowInput>
        {
            rows[1],
            new(4, new Dictionary<string, string?>(), new Dictionary<string, object?>
            {
                ["wbsCode"] = "1.1", ["activityCode"] = "A2", ["nameEn"] = "Duplicate", ["type"] = "task",
                ["durationDays"] = 5, ["workPackageId"] = wpId
            })
        };
        var duplicate = await handler.ValidateAsync(duplicateRows, context);
        Assert.Contains(duplicate.Issues, issue => issue.Code == PlanningErrorCodes.ActivityDuplicate);

        await using (var tx = await connection.BeginTransactionAsync())
        {
            var ids = await handler.CommitChunkAsync(rows, context, connection, tx);
            await tx.CommitAsync();
            Assert.Equal(2, ids.Count);
        }
        await using var verify = connection.CreateCommand();
        verify.CommandText = """
            SELECT count(*), count(parent_activity_id)
            FROM planning.activities WHERE schedule_id = @schedule;
            """;
        verify.Parameters.AddWithValue("schedule", scheduleId);
        await using var reader = await verify.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal(2L, reader.GetInt64(0));
        Assert.Equal(1L, reader.GetInt64(1));
    }

    private static async Task<PostgreSqlContainer> StartContainerAsync(string database)
    {
        var container = new PostgreSqlBuilder("postgres:18")
            .WithDatabase(database).WithUsername("postgres").WithPassword("postgres").Build();
        await container.StartAsync();
        return container;
    }

    private static async Task<PlanningDbContext> CreateDbAsync(string connectionString, Guid tenantId)
    {
        var options = new DbContextOptionsBuilder<PlanningDbContext>()
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history", "planning"))
            .UseSnakeCaseNamingConvention().Options;
        var tenant = new AsyncLocalTenantContext();
        tenant.SetTenant(new TenantId(tenantId));
        var db = new PlanningDbContext(options, tenant);
        await db.Database.MigrateAsync();
        return db;
    }

    private static AsyncLocalTenantContext CurrentTenant(Guid tenantId)
    {
        var tenant = new AsyncLocalTenantContext();
        tenant.SetTenant(new TenantId(tenantId));
        return tenant;
    }

    private static async Task<(Guid TenantId, Guid ProjectId, Guid WpId, Guid ScheduleId, Guid ActivityId)>
        BootstrapProgressAsync(NpgsqlConnection connection, decimal? quantity = 100m)
    {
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
            .UseNpgsql(connection.ConnectionString!, npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history", "planning"))
            .UseSnakeCaseNamingConvention().Options;
        await using (var db = new PlanningDbContext(options, new AsyncLocalTenantContext()))
            await db.Database.MigrateAsync();
        await using (var seed = connection.CreateCommand())
        {
            seed.CommandText = """
                INSERT INTO planning.schedules
                    (id, tenant_id, project_id, name, start_date, data_date, is_dirty, status, revision, created_at, updated_at)
                VALUES (@schedule, @tenant, @project, 'schedule', DATE '2026-12-01', DATE '2026-12-01', false, 'active', 1, now(), now());
                """;
            seed.Parameters.AddWithValue("schedule", scheduleId);
            seed.Parameters.AddWithValue("tenant", tenantId);
            seed.Parameters.AddWithValue("project", projectId);
            await seed.ExecuteNonQueryAsync();
        }
        await using (var seed = connection.CreateCommand())
        {
            seed.CommandText = quantity is null
                ? """
                  INSERT INTO planning.activities
                      (id, tenant_id, schedule_id, project_id, work_package_id, wbs_code, activity_code,
                       name_en, type, duration_days, is_critical, is_pinned, is_deleted, created_at, updated_at)
                  VALUES (@activity, @tenant, @schedule, @project, @wp, '1', 'A1', 'Activity', 'task', 5, false, false, false, now(), now());
                  """
                : """
                  INSERT INTO planning.activities
                      (id, tenant_id, schedule_id, project_id, work_package_id, wbs_code, activity_code,
                       name_en, type, duration_days, planned_quantity, unit_code, is_critical, is_pinned, is_deleted, created_at, updated_at)
                  VALUES (@activity, @tenant, @schedule, @project, @wp, '1', 'A1', 'Activity', 'task', 5, 100, 'm2', false, false, false, now(), now());
                  """;
            seed.Parameters.AddWithValue("activity", activityId);
            seed.Parameters.AddWithValue("tenant", tenantId);
            seed.Parameters.AddWithValue("project", projectId);
            seed.Parameters.AddWithValue("wp", wpId);
            seed.Parameters.AddWithValue("schedule", scheduleId);
            await seed.ExecuteNonQueryAsync();
        }
        return (tenantId, projectId, wpId, scheduleId, activityId);
    }

    private sealed class LivePostgresFactAttribute : FactAttribute
    {
        public LivePostgresFactAttribute()
        {
            if (!string.Equals(Environment.GetEnvironmentVariable("INTEGRATION_TESTS_ENABLED"), "true",
                    StringComparison.OrdinalIgnoreCase))
                Skip = "Set INTEGRATION_TESTS_ENABLED=true to run PostgreSQL integration tests.";
        }
    }

    private sealed class FixedClock : IClock { public DateTimeOffset UtcNow => new(2026, 12, 5, 10, 0, 0, TimeSpan.Zero); }

    private sealed class FakeNumbers : IPlanningNumberGateway
    {
        private int _next;
        public Task<string> AllocateAsync(DbConnection connection, DbTransaction transaction, string seriesCode,
            Guid recordId, CancellationToken cancellationToken = default) => Task.FromResult($"PE-{++_next:0000}");
    }

    private sealed class FakeFileGateway(bool usable) : IFileEvidenceGateway
    {
        public Task<FileEvidenceState?> GetStateAsync(DbConnection connection, DbTransaction transaction,
            Guid fileId, CancellationToken cancellationToken = default) =>
            Task.FromResult<FileEvidenceState?>(new FileEvidenceState(fileId, "available", usable ? "clean" : "scanning"));
    }

    private sealed class AllowProject : IProjectContext
    {
        public Task<Result> EnsureAccessAsync(Guid projectId, bool isWrite, string? requiredPermissionCode = null,
            CancellationToken cancellationToken = default) => Task.FromResult(Result.Success());
        public Task<VisibleProjectsResult> GetVisibleProjectsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new VisibleProjectsResult(true, new HashSet<Guid>()));
        public Task<ProjectMemberEffectiveScope?> GetMemberScopeAsync(Guid projectId,
            CancellationToken cancellationToken = default) => Task.FromResult<ProjectMemberEffectiveScope?>(null);
    }

    private sealed class AllowReferences : IPlanningCoreReferenceValidator
    {
        public Task<Result> ValidateActivityReferencesAsync(Guid projectId, Guid? workPackageId, Guid? zoneId,
            CancellationToken cancellationToken = default) => Task.FromResult(Result.Success());
    }

    private sealed class FakePlannedProgress(decimal plannedPct) : IPlannedProgressQuery
    {
        public Task<decimal?> GetPlannedPercentAsync(Guid projectId, DateOnly asOf, Guid? workPackageId = null,
            CancellationToken cancellationToken = default) => Task.FromResult<decimal?>(plannedPct);
        public Task<IReadOnlyDictionary<Guid, decimal>> GetWorkPackagePercentsAsync(Guid projectId, DateOnly asOf,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyDictionary<Guid, decimal>>(new Dictionary<Guid, decimal>());
        public Task<BaselineCurveDto?> GetCurveAsync(Guid baselineId, CancellationToken cancellationToken = default) =>
            Task.FromResult<BaselineCurveDto?>(null);
    }
}
