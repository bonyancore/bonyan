using System.Data;
using System.Data.Common;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts;
using Construction.Platform.Contracts.Tasks;
using Construction.Platform.Core.Application.Audit;
using Construction.Platform.Core.Application.Identity;
using Construction.Platform.Core.Application.Notifications;
using Construction.Platform.Core.Application.Tasks;
using Construction.Platform.Infrastructure.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Construction.Platform.Infrastructure.Tasks;

/// <summary>
/// PLT-220 Platform Tasks persistence: tenant-scoped task inbox, comments, watchers, status history,
/// lifecycle transitions, snooze release and approval task projection. Every write runs inside a
/// tenant-scoped READ COMMITTED transaction that also carries the audit row and status history.
/// </summary>
public sealed class PostgresTaskService : ITaskService, ISystemTaskGateway
{
    private const int MaxLimit = 100;
    private const int DefaultLimit = 50;
    private const string TaskEntityType = "platform.task";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly string _connectionString;
    private readonly ITenantContext _tenantContext;
    private readonly IAuthorizationContext _authorization;
    private readonly IAuditLog _auditLog;
    private readonly TimeProvider _clock;
    private readonly INotificationSender? _notifications;
    private readonly ITaskProjectLookup? _projectLookup;
    private readonly ITaskSourceTitleLookup? _sourceTitleLookup;
    private readonly ITaskSourceAccessLookup? _sourceAccessLookup;
    private readonly ILogger<PostgresTaskService>? _logger;

    public PostgresTaskService(
        IConfiguration configuration,
        ITenantContext tenantContext,
        IAuthorizationContext authorization,
        IAuditLog auditLog,
        TimeProvider? clock = null,
        INotificationSender? notifications = null,
        ITaskProjectLookup? projectLookup = null,
        ILogger<PostgresTaskService>? logger = null,
        ITaskSourceTitleLookup? sourceTitleLookup = null,
        ITaskSourceAccessLookup? sourceAccessLookup = null)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        _connectionString = configuration.GetConnectionString("Default")
            ?? throw new InvalidOperationException("Connection string 'Default' is not configured.");
        _tenantContext = tenantContext ?? throw new ArgumentNullException(nameof(tenantContext));
        _authorization = authorization ?? throw new ArgumentNullException(nameof(authorization));
        _auditLog = auditLog ?? throw new ArgumentNullException(nameof(auditLog));
        _clock = clock ?? TimeProvider.System;
        _notifications = notifications;
        _projectLookup = projectLookup;
        _sourceTitleLookup = sourceTitleLookup;
        _sourceAccessLookup = sourceAccessLookup;
        _logger = logger;
    }

    public async Task<TaskListResponse> ListAsync(
        Guid actorId,
        TaskListFilter filter,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var tenantId = CurrentTenant();
        var limit = filter.Limit is < 1 or > MaxLimit ? DefaultLimit : filter.Limit;

        if (filter.Status is not null && !TaskTransitions.Statuses.Contains(filter.Status))
        {
            throw new ArgumentException("Invalid task status filter.", nameof(filter));
        }

        if (filter.Kind is not null && !TaskTransitions.Kinds.Contains(filter.Kind))
        {
            throw new ArgumentException("Invalid task kind filter.", nameof(filter));
        }

        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken).ConfigureAwait(false);

        var scope = await LoadScopeAsync(connection, transaction, tenantId, actorId, cancellationToken).ConfigureAwait(false);
        var (today, dayStart, dayEnd) = await GetTenantDayAsync(connection, transaction, tenantId, cancellationToken).ConfigureAwait(false);

        if (!scope.CanViewAllTasks && filter.AssigneeId is not null && filter.AssigneeId != actorId)
        {
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return EmptyResponse();
        }

        if (filter.ProjectId is not null && !scope.CanAccessProject(filter.ProjectId.Value))
        {
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return EmptyResponse();
        }

        var baseWhere = new List<string> { "t.tenant_id = @tenantId" };
        var parameters = new List<(string Name, object Value)>
        {
            ("tenantId", tenantId)
        };

        AddVisibilityPredicate(baseWhere, parameters, scope, actorId);

        if (filter.AssigneeId is not null)
        {
            baseWhere.Add($"t.assignee_id = @assigneeId");
            parameters.Add(("assigneeId", filter.AssigneeId.Value));
        }

        if (filter.ProjectId is not null)
        {
            baseWhere.Add("t.project_id = @projectId");
            parameters.Add(("projectId", filter.ProjectId.Value));
        }

        if (filter.Kind is not null)
        {
            baseWhere.Add("t.kind = @kind");
            parameters.Add(("kind", filter.Kind));
        }

        if (filter.DueBefore is not null)
        {
            baseWhere.Add("t.due_date IS NOT NULL AND t.due_date <= @dueBefore");
            parameters.Add(("dueBefore", filter.DueBefore.Value));
        }

        if (!string.IsNullOrWhiteSpace(filter.Module))
        {
            var module = filter.Module.Trim().ToLowerInvariant();
            if (module is not ("procurement" or "site" or "money" or "quality"))
            {
                throw new ArgumentException("Invalid task module filter.", nameof(filter));
            }

            baseWhere.Add(ModulePredicate("t.entity_type") + " = @module");
            parameters.Add(("module", module));
        }

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            baseWhere.Add("(COALESCE(t.title_text, '') ILIKE @search OR t.number ILIKE @search OR COALESCE(t.description, '') ILIKE @search)");
            parameters.Add(("search", $"%{filter.Search.Trim()}%"));
        }

        var baseSql = string.Join(" AND ", baseWhere);

        int todo;
        int doing;
        int waiting;
        int dueToday;
        await using (var counts = Command(connection, transaction, $"""
            SELECT
                COUNT(*) FILTER (WHERE t.status = 'open')::int,
                COUNT(*) FILTER (WHERE t.status = 'in_progress')::int,
                COUNT(*) FILTER (WHERE t.status = 'snoozed')::int,
                COUNT(*) FILTER (WHERE t.due_date = @tenantToday AND t.status NOT IN ('done', 'cancelled'))::int
            FROM platform.tasks t
            WHERE {baseSql};
            """))
        {
            foreach (var (name, value) in parameters)
            {
                Add(counts, name, value);
            }

            Add(counts, "tenantToday", today);
            await using var reader = await counts.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            await reader.ReadAsync(cancellationToken).ConfigureAwait(false);
            todo = reader.GetInt32(0);
            doing = reader.GetInt32(1);
            waiting = reader.GetInt32(2);
            dueToday = reader.GetInt32(3);
        }

        // Done today stays a whole-day count: board filters do not hide today's completions.
        var doneWhere = new List<string>
        {
            "t.tenant_id = @tenantId",
            "t.status = 'done'",
            "t.completed_at >= @dayStart AND t.completed_at < @dayEnd"
        };
        var doneParameters = new List<(string Name, object Value)>
        {
            ("tenantId", tenantId),
            ("dayStart", dayStart),
            ("dayEnd", dayEnd)
        };
        AddVisibilityPredicate(doneWhere, doneParameters, scope, actorId);

        int done;
        await using (var doneCount = Command(connection, transaction, $"""
            SELECT COUNT(*)::int FROM platform.tasks t WHERE {string.Join(" AND ", doneWhere)};
            """))
        {
            foreach (var (name, value) in doneParameters)
            {
                Add(doneCount, name, value);
            }

            done = Convert.ToInt32(
                await doneCount.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false),
                CultureInfo.InvariantCulture);
        }

        var itemWhere = new List<string> { baseSql };
        var itemParameters = new List<(string Name, object Value)>(parameters);

        if (filter.CompletedToday)
        {
            itemWhere.Add("t.status = 'done' AND t.completed_at >= @dayStart AND t.completed_at < @dayEnd");
            itemParameters.Add(("dayStart", dayStart));
            itemParameters.Add(("dayEnd", dayEnd));
        }
        else if (!string.IsNullOrWhiteSpace(filter.Status))
        {
            itemWhere.Add("t.status = @status");
            itemParameters.Add(("status", filter.Status));
            if (string.Equals(filter.Status, TaskTransitions.Done, StringComparison.Ordinal))
            {
                // Done today column: only tasks completed during the current tenant-local day.
                itemWhere.Add("t.completed_at >= @dayStart AND t.completed_at < @dayEnd");
                itemParameters.Add(("dayStart", dayStart));
                itemParameters.Add(("dayEnd", dayEnd));
            }
        }
        else
        {
            // Active board excludes cancelled tasks and older completed tasks.
            itemWhere.Add("t.status <> 'cancelled' AND (t.status <> 'done' OR (t.completed_at >= @dayStart AND t.completed_at < @dayEnd))");
            itemParameters.Add(("dayStart", dayStart));
            itemParameters.Add(("dayEnd", dayEnd));
        }

        if (!string.IsNullOrWhiteSpace(filter.Cursor))
        {
            if (!TryDecodeCursor(filter.Cursor, out var cursorCreatedAt, out var cursorId))
            {
                throw new ArgumentException("Invalid task cursor.", nameof(filter));
            }

            itemWhere.Add("(t.created_at, t.id) < (@cursorCreatedAt, @cursorId)");
            itemParameters.Add(("cursorCreatedAt", cursorCreatedAt));
            itemParameters.Add(("cursorId", cursorId));
        }

        var items = new List<TaskSummaryDto>();
        string? nextCursor = null;
        await using (var query = Command(connection, transaction, $"""
            SELECT {TaskMapper.SelectColumns}
            {TaskMapper.FromJoins}
            WHERE {string.Join(" AND ", itemWhere)}
            ORDER BY t.created_at DESC, t.id DESC
            LIMIT @limitPlusOne;
            """))
        {
            foreach (var (name, value) in itemParameters)
            {
                Add(query, name, value);
            }

            Add(query, "limitPlusOne", limit + 1);
            await using var reader = await query.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                items.Add(TaskMapper.Map(reader));
            }
        }

        if (items.Count > limit)
        {
            items.RemoveAt(items.Count - 1);
            var last = items[^1];
            nextCursor = EncodeCursor(last.CreatedAt, last.Id);
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        items = await EnrichAsync(tenantId, actorId, items, cancellationToken).ConfigureAwait(false);
        return new TaskListResponse(
            items,
            new TaskColumnCounts(todo, doing, waiting, done, todo + doing + waiting + done),
            dueToday,
            nextCursor);
    }

    public async Task<TaskSummaryDto?> GetAsync(
        Guid actorId,
        Guid taskId,
        CancellationToken cancellationToken = default)
    {
        var tenantId = CurrentTenant();
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken).ConfigureAwait(false);

        var row = await LoadTaskRowAsync(connection, transaction, tenantId, taskId, forUpdate: false, cancellationToken).ConfigureAwait(false);
        if (row is null)
        {
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return null;
        }

        var scope = await LoadScopeAsync(connection, transaction, tenantId, actorId, cancellationToken).ConfigureAwait(false);
        if (!CanViewTask(scope, actorId, row.Value))
        {
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return null;
        }

        var dto = await LoadTaskAsync(connection, transaction, taskId, cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        if (dto is null)
        {
            return null;
        }

        var enriched = await EnrichAsync(tenantId, actorId, [dto], cancellationToken).ConfigureAwait(false);
        return enriched[0];
    }

    public async Task<Result<TaskSummaryDto>> CreateAsync(
        Guid actorId,
        CreateTaskRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (actorId == Guid.Empty)
        {
            return Result.Failure<TaskSummaryDto>(Error.Unauthorized(
                PlatformErrorCodes.TaskForbidden, "An authenticated user is required."));
        }

        var title = request.Title?.Trim();
        if (string.IsNullOrWhiteSpace(title))
        {
            return Result.Failure<TaskSummaryDto>(Error.Validation(
                PlatformErrorCodes.TaskValidationFailed, "A task title is required."));
        }

        if (title.Length > TaskRules.MaxTitleLength)
        {
            return Result.Failure<TaskSummaryDto>(Error.Validation(
                PlatformErrorCodes.TaskValidationFailed, "The task title is too long."));
        }

        if (request.Description is { Length: > TaskRules.MaxDescriptionLength })
        {
            return Result.Failure<TaskSummaryDto>(Error.Validation(
                PlatformErrorCodes.TaskValidationFailed, "The task description is too long."));
        }

        var kind = string.IsNullOrWhiteSpace(request.Kind) ? "manual" : request.Kind.Trim().ToLowerInvariant();
        if (!TaskTransitions.Kinds.Contains(kind))
        {
            return Result.Failure<TaskSummaryDto>(Error.Validation(
                PlatformErrorCodes.TaskValidationFailed, "kind is not a documented task kind."));
        }

        var priority = string.IsNullOrWhiteSpace(request.Priority) ? "normal" : request.Priority.Trim().ToLowerInvariant();
        if (!TaskTransitions.Priorities.Contains(priority))
        {
            return Result.Failure<TaskSummaryDto>(TaskRules.InvalidPriority());
        }

        if ((request.EntityType is null) != (request.EntityId is null))
        {
            return Result.Failure<TaskSummaryDto>(TaskRules.SourceRecordInvalid());
        }

        var tenantId = CurrentTenant();
        var now = _clock.GetUtcNow();
        var assigneeId = request.AssigneeId ?? actorId;

        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken).ConfigureAwait(false);

        var scope = await LoadScopeAsync(connection, transaction, tenantId, actorId, cancellationToken).ConfigureAwait(false);
        var today = await GetTenantTodayAsync(connection, transaction, tenantId, cancellationToken).ConfigureAwait(false);

        if (request.ProjectId is not null && !scope.CanAccessProject(request.ProjectId.Value))
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<TaskSummaryDto>(Error.Forbidden(
                PlatformErrorCodes.TaskProjectInvalid, PlatformErrorCodes.English(PlatformErrorCodes.TaskProjectInvalid)));
        }

        if (!await IsActiveUserAsync(connection, transaction, tenantId, assigneeId, cancellationToken).ConfigureAwait(false))
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<TaskSummaryDto>(Error.Validation(
                PlatformErrorCodes.TaskAssigneeInvalid, PlatformErrorCodes.English(PlatformErrorCodes.TaskAssigneeInvalid)));
        }

        if (request.ProjectId is not null &&
            !await IsActiveProjectMemberAsync(connection, transaction, tenantId, request.ProjectId.Value, assigneeId, today, cancellationToken).ConfigureAwait(false))
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<TaskSummaryDto>(Error.Validation(
                PlatformErrorCodes.TaskAssigneeInvalid, PlatformErrorCodes.English(PlatformErrorCodes.TaskAssigneeInvalid)));
        }

        var taskId = Guid.CreateVersion7();
        var number = await NextNumberAsync(connection, transaction, tenantId, cancellationToken).ConfigureAwait(false);

        await using (var insert = Command(connection, transaction, """
            INSERT INTO platform.tasks
                (id, tenant_id, number, kind, title_text, description, assignee_id, assigned_by,
                 project_id, entity_type, entity_id, link, due_date, priority, status,
                 created_at, created_by)
            VALUES
                (@id, @tenantId, @number, @kind, @title, @description, @assigneeId, @assignedBy,
                 @projectId, @entityType, @entityId, @link, @dueDate, @priority, 'open',
                 @now, @createdBy);
            """))
        {
            Add(insert, "id", taskId);
            Add(insert, "tenantId", tenantId);
            Add(insert, "number", number);
            Add(insert, "kind", kind);
            Add(insert, "title", title);
            Add(insert, "description", request.Description);
            Add(insert, "assigneeId", assigneeId);
            Add(insert, "assignedBy", actorId);
            Add(insert, "projectId", request.ProjectId);
            Add(insert, "entityType", request.EntityType);
            Add(insert, "entityId", request.EntityId);
            Add(insert, "link", request.Link);
            Add(insert, "dueDate", request.DueDate);
            Add(insert, "priority", priority);
            Add(insert, "now", now);
            Add(insert, "createdBy", actorId);
            await insert.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        await AddHistoryAsync(connection, transaction, tenantId, taskId, null, TaskTransitions.Open, actorId, null, now, cancellationToken).ConfigureAwait(false);
        await AddWatcherAsync(connection, transaction, tenantId, taskId, actorId, "author", now, cancellationToken).ConfigureAwait(false);
        await AddWatcherAsync(connection, transaction, tenantId, taskId, assigneeId, "assignee", now, cancellationToken).ConfigureAwait(false);
        await WriteAuditAsync(
            connection, transaction, tenantId, actorId, taskId, "task.created",
            null, new { title, status = TaskTransitions.Open, assigneeId, projectId = request.ProjectId },
            request.ProjectId, cancellationToken).ConfigureAwait(false);

        var dto = await LoadTaskAsync(connection, transaction, taskId, cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        dto = (await EnrichAsync(tenantId, actorId, [dto!], cancellationToken).ConfigureAwait(false))[0];
        return Result.Success(dto);
    }

    public Task<Result<TaskSummaryDto>> StartAsync(
        Guid taskId,
        int expectedRowVersion,
        Guid actorId,
        CancellationToken cancellationToken = default) =>
        MutateAsync(
            taskId,
            expectedRowVersion,
            actorId,
            requireAssigneeOrManager: true,
            "start",
            TaskTransitions.CanStart,
            (connection, transaction, tenantId, row, now) =>
            {
                var updated = SetStatusAsync(
                    connection, transaction, tenantId, taskId, TaskTransitions.InProgress, actorId, now,
                    snoozedUntil: null, snoozeReason: null, completedAt: null, completedBy: null, completionNote: null,
                    cancellationToken);
                return updated;
            },
            cancellationToken);

    public Task<Result<TaskSummaryDto>> CompleteAsync(
        Guid taskId,
        string? note,
        int expectedRowVersion,
        Guid actorId,
        CancellationToken cancellationToken = default)
    {
        if (note is { Length: > TaskRules.MaxReasonLength })
        {
            return Task.FromResult(Result.Failure<TaskSummaryDto>(Error.Validation(
                PlatformErrorCodes.TaskValidationFailed, "The completion note is too long.")));
        }

        return MutateAsync(
            taskId,
            expectedRowVersion,
            actorId,
            requireAssigneeOrManager: true,
            "complete",
            TaskTransitions.CanComplete,
            (connection, transaction, tenantId, row, now) =>
                SetStatusAsync(
                    connection, transaction, tenantId, taskId, TaskTransitions.Done, actorId, now,
                    snoozedUntil: null, snoozeReason: null, completedAt: now, completedBy: actorId,
                    completionNote: note?.Trim(), cancellationToken),
            cancellationToken);
    }

    public Task<Result<TaskSummaryDto>> SnoozeAsync(
        Guid taskId,
        DateTimeOffset snoozedUntil,
        string? reason,
        int expectedRowVersion,
        Guid actorId,
        CancellationToken cancellationToken = default)
    {
        if (snoozedUntil <= _clock.GetUtcNow())
        {
            return Task.FromResult(Result.Failure<TaskSummaryDto>(TaskRules.SnoozeUntilRequired()));
        }

        if (reason is { Length: > TaskRules.MaxReasonLength })
        {
            return Task.FromResult(Result.Failure<TaskSummaryDto>(Error.Validation(
                PlatformErrorCodes.TaskValidationFailed, "The snooze reason is too long.")));
        }

        return MutateAsync(
            taskId,
            expectedRowVersion,
            actorId,
            requireAssigneeOrManager: true,
            "snooze",
            TaskTransitions.CanSnooze,
            (connection, transaction, tenantId, row, now) =>
                SetStatusAsync(
                    connection, transaction, tenantId, taskId, TaskTransitions.Snoozed, actorId, now,
                    snoozedUntil: snoozedUntil, snoozeReason: reason?.Trim(), completedAt: null, completedBy: null,
                    completionNote: null, cancellationToken),
            cancellationToken);
    }

    public Task<Result<TaskSummaryDto>> ResumeAsync(
        Guid taskId,
        int expectedRowVersion,
        Guid actorId,
        CancellationToken cancellationToken = default) =>
        MutateAsync(
            taskId,
            expectedRowVersion,
            actorId,
            requireAssigneeOrManager: true,
            "resume",
            TaskTransitions.CanResume,
            (connection, transaction, tenantId, row, now) =>
                SetStatusAsync(
                    connection, transaction, tenantId, taskId, TaskTransitions.Open, actorId, now,
                    snoozedUntil: null, snoozeReason: null, completedAt: null, completedBy: null, completionNote: null,
                    cancellationToken),
            cancellationToken);

    public async Task<Result<TaskSummaryDto>> ReassignAsync(
        Guid taskId,
        Guid assigneeId,
        int expectedRowVersion,
        Guid actorId,
        CancellationToken cancellationToken = default)
    {
        if (assigneeId == Guid.Empty)
        {
            return Result.Failure<TaskSummaryDto>(Error.Validation(
                PlatformErrorCodes.TaskAssigneeInvalid, PlatformErrorCodes.English(PlatformErrorCodes.TaskAssigneeInvalid)));
        }

        var tenantId = CurrentTenant();
        var now = _clock.GetUtcNow();
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken).ConfigureAwait(false);

        var row = await LoadTaskRowAsync(connection, transaction, tenantId, taskId, forUpdate: true, cancellationToken).ConfigureAwait(false);
        if (row is null)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<TaskSummaryDto>(NotFound());
        }

        if (row.Value.RowVersion != expectedRowVersion)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<TaskSummaryDto>(TaskRules.PreconditionFailed());
        }

        if (!await CanManageTaskAsync(tenantId, actorId, row.Value.AssigneeId, cancellationToken).ConfigureAwait(false))
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<TaskSummaryDto>(TaskRules.NotAssigneeOrManager());
        }

        if (!TaskTransitions.CanReassign(row.Value.Status))
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<TaskSummaryDto>(TaskRules.InvalidTransition(row.Value.Status, "reassign"));
        }

        var today = await GetTenantTodayAsync(connection, transaction, tenantId, cancellationToken).ConfigureAwait(false);
        if (!await IsActiveUserAsync(connection, transaction, tenantId, assigneeId, cancellationToken).ConfigureAwait(false))
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<TaskSummaryDto>(Error.Validation(
                PlatformErrorCodes.TaskAssigneeInvalid, PlatformErrorCodes.English(PlatformErrorCodes.TaskAssigneeInvalid)));
        }

        if (row.Value.ProjectId is not null &&
            !await IsActiveProjectMemberAsync(connection, transaction, tenantId, row.Value.ProjectId.Value, assigneeId, today, cancellationToken).ConfigureAwait(false))
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<TaskSummaryDto>(Error.Validation(
                PlatformErrorCodes.TaskAssigneeInvalid, PlatformErrorCodes.English(PlatformErrorCodes.TaskAssigneeInvalid)));
        }

        await using (var update = Command(connection, transaction, """
            UPDATE platform.tasks
            SET assignee_id = @assigneeId, assigned_by = @actorId, updated_at = @now, updated_by = @actorId,
                row_version = row_version + 1
            WHERE tenant_id = @tenantId AND id = @id;
            """))
        {
            Add(update, "assigneeId", assigneeId);
            Add(update, "actorId", actorId);
            Add(update, "now", now);
            Add(update, "tenantId", tenantId);
            Add(update, "id", taskId);
            await update.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        await AddWatcherAsync(connection, transaction, tenantId, taskId, assigneeId, "assignee", now, cancellationToken).ConfigureAwait(false);
        await WriteAuditAsync(
            connection, transaction, tenantId, actorId, taskId, "task.reassigned",
            new { assigneeId = row.Value.AssigneeId }, new { assigneeId }, row.Value.ProjectId, cancellationToken).ConfigureAwait(false);

        var dto = await LoadTaskAsync(connection, transaction, taskId, cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        dto = (await EnrichAsync(tenantId, actorId, [dto!], cancellationToken).ConfigureAwait(false))[0];
        return Result.Success(dto);
    }

    public Task<Result<TaskSummaryDto>> CancelAsync(
        Guid taskId,
        string? reason,
        int expectedRowVersion,
        Guid actorId,
        CancellationToken cancellationToken = default)
    {
        if (reason is { Length: > TaskRules.MaxReasonLength })
        {
            return Task.FromResult(Result.Failure<TaskSummaryDto>(Error.Validation(
                PlatformErrorCodes.TaskValidationFailed, "The cancel reason is too long.")));
        }

        return MutateAsync(
            taskId,
            expectedRowVersion,
            actorId,
            requireAssigneeOrManager: true,
            "cancel",
            TaskTransitions.CanCancel,
            (connection, transaction, tenantId, row, now) =>
                SetStatusAsync(
                    connection, transaction, tenantId, taskId, TaskTransitions.Cancelled, actorId, now,
                    snoozedUntil: null, snoozeReason: null, completedAt: now, completedBy: actorId,
                    completionNote: reason?.Trim(), cancellationToken),
            cancellationToken);
    }

    public async Task<Result<TaskCommentListResponse>> ListCommentsAsync(
        Guid actorId,
        Guid taskId,
        CancellationToken cancellationToken = default)
    {
        var tenantId = CurrentTenant();
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken).ConfigureAwait(false);

        var row = await LoadTaskRowAsync(connection, transaction, tenantId, taskId, forUpdate: false, cancellationToken).ConfigureAwait(false);
        if (row is null)
        {
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<TaskCommentListResponse>(NotFound());
        }

        var scope = await LoadScopeAsync(connection, transaction, tenantId, actorId, cancellationToken).ConfigureAwait(false);
        if (!CanViewTask(scope, actorId, row.Value))
        {
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<TaskCommentListResponse>(NotFound());
        }

        var external = await IsExternalUserAsync(connection, transaction, tenantId, actorId, cancellationToken).ConfigureAwait(false);
        var items = new List<TaskCommentDto>();
        await using (var command = Command(connection, transaction, """
            SELECT c.id, c.entity_id, c.author_id, u.full_name_en, u.full_name_ar, u.email,
                   c.body, c.visibility, c.created_at, c.edited_at, c.mentioned_user_ids
            FROM platform.task_comments c
            JOIN platform.users u ON u.tenant_id = c.tenant_id AND u.id = c.author_id
            WHERE c.tenant_id = @tenantId AND c.entity_type = 'platform.task' AND c.entity_id = @taskId
              AND c.deleted_at IS NULL
              AND (@external = false OR c.visibility = 'shared_external')
            ORDER BY c.created_at ASC, c.id ASC;
            """))
        {
            Add(command, "tenantId", tenantId);
            Add(command, "taskId", taskId);
            Add(command, "external", external);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                items.Add(MapComment(reader));
            }
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return Result.Success(new TaskCommentListResponse(items));
    }

    public async Task<Result<TaskCommentDto>> CreateCommentAsync(
        Guid taskId,
        CreateTaskCommentRequest request,
        Guid actorId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var body = request.Body?.Trim();
        if (string.IsNullOrWhiteSpace(body) || body.Length > TaskRules.MaxCommentLength)
        {
            return Result.Failure<TaskCommentDto>(Error.Validation(
                PlatformErrorCodes.CommentInvalid, "A comment of 1 to 4000 characters is required."));
        }

        var visibility = string.IsNullOrWhiteSpace(request.Visibility) ? "internal" : request.Visibility.Trim().ToLowerInvariant();
        if (visibility is not ("internal" or "shared_external"))
        {
            return Result.Failure<TaskCommentDto>(Error.Validation(
                PlatformErrorCodes.CommentInvalid, "visibility must be internal or shared_external."));
        }

        var tenantId = CurrentTenant();
        var now = _clock.GetUtcNow();
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken).ConfigureAwait(false);

        var row = await LoadTaskRowAsync(connection, transaction, tenantId, taskId, forUpdate: false, cancellationToken).ConfigureAwait(false);
        if (row is null)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<TaskCommentDto>(NotFound());
        }

        var scope = await LoadScopeAsync(connection, transaction, tenantId, actorId, cancellationToken).ConfigureAwait(false);
        if (!CanViewTask(scope, actorId, row.Value))
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<TaskCommentDto>(Error.Forbidden(
                PlatformErrorCodes.TaskForbidden, PlatformErrorCodes.English(PlatformErrorCodes.TaskForbidden)));
        }

        var commentId = Guid.CreateVersion7();
        var mentionedUserIds = request.MentionedUserIds is { Count: > 0 }
            ? request.MentionedUserIds.Where(id => id != Guid.Empty).Distinct().ToArray()
            : null;
        await using (var insert = Command(connection, transaction, """
            INSERT INTO platform.task_comments
                (id, tenant_id, entity_type, entity_id, author_id, body, visibility, row_version, created_at, mentioned_user_ids)
            VALUES
                (@id, @tenantId, 'platform.task', @taskId, @authorId, @body, @visibility, 1, @now, @mentionedUserIds);
            """))
        {
            Add(insert, "id", commentId);
            Add(insert, "tenantId", tenantId);
            Add(insert, "taskId", taskId);
            Add(insert, "authorId", actorId);
            Add(insert, "body", body);
            Add(insert, "visibility", visibility);
            Add(insert, "now", now);
            Add(insert, "mentionedUserIds", mentionedUserIds is { Length: > 0 } ? mentionedUserIds : null);
            await insert.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        await AddWatcherAsync(connection, transaction, tenantId, taskId, actorId, "author", now, cancellationToken).ConfigureAwait(false);
        await AddWatcherAsync(connection, transaction, tenantId, taskId, row.Value.AssigneeId, "assignee", now, cancellationToken).ConfigureAwait(false);
        if (request.MentionedUserIds is { Count: > 0 })
        {
            foreach (var mentioned in request.MentionedUserIds.Distinct())
            {
                if (await IsActiveUserAsync(connection, transaction, tenantId, mentioned, cancellationToken).ConfigureAwait(false))
                {
                    await AddWatcherAsync(connection, transaction, tenantId, taskId, mentioned, "mention", now, cancellationToken).ConfigureAwait(false);
                }
            }
        }

        await WriteAuditAsync(
            connection, transaction, tenantId, actorId, taskId, "task.comment.created",
            null, new { commentId, visibility }, row.Value.ProjectId, cancellationToken).ConfigureAwait(false);

        var watcherIds = new List<Guid>();
        await using (var watchers = Command(connection, transaction, """
            SELECT user_id FROM platform.record_watchers
            WHERE tenant_id = @tenantId AND entity_type = 'platform.task' AND entity_id = @taskId
            ORDER BY created_at ASC, id ASC;
            """))
        {
            Add(watchers, "tenantId", tenantId);
            Add(watchers, "taskId", taskId);
            await using var reader = await watchers.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                watcherIds.Add(reader.GetGuid(0));
            }
        }

        var dto = await LoadCommentAsync(connection, transaction, commentId, cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        await NotifyCommentWatchersAsync(tenantId, taskId, row.Value.Number, row.Value.ProjectId, commentId, actorId, watcherIds, cancellationToken).ConfigureAwait(false);
        return Result.Success(dto!);
    }

    public async Task<Result<TaskCommentDto>> EditCommentAsync(
        Guid taskId,
        Guid commentId,
        UpdateTaskCommentRequest request,
        Guid actorId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var body = request.Body?.Trim();
        if (string.IsNullOrWhiteSpace(body) || body.Length > TaskRules.MaxCommentLength)
        {
            return Result.Failure<TaskCommentDto>(Error.Validation(
                PlatformErrorCodes.CommentInvalid, "A comment of 1 to 4000 characters is required."));
        }

        var tenantId = CurrentTenant();
        var now = _clock.GetUtcNow();
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken).ConfigureAwait(false);

        var row = await LoadTaskRowAsync(connection, transaction, tenantId, taskId, forUpdate: false, cancellationToken).ConfigureAwait(false);
        if (row is null)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<TaskCommentDto>(NotFound());
        }

        var scope = await LoadScopeAsync(connection, transaction, tenantId, actorId, cancellationToken).ConfigureAwait(false);
        if (!CanViewTask(scope, actorId, row.Value))
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<TaskCommentDto>(Error.Forbidden(
                PlatformErrorCodes.TaskForbidden, PlatformErrorCodes.English(PlatformErrorCodes.TaskForbidden)));
        }

        var comment = await LoadCommentStateAsync(connection, transaction, tenantId, taskId, commentId, cancellationToken).ConfigureAwait(false);
        if (comment is null)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<TaskCommentDto>(TaskRules.CommentNotFound());
        }

        var isAuthor = comment.Value.AuthorId == actorId;
        var isModerator = await _authorization
            .HasPermissionAsync(tenantId, actorId, TaskRules.CommentModeratePermission, cancellationToken)
            .ConfigureAwait(false);
        if (!isAuthor && !isModerator)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<TaskCommentDto>(TaskRules.CommentForbidden());
        }

        if (isAuthor && !isModerator && now - comment.Value.CreatedAt > TimeSpan.FromMinutes(TaskRules.CommentEditWindowMinutes))
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<TaskCommentDto>(TaskRules.CommentEditWindowClosed());
        }

        await using (var update = Command(connection, transaction, """
            UPDATE platform.task_comments
            SET body = @body, edited_at = @now, row_version = row_version + 1
            WHERE tenant_id = @tenantId AND id = @commentId AND entity_type = 'platform.task' AND entity_id = @taskId;
            """))
        {
            Add(update, "body", body);
            Add(update, "now", now);
            Add(update, "tenantId", tenantId);
            Add(update, "commentId", commentId);
            Add(update, "taskId", taskId);
            await update.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        await WriteAuditAsync(
            connection, transaction, tenantId, actorId, taskId, "task.comment.edited",
            new { body = comment.Value.Body }, new { commentId, body }, row.Value.ProjectId, cancellationToken).ConfigureAwait(false);

        var dto = await LoadCommentAsync(connection, transaction, commentId, cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return Result.Success(dto!);
    }

    public async Task<Result> DeleteCommentAsync(
        Guid taskId,
        Guid commentId,
        Guid actorId,
        CancellationToken cancellationToken = default)
    {
        var tenantId = CurrentTenant();
        var now = _clock.GetUtcNow();
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken).ConfigureAwait(false);

        var row = await LoadTaskRowAsync(connection, transaction, tenantId, taskId, forUpdate: false, cancellationToken).ConfigureAwait(false);
        if (row is null)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure(NotFound());
        }

        var scope = await LoadScopeAsync(connection, transaction, tenantId, actorId, cancellationToken).ConfigureAwait(false);
        if (!CanViewTask(scope, actorId, row.Value))
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure(Error.Forbidden(
                PlatformErrorCodes.TaskForbidden, PlatformErrorCodes.English(PlatformErrorCodes.TaskForbidden)));
        }

        var comment = await LoadCommentStateAsync(connection, transaction, tenantId, taskId, commentId, cancellationToken).ConfigureAwait(false);
        if (comment is null)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure(TaskRules.CommentNotFound());
        }

        var isAuthor = comment.Value.AuthorId == actorId;
        var isModerator = await _authorization
            .HasPermissionAsync(tenantId, actorId, TaskRules.CommentModeratePermission, cancellationToken)
            .ConfigureAwait(false);
        if (!isAuthor && !isModerator)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure(TaskRules.CommentForbidden());
        }

        await using (var update = Command(connection, transaction, """
            UPDATE platform.task_comments
            SET deleted_at = @now, row_version = row_version + 1
            WHERE tenant_id = @tenantId AND id = @commentId AND entity_type = 'platform.task' AND entity_id = @taskId;
            """))
        {
            Add(update, "now", now);
            Add(update, "tenantId", tenantId);
            Add(update, "commentId", commentId);
            Add(update, "taskId", taskId);
            await update.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        await WriteAuditAsync(
            connection, transaction, tenantId, actorId, taskId, "task.comment.deleted",
            new { commentId }, new { commentId, deleted = true }, row.Value.ProjectId, cancellationToken).ConfigureAwait(false);

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    public async Task<int> ReleaseSnoozedAsync(Guid tenantId, CancellationToken cancellationToken = default)
    {
        var now = _clock.GetUtcNow();
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken).ConfigureAwait(false);

        var released = new List<(Guid Id, Guid AssigneeId, Guid? ProjectId)>();
        await using (var select = Command(connection, transaction, """
            SELECT id, assignee_id, project_id, status
            FROM platform.tasks
            WHERE tenant_id = @tenantId AND status = 'snoozed'
              AND snoozed_until IS NOT NULL AND snoozed_until <= @now
            FOR UPDATE;
            """))
        {
            Add(select, "tenantId", tenantId);
            Add(select, "now", now);
            await using var reader = await select.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                released.Add((reader.GetGuid(0), reader.GetGuid(1), reader.IsDBNull(2) ? null : reader.GetGuid(2)));
            }
        }

        foreach (var item in released)
        {
            await using (var update = Command(connection, transaction, """
                UPDATE platform.tasks
                SET status = 'open', snoozed_until = NULL, snooze_reason = NULL,
                    updated_at = @now, updated_by = NULL, row_version = row_version + 1
                WHERE tenant_id = @tenantId AND id = @id;
                """))
            {
                Add(update, "now", now);
                Add(update, "tenantId", tenantId);
                Add(update, "id", item.Id);
                await update.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }

            await AddHistoryAsync(connection, transaction, tenantId, item.Id, TaskTransitions.Snoozed, TaskTransitions.Open, null, "snooze_released", now, cancellationToken).ConfigureAwait(false);
            await WriteAuditAsync(
                connection, transaction, tenantId, null, item.Id, "task.snooze_released",
                new { status = TaskTransitions.Snoozed }, new { status = TaskTransitions.Open },
                item.ProjectId, cancellationToken).ConfigureAwait(false);
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return released.Count;
    }

    public async Task<bool> ProjectApprovalTaskAsync(
        Guid tenantId,
        Guid approvalInstanceId,
        string recordType,
        Guid recordId,
        string recordNumber,
        Guid approverId,
        Guid? projectId,
        Guid actorId,
        CancellationToken cancellationToken = default)
    {
        if (tenantId == Guid.Empty || approverId == Guid.Empty || recordId == Guid.Empty || string.IsNullOrWhiteSpace(recordType))
        {
            return false;
        }

        var now = _clock.GetUtcNow();
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken).ConfigureAwait(false);

        var stepId = approvalInstanceId;
        await using (var step = Command(connection, transaction, """
            SELECT st.id
            FROM platform.approval_steps st
            JOIN platform.approval_instances i
              ON i.id = st.instance_id AND i.tenant_id = st.tenant_id
            WHERE st.tenant_id = @tenantId AND st.instance_id = @instanceId
              AND st.step_order = i.current_step
            ORDER BY st.step_order ASC
            LIMIT 1;
            """))
        {
            Add(step, "tenantId", tenantId);
            Add(step, "instanceId", approvalInstanceId);
            var value = await step.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
            if (value is Guid found)
            {
                stepId = found;
            }
        }

        var sourceKey = $"approval:{stepId}:{approverId}";

        var exists = false;
        await using (var check = Command(connection, transaction, """
            SELECT 1 FROM platform.tasks
            WHERE tenant_id = @tenantId AND source_key = @sourceKey;
            """))
        {
            Add(check, "tenantId", tenantId);
            Add(check, "sourceKey", sourceKey);
            exists = await check.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is not null;
        }

        if (exists)
        {
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return false;
        }

        var taskId = Guid.CreateVersion7();
        var number = await NextNumberAsync(connection, transaction, tenantId, cancellationToken).ConfigureAwait(false);
        var titleParams = JsonSerializer.Serialize(new Dictionary<string, string?>
        {
            ["recordNumber"] = recordNumber,
            ["recordType"] = recordType
        }, JsonOptions);
        var link = $"/system/approvals/instances/{approvalInstanceId}";

        await using (var insert = Command(connection, transaction, """
            INSERT INTO platform.tasks
                (id, tenant_id, number, kind, title_code, title_params, assignee_id, assigned_by,
                 project_id, entity_type, entity_id, link, priority, status, source_key, created_at)
            VALUES
                (@id, @tenantId, @number, 'approval', @titleCode, @titleParams::jsonb, @assigneeId, NULL,
                 @projectId, @recordType, @recordId, @link, 'high', 'open', @sourceKey, @now)
            ON CONFLICT (tenant_id, source_key) WHERE source_key IS NOT NULL DO NOTHING;
            """))
        {
            Add(insert, "id", taskId);
            Add(insert, "tenantId", tenantId);
            Add(insert, "number", number);
            Add(insert, "titleCode", TaskRules.ApprovalTitleCode);
            Add(insert, "titleParams", titleParams);
            Add(insert, "assigneeId", approverId);
            Add(insert, "projectId", projectId);
            Add(insert, "recordType", recordType);
            Add(insert, "recordId", recordId);
            Add(insert, "link", link);
            Add(insert, "sourceKey", sourceKey);
            Add(insert, "now", now);
            var inserted = await insert.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            if (inserted == 0)
            {
                await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
                return false;
            }
        }

        await AddHistoryAsync(connection, transaction, tenantId, taskId, null, TaskTransitions.Open, null, "approval_assigned", now, cancellationToken).ConfigureAwait(false);
        await AddWatcherAsync(connection, transaction, tenantId, taskId, approverId, "approver", now, cancellationToken).ConfigureAwait(false);
        await WriteAuditAsync(
            connection, transaction, tenantId, actorId == Guid.Empty ? null : actorId, taskId, "task.approval_projected",
            null, new { sourceKey, recordType, recordId, approverId }, projectId, cancellationToken).ConfigureAwait(false);

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async Task<bool> EnsureSystemTaskAsync(
        SystemTaskRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.TenantId == Guid.Empty || request.ProjectId == Guid.Empty || request.EntityId == Guid.Empty
            || string.IsNullOrWhiteSpace(request.SourceKey) || string.IsNullOrWhiteSpace(request.Title)
            || string.IsNullOrWhiteSpace(request.EntityType))
        {
            return false;
        }

        var kind = string.IsNullOrWhiteSpace(request.Kind) ? "action" : request.Kind.Trim().ToLowerInvariant();
        var priority = string.IsNullOrWhiteSpace(request.Priority) ? "normal" : request.Priority.Trim().ToLowerInvariant();
        if (!TaskTransitions.Kinds.Contains(kind) || !TaskTransitions.Priorities.Contains(priority))
        {
            return false;
        }

        var roles = request.AssigneeRoles.Count == 0
            ? new[] { "project_manager" }
            : request.AssigneeRoles.Where(r => !string.IsNullOrWhiteSpace(r)).Select(r => r.Trim()).Distinct().ToArray();
        if (roles.Length == 0)
        {
            roles = ["project_manager"];
        }

        var tenantId = request.TenantId;
        var now = _clock.GetUtcNow();
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken).ConfigureAwait(false);

        var exists = false;
        await using (var check = Command(connection, transaction, """
            SELECT 1 FROM platform.tasks WHERE tenant_id = @tenantId AND source_key = @sourceKey;
            """))
        {
            Add(check, "tenantId", tenantId);
            Add(check, "sourceKey", request.SourceKey);
            exists = await check.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is not null;
        }

        if (exists)
        {
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return false;
        }

        var today = await GetTenantTodayAsync(connection, transaction, tenantId, cancellationToken).ConfigureAwait(false);
        var members = new List<(Guid UserId, string[] Roles)>();
        await using (var query = Command(connection, transaction, """
            SELECT pm.user_id, pm.role_codes
            FROM platform.project_members pm
            JOIN platform.users u ON u.tenant_id = pm.tenant_id AND u.id = pm.user_id
            WHERE pm.tenant_id = @tenantId AND pm.project_id = @projectId
              AND u.status = 'active'
              AND (pm.ended_on IS NULL OR pm.ended_on >= @today)
            ORDER BY pm.added_at ASC, pm.user_id ASC;
            """))
        {
            Add(query, "tenantId", tenantId);
            Add(query, "projectId", request.ProjectId);
            Add(query, "today", today);
            await using var reader = await query.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                members.Add((reader.GetGuid(0), reader.IsDBNull(1) ? [] : reader.GetFieldValue<string[]>(1)));
            }
        }

        Guid? assigneeId = null;
        foreach (var role in roles)
        {
            var match = members.FirstOrDefault(m => m.Roles.Contains(role, StringComparer.Ordinal));
            if (match.UserId != Guid.Empty)
            {
                assigneeId = match.UserId;
                break;
            }
        }

        if (assigneeId is null)
        {
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            if (_logger?.IsEnabled(LogLevel.Information) == true)
            {
                _logger.LogInformation(
                    "No active project member with roles {Roles} for system task {SourceKey}; no task created.",
                    string.Join(",", roles),
                    request.SourceKey);
            }

            return false;
        }

        var taskId = Guid.CreateVersion7();
        var number = await NextNumberAsync(connection, transaction, tenantId, cancellationToken).ConfigureAwait(false);
        var titleParams = JsonSerializer.Serialize(new Dictionary<string, string?>
        {
            ["recordNumber"] = request.SourceNumber,
            ["sourceTitle"] = request.SourceTitle ?? request.Title
        }, JsonOptions);

        await using (var insert = Command(connection, transaction, """
            INSERT INTO platform.tasks
                (id, tenant_id, number, kind, title_text, title_params, description, assignee_id,
                 assigned_by, project_id, entity_type, entity_id, link, due_date, priority, status,
                 source_key, created_at, created_by)
            VALUES
                (@id, @tenantId, @number, @kind, @title, @titleParams::jsonb, @description, @assigneeId,
                 NULL, @projectId, @entityType, @entityId, @link, @dueDate, @priority, 'open',
                 @sourceKey, @now, @createdBy)
            ON CONFLICT (tenant_id, source_key) WHERE source_key IS NOT NULL DO NOTHING;
            """))
        {
            Add(insert, "id", taskId);
            Add(insert, "tenantId", tenantId);
            Add(insert, "number", number);
            Add(insert, "kind", kind);
            Add(insert, "title", request.Title.Trim());
            Add(insert, "titleParams", titleParams);
            Add(insert, "description", request.Description);
            Add(insert, "assigneeId", assigneeId.Value);
            Add(insert, "projectId", request.ProjectId);
            Add(insert, "entityType", request.EntityType.Trim());
            Add(insert, "entityId", request.EntityId);
            Add(insert, "link", request.Link);
            Add(insert, "dueDate", request.DueDate);
            Add(insert, "priority", priority);
            Add(insert, "sourceKey", request.SourceKey.Trim());
            Add(insert, "now", now);
            Add(insert, "createdBy", request.ActorId == Guid.Empty ? null : request.ActorId);
            var inserted = await insert.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            if (inserted == 0)
            {
                await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
                return false;
            }
        }

        await AddHistoryAsync(connection, transaction, tenantId, taskId, null, TaskTransitions.Open, null, "system_task", now, cancellationToken).ConfigureAwait(false);
        await AddWatcherAsync(connection, transaction, tenantId, taskId, assigneeId.Value, "assignee", now, cancellationToken).ConfigureAwait(false);
        await WriteAuditAsync(
            connection, transaction, tenantId, request.ActorId == Guid.Empty ? null : request.ActorId, taskId,
            "task.system_projected", null,
            new { request.SourceKey, request.EntityType, request.EntityId, assigneeId, request.ProjectId },
            request.ProjectId, cancellationToken).ConfigureAwait(false);

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async Task<int> ResolveSystemTaskAsync(
        Guid tenantId,
        string sourceKey,
        string? note = null,
        Guid? actorId = null,
        CancellationToken cancellationToken = default)
    {
        if (tenantId == Guid.Empty || string.IsNullOrWhiteSpace(sourceKey))
        {
            return 0;
        }

        var now = _clock.GetUtcNow();
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken).ConfigureAwait(false);

        var open = new List<(Guid Id, string Status, Guid? ProjectId)>();
        await using (var select = Command(connection, transaction, """
            SELECT id, status, project_id
            FROM platform.tasks
            WHERE tenant_id = @tenantId AND source_key = @sourceKey
              AND status IN ('open', 'in_progress', 'snoozed')
            FOR UPDATE;
            """))
        {
            Add(select, "tenantId", tenantId);
            Add(select, "sourceKey", sourceKey.Trim());
            await using var reader = await select.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                open.Add((
                    reader.GetGuid(0),
                    reader.GetString(1),
                    reader.IsDBNull(2) ? null : reader.GetGuid(2)));
            }
        }

        if (open.Count == 0)
        {
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return 0;
        }

        var completionNote = string.IsNullOrWhiteSpace(note) ? "source_resolved" : note.Trim();
        foreach (var task in open)
        {
            await using (var update = Command(connection, transaction, """
                UPDATE platform.tasks
                SET status = 'done', completed_at = @now, completed_by = @actorId,
                    completion_note = @note, updated_at = @now, row_version = row_version + 1
                WHERE tenant_id = @tenantId AND id = @id;
                """))
            {
                Add(update, "now", now);
                Add(update, "actorId", actorId);
                Add(update, "note", completionNote);
                Add(update, "tenantId", tenantId);
                Add(update, "id", task.Id);
                await update.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }

            await AddHistoryAsync(
                connection, transaction, tenantId, task.Id, task.Status, TaskTransitions.Done,
                actorId, completionNote, now, cancellationToken).ConfigureAwait(false);
            await WriteAuditAsync(
                connection, transaction, tenantId, actorId, task.Id, "task.system_resolved",
                new { status = task.Status }, new { status = TaskTransitions.Done, sourceKey },
                task.ProjectId, cancellationToken).ConfigureAwait(false);
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return open.Count;
    }

    public async Task<int> ResolveApprovalTasksAsync(
        Guid tenantId,
        Guid approvalInstanceId,
        string recordType,
        Guid recordId,
        string outcome,
        Guid? actorId,
        CancellationToken cancellationToken = default)
    {
        var now = _clock.GetUtcNow();
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken).ConfigureAwait(false);

        var open = new List<(Guid Id, Guid AssigneeId, string Status, Guid? ProjectId)>();
        await using (var select = Command(connection, transaction, """
            SELECT id, assignee_id, status, project_id
            FROM platform.tasks
            WHERE tenant_id = @tenantId AND entity_type = @recordType AND entity_id = @recordId
              AND source_key LIKE 'approval:%'
              AND status IN ('open', 'in_progress', 'snoozed')
            ORDER BY created_at ASC, id ASC
            FOR UPDATE;
            """))
        {
            Add(select, "tenantId", tenantId);
            Add(select, "recordType", recordType);
            Add(select, "recordId", recordId);
            await using var reader = await select.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                open.Add((
                    reader.GetGuid(0),
                    reader.GetGuid(1),
                    reader.GetString(2),
                    reader.IsDBNull(3) ? null : reader.GetGuid(3)));
            }
        }

        if (open.Count == 0)
        {
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return 0;
        }

        var actorTaskIndex = actorId is null
            ? -1
            : open.FindIndex(t => t.AssigneeId == actorId.Value);
        if (actorTaskIndex < 0)
        {
            actorTaskIndex = 0;
        }

        var completedCount = 0;
        for (var index = 0; index < open.Count; index++)
        {
            var task = open[index];
            var complete = index == actorTaskIndex;
            var targetStatus = complete ? TaskTransitions.Done : TaskTransitions.Cancelled;
            var historyNote = complete ? outcome : "approval_resolved";

            await using (var update = Command(connection, transaction, """
                UPDATE platform.tasks
                SET status = @status,
                    completed_at = @now,
                    completed_by = CASE WHEN @complete THEN @actorId ELSE NULL END,
                    completion_note = @note,
                    updated_at = @now,
                    row_version = row_version + 1
                WHERE tenant_id = @tenantId AND id = @id;
                """))
            {
                Add(update, "status", targetStatus);
                Add(update, "now", now);
                Add(update, "complete", complete);
                Add(update, "actorId", complete ? (object?)actorId : DBNull.Value);
                Add(update, "note", historyNote);
                Add(update, "tenantId", tenantId);
                Add(update, "id", task.Id);
                await update.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }

            await AddHistoryAsync(connection, transaction, tenantId, task.Id, task.Status, targetStatus, actorId, historyNote, now, cancellationToken).ConfigureAwait(false);
            await WriteAuditAsync(
                connection, transaction, tenantId, actorId, task.Id, complete ? "task.approval_completed" : "task.approval_cancelled",
                new { status = task.Status }, new { status = targetStatus, outcome }, task.ProjectId, cancellationToken).ConfigureAwait(false);
            completedCount++;
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return completedCount;
    }

    // ---------- mutation pipeline ----------

    private async Task<Result<TaskSummaryDto>> MutateAsync(
        Guid taskId,
        int expectedRowVersion,
        Guid actorId,
        bool requireAssigneeOrManager,
        string action,
        Func<string, bool> canApply,
        Func<DbConnection, DbTransaction, Guid, TaskRow, DateTimeOffset, Task<Result>> apply,
        CancellationToken cancellationToken)
    {
        var tenantId = CurrentTenant();
        var now = _clock.GetUtcNow();
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken).ConfigureAwait(false);

        var row = await LoadTaskRowAsync(connection, transaction, tenantId, taskId, forUpdate: true, cancellationToken).ConfigureAwait(false);
        if (row is null)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<TaskSummaryDto>(NotFound());
        }

        if (row.Value.RowVersion != expectedRowVersion)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<TaskSummaryDto>(TaskRules.PreconditionFailed());
        }

        if (requireAssigneeOrManager &&
            !await CanManageTaskAsync(tenantId, actorId, row.Value.AssigneeId, cancellationToken).ConfigureAwait(false))
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<TaskSummaryDto>(TaskRules.NotAssigneeOrManager());
        }

        if (!canApply(row.Value.Status))
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<TaskSummaryDto>(TaskRules.InvalidTransition(row.Value.Status, action));
        }

        var applied = await apply(connection, transaction, tenantId, row.Value, now).ConfigureAwait(false);
        if (applied.IsFailure)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<TaskSummaryDto>(applied.Error);
        }

        var dto = await LoadTaskAsync(connection, transaction, taskId, cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        dto = (await EnrichAsync(tenantId, actorId, [dto!], cancellationToken).ConfigureAwait(false))[0];
        return Result.Success(dto);
    }

    private async Task<Result> SetStatusAsync(
        DbConnection connection,
        DbTransaction transaction,
        Guid tenantId,
        Guid taskId,
        string targetStatus,
        Guid actorId,
        DateTimeOffset now,
        DateTimeOffset? snoozedUntil,
        string? snoozeReason,
        DateTimeOffset? completedAt,
        Guid? completedBy,
        string? completionNote,
        CancellationToken cancellationToken)
    {
        var currentStatus = string.Empty;
        Guid? projectId = null;
        await using (var current = Command(connection, transaction, """
            SELECT status, project_id FROM platform.tasks WHERE tenant_id = @tenantId AND id = @id;
            """))
        {
            Add(current, "tenantId", tenantId);
            Add(current, "id", taskId);
            await using var reader = await current.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            if (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                currentStatus = reader.GetString(0);
                projectId = reader.IsDBNull(1) ? null : reader.GetGuid(1);
            }
        }

        await using (var update = Command(connection, transaction, """
            UPDATE platform.tasks
            SET status = @status,
                snoozed_until = @snoozedUntil,
                snooze_reason = @snoozeReason,
                completed_at = @completedAt,
                completed_by = @completedBy,
                completion_note = @completionNote,
                updated_at = @now,
                updated_by = @actorId,
                row_version = row_version + 1
            WHERE tenant_id = @tenantId AND id = @id;
            """))
        {
            Add(update, "status", targetStatus);
            Add(update, "snoozedUntil", snoozedUntil);
            Add(update, "snoozeReason", snoozeReason);
            Add(update, "completedAt", completedAt);
            Add(update, "completedBy", completedBy);
            Add(update, "completionNote", completionNote);
            Add(update, "now", now);
            Add(update, "actorId", actorId);
            Add(update, "tenantId", tenantId);
            Add(update, "id", taskId);
            await update.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        await AddHistoryAsync(connection, transaction, tenantId, taskId, currentStatus, targetStatus, actorId, completionNote, now, cancellationToken).ConfigureAwait(false);
        await WriteAuditAsync(
            connection, transaction, tenantId, actorId, taskId, "task.status_changed",
            new { status = currentStatus }, new { status = targetStatus, snoozedUntil, completionNote },
            projectId, cancellationToken).ConfigureAwait(false);

        return Result.Success();
    }

    // ---------- reads ----------

    private static async Task<TaskSummaryDto?> LoadTaskAsync(
        DbConnection connection,
        DbTransaction? transaction,
        Guid taskId,
        CancellationToken cancellationToken)
    {
        await using var command = Command(connection, transaction, $"""
            SELECT {TaskMapper.SelectColumns}
            {TaskMapper.FromJoins}
            WHERE t.id = @id;
            """);
        Add(command, "id", taskId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        return await reader.ReadAsync(cancellationToken).ConfigureAwait(false) ? TaskMapper.Map(reader) : null;
    }

    private static async Task<TaskRow?> LoadTaskRowAsync(
        DbConnection connection,
        DbTransaction transaction,
        Guid tenantId,
        Guid taskId,
        bool forUpdate,
        CancellationToken cancellationToken)
    {
        var sql = """
            SELECT id, assignee_id, project_id, status, row_version, number
            FROM platform.tasks
            WHERE tenant_id = @tenantId AND id = @id
            """ + (forUpdate ? " FOR UPDATE;" : ";");
        await using var command = Command(connection, transaction, sql);
        Add(command, "id", taskId);
        Add(command, "tenantId", tenantId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        return new TaskRow(
            reader.GetGuid(0),
            reader.GetGuid(1),
            reader.IsDBNull(2) ? null : reader.GetGuid(2),
            reader.GetString(3),
            reader.GetInt32(4),
            reader.GetString(5));
    }

    private static async Task<TaskCommentDto?> LoadCommentAsync(
        DbConnection connection,
        DbTransaction transaction,
        Guid commentId,
        CancellationToken cancellationToken)
    {
        await using var command = Command(connection, transaction, """
            SELECT c.id, c.entity_id, c.author_id, u.full_name_en, u.full_name_ar, u.email,
                   c.body, c.visibility, c.created_at, c.edited_at, c.mentioned_user_ids
            FROM platform.task_comments c
            JOIN platform.users u ON u.tenant_id = c.tenant_id AND u.id = c.author_id
            WHERE c.id = @id;
            """);
        Add(command, "id", commentId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        return await reader.ReadAsync(cancellationToken).ConfigureAwait(false) ? MapComment(reader) : null;
    }

    private static TaskCommentDto MapComment(DbDataReader reader) =>
        new(
            reader.GetGuid(0),
            reader.GetGuid(1),
            new TaskUserDto(
                reader.GetGuid(2),
                reader.IsDBNull(3) ? null : reader.GetString(3),
                reader.IsDBNull(4) ? null : reader.GetString(4),
                reader.IsDBNull(5) ? null : reader.GetString(5)),
            reader.GetString(6),
            reader.GetString(7),
            reader.IsDBNull(10) ? null : reader.GetFieldValue<Guid[]>(10),
            reader.GetFieldValue<DateTimeOffset>(8),
            reader.IsDBNull(9) ? null : reader.GetFieldValue<DateTimeOffset>(9));

    private static async Task<CommentState?> LoadCommentStateAsync(
        DbConnection connection,
        DbTransaction transaction,
        Guid tenantId,
        Guid taskId,
        Guid commentId,
        CancellationToken cancellationToken)
    {
        await using var command = Command(connection, transaction, """
            SELECT author_id, body, created_at
            FROM platform.task_comments
            WHERE tenant_id = @tenantId AND id = @commentId
              AND entity_type = 'platform.task' AND entity_id = @taskId
              AND deleted_at IS NULL;
            """);
        Add(command, "tenantId", tenantId);
        Add(command, "commentId", commentId);
        Add(command, "taskId", taskId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        return new CommentState(
            reader.GetGuid(0),
            reader.GetString(1),
            reader.GetFieldValue<DateTimeOffset>(2));
    }

    private async Task NotifyCommentWatchersAsync(
        Guid tenantId,
        Guid taskId,
        string taskNumber,
        Guid? projectId,
        Guid commentId,
        Guid authorId,
        IReadOnlyList<Guid> watcherIds,
        CancellationToken cancellationToken)
    {
        if (_notifications is null)
        {
            return;
        }

        var recipients = watcherIds
            .Where(id => id != Guid.Empty && id != authorId)
            .Distinct()
            .Select(id => new NotificationRecipient(id))
            .ToArray();
        if (recipients.Length == 0)
        {
            return;
        }

        var intent = new NotificationIntent(
            IntentId: commentId,
            TemplateCode: "task.comment.created",
            Recipients: recipients,
            Parameters: new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["taskNumber"] = taskNumber
            },
            Link: "/tasks",
            EntityType: "platform.task",
            EntityId: taskId,
            ProjectId: projectId,
            Priority: "normal",
            ModuleCode: "platform");

        try
        {
            var result = await _notifications.EnqueueAsync(intent, cancellationToken).ConfigureAwait(false);
            if (result.IsFailure && _logger?.IsEnabled(LogLevel.Warning) == true)
            {
                _logger.LogWarning(
                    "Task comment notification enqueue failed for comment {CommentId}: {FailureCount} failure(s).",
                    commentId,
                    result.Failures.Count);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            if (_logger?.IsEnabled(LogLevel.Warning) == true)
            {
                _logger.LogWarning(ex, "Task comment notification enqueue failed for comment {CommentId}.", commentId);
            }
        }
    }

    private readonly record struct CommentState(Guid AuthorId, string Body, DateTimeOffset CreatedAt);

    // ---------- scope, permissions, helpers ----------

    private async Task<TaskScope> LoadScopeAsync(
        DbConnection connection,
        DbTransaction transaction,
        Guid tenantId,
        Guid actorId,
        CancellationToken cancellationToken)
    {
        var canViewAll = await _authorization
            .HasPermissionAsync(tenantId, actorId, TaskRules.ViewAllPermission, cancellationToken)
            .ConfigureAwait(false);
        var projectViewAll = await _authorization
            .HasPermissionAsync(tenantId, actorId, "platform.project.view_all", cancellationToken)
            .ConfigureAwait(false);
        var today = await GetTenantTodayAsync(connection, transaction, tenantId, cancellationToken).ConfigureAwait(false);
        var visibleProjects = new HashSet<Guid>();

        if (!projectViewAll)
        {
            await using var command = Command(connection, transaction, """
                SELECT project_id FROM platform.project_members
                WHERE tenant_id = @tenantId AND user_id = @userId
                  AND (ended_on IS NULL OR ended_on >= @today);
                """);
            Add(command, "tenantId", tenantId);
            Add(command, "userId", actorId);
            Add(command, "today", today);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                visibleProjects.Add(reader.GetGuid(0));
            }
        }

        return new TaskScope(canViewAll, projectViewAll, visibleProjects);
    }

    private async Task<bool> CanManageTaskAsync(Guid tenantId, Guid actorId, Guid assigneeId, CancellationToken cancellationToken)
    {
        if (actorId == assigneeId)
        {
            return true;
        }

        return await _authorization
            .HasPermissionAsync(tenantId, actorId, TaskRules.ManagePermission, cancellationToken)
            .ConfigureAwait(false);
    }

    private static bool CanViewTask(TaskScope scope, Guid actorId, TaskRow row)
    {
        if (row.AssigneeId == actorId)
        {
            return true;
        }

        return scope.CanViewAllTasks && (row.ProjectId is null || scope.CanAccessProject(row.ProjectId.Value));
    }

    private static async Task<bool> IsActiveUserAsync(
        DbConnection connection,
        DbTransaction transaction,
        Guid tenantId,
        Guid userId,
        CancellationToken cancellationToken)
    {
        await using var command = Command(connection, transaction, """
            SELECT 1 FROM platform.users
            WHERE tenant_id = @tenantId AND id = @userId AND status = 'active';
            """);
        Add(command, "tenantId", tenantId);
        Add(command, "userId", userId);
        return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is not null;
    }

    private static async Task<bool> IsActiveProjectMemberAsync(
        DbConnection connection,
        DbTransaction transaction,
        Guid tenantId,
        Guid projectId,
        Guid userId,
        DateOnly today,
        CancellationToken cancellationToken)
    {
        await using var command = Command(connection, transaction, """
            SELECT 1 FROM platform.project_members
            WHERE tenant_id = @tenantId AND project_id = @projectId AND user_id = @userId
              AND (ended_on IS NULL OR ended_on >= @today);
            """);
        Add(command, "tenantId", tenantId);
        Add(command, "projectId", projectId);
        Add(command, "userId", userId);
        Add(command, "today", today);
        return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is not null;
    }

    private static async Task<bool> IsExternalUserAsync(
        DbConnection connection,
        DbTransaction transaction,
        Guid tenantId,
        Guid userId,
        CancellationToken cancellationToken)
    {
        await using var command = Command(connection, transaction, """
            SELECT 1
            FROM platform.user_roles ur
            JOIN platform.roles r ON r.tenant_id = ur.tenant_id AND r.id = ur.role_id
            WHERE ur.tenant_id = @tenantId AND ur.user_id = @userId AND r.audience = 'external';
            """);
        Add(command, "tenantId", tenantId);
        Add(command, "userId", userId);
        return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is not null;
    }

    private async Task<DateOnly> GetTenantTodayAsync(
        DbConnection connection,
        DbTransaction transaction,
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        var (today, _, _) = await GetTenantDayAsync(connection, transaction, tenantId, cancellationToken).ConfigureAwait(false);
        return today;
    }

    private async Task<(DateOnly Today, DateTimeOffset DayStart, DateTimeOffset DayEnd)> GetTenantDayAsync(
        DbConnection connection,
        DbTransaction transaction,
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        string? timeZone = null;
        await using (var command = Command(connection, transaction, """
            SELECT time_zone FROM platform.tenants WHERE id = @tenantId;
            """))
        {
            Add(command, "tenantId", tenantId);
            timeZone = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) as string;
        }

        var tz = TenantTimeZoneHelper.ResolveTimeZone(timeZone);
        var localNow = TimeZoneInfo.ConvertTime(_clock.GetUtcNow(), tz);
        var today = DateOnly.FromDateTime(localNow.DateTime);
        var startLocal = DateTime.SpecifyKind(today.ToDateTime(TimeOnly.MinValue), DateTimeKind.Unspecified);
        var endLocal = DateTime.SpecifyKind(today.AddDays(1).ToDateTime(TimeOnly.MinValue), DateTimeKind.Unspecified);
        var start = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(startLocal, tz), TimeSpan.Zero);
        var end = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(endLocal, tz), TimeSpan.Zero);
        return (today, start, end);
    }

    private static async Task<string> NextNumberAsync(
        DbConnection connection,
        DbTransaction transaction,
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        await using var command = Command(connection, transaction, """
            INSERT INTO platform.task_number_sequences (tenant_id, last_value)
            VALUES (@tenantId, 1)
            ON CONFLICT (tenant_id) DO UPDATE
            SET last_value = platform.task_number_sequences.last_value + 1
            RETURNING 'TSK-' || lpad(last_value::text, 5, '0');
            """);
        Add(command, "tenantId", tenantId);
        var value = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        return Convert.ToString(value, CultureInfo.InvariantCulture) ?? "TSK-00001";
    }

    private static async Task AddHistoryAsync(
        DbConnection connection,
        DbTransaction transaction,
        Guid tenantId,
        Guid taskId,
        string? fromStatus,
        string toStatus,
        Guid? actorId,
        string? note,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await using var command = Command(connection, transaction, """
            INSERT INTO platform.task_status_history
                (id, tenant_id, task_id, from_status, to_status, actor_id, note, created_at)
            VALUES
                (@id, @tenantId, @taskId, @fromStatus, @toStatus, @actorId, @note, @now);
            """);
        Add(command, "id", Guid.CreateVersion7());
        Add(command, "tenantId", tenantId);
        Add(command, "taskId", taskId);
        Add(command, "fromStatus", fromStatus);
        Add(command, "toStatus", toStatus);
        Add(command, "actorId", actorId);
        Add(command, "note", note);
        Add(command, "now", now);
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task AddWatcherAsync(
        DbConnection connection,
        DbTransaction transaction,
        Guid tenantId,
        Guid taskId,
        Guid userId,
        string source,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await using var command = Command(connection, transaction, """
            INSERT INTO platform.record_watchers
                (id, tenant_id, entity_type, entity_id, user_id, source, created_at)
            VALUES
                (@id, @tenantId, 'platform.task', @taskId, @userId, @source, @now)
            ON CONFLICT (tenant_id, entity_type, entity_id, user_id) DO NOTHING;
            """);
        Add(command, "id", Guid.CreateVersion7());
        Add(command, "tenantId", tenantId);
        Add(command, "taskId", taskId);
        Add(command, "userId", userId);
        Add(command, "source", source);
        Add(command, "now", now);
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task WriteAuditAsync(
        DbConnection connection,
        DbTransaction transaction,
        Guid tenantId,
        Guid? actorId,
        Guid taskId,
        string action,
        object? before,
        object? after,
        Guid? projectId,
        CancellationToken cancellationToken)
    {
        var entry = new AuditEntry(
            TenantId: tenantId,
            UserId: actorId,
            EntityType: TaskEntityType,
            EntityId: taskId,
            Action: action,
            Before: before is null ? null : JsonSerializer.Serialize(before, JsonOptions),
            After: after is null ? null : JsonSerializer.Serialize(after, JsonOptions),
            ModuleCode: "platform",
            ProjectId: projectId);
        await _auditLog.WriteAsync(connection, transaction, entry, cancellationToken).ConfigureAwait(false);
    }

    private static void AddVisibilityPredicate(
        List<string> where,
        List<(string Name, object Value)> parameters,
        TaskScope scope,
        Guid actorId)
    {
        if (!scope.CanViewAllTasks)
        {
            where.Add("t.assignee_id = @actorId");
            parameters.Add(("actorId", actorId));
            return;
        }

        if (scope.ProjectViewAll)
        {
            return;
        }

        if (scope.VisibleProjectIds.Count == 0)
        {
            where.Add("(t.project_id IS NULL AND t.assignee_id = @actorId)");
            parameters.Add(("actorId", actorId));
            return;
        }

        where.Add("(t.project_id = ANY(@visibleProjects) OR (t.project_id IS NULL AND t.assignee_id = @actorId))");
        parameters.Add(("visibleProjects", scope.VisibleProjectIds.ToArray()));
        parameters.Add(("actorId", actorId));
    }

    private static string ModulePredicate(string column) =>
        $"""
        (CASE
            WHEN {column} IS NULL THEN NULL
            WHEN {column} LIKE 'procurement.supplier_invoice%' OR {column} LIKE 'procurement.payment%' THEN 'money'
            WHEN {column} LIKE 'procurement.%' THEN 'procurement'
            WHEN {column} LIKE 'planning.%' OR {column} LIKE 'core.project%' THEN 'site'
            WHEN {column} LIKE 'docs.%' OR {column} LIKE 'quality.%' THEN 'quality'
            WHEN {column} LIKE 'cash.%' OR {column} LIKE 'cost.%' OR {column} LIKE 'contracts.%' THEN 'money'
            ELSE 'site'
        END)
        """;

    private async Task<List<TaskSummaryDto>> EnrichAsync(
        Guid tenantId,
        Guid actorId,
        List<TaskSummaryDto> items,
        CancellationToken cancellationToken)
    {
        if (items.Count == 0)
        {
            return items;
        }

        if (_projectLookup is not null)
        {
            var projectIds = items
                .Where(x => x.Project is not null)
                .Select(x => x.Project!.Id)
                .Distinct()
                .ToArray();
            if (projectIds.Length > 0)
            {
                var projects = await _projectLookup
                    .GetAsync(tenantId, projectIds, cancellationToken)
                    .ConfigureAwait(false);
                for (var index = 0; index < items.Count; index++)
                {
                    if (items[index].Project is { } project && projects.TryGetValue(project.Id, out var label))
                    {
                        items[index] = items[index] with { Project = label };
                    }
                }
            }
        }

        var permissions = new Dictionary<string, bool>(StringComparer.Ordinal);
        for (var index = 0; index < items.Count; index++)
        {
            if (items[index].Source is not { } source)
            {
                continue;
            }

            var permission = TaskTransitions.SourcePermissionOf(source.EntityType);
            if (permission is null)
            {
                continue;
            }

            if (!permissions.TryGetValue(permission, out var visible))
            {
                visible = await _authorization
                    .HasPermissionAsync(tenantId, actorId, permission, cancellationToken)
                    .ConfigureAwait(false);
                permissions[permission] = visible;
            }

            if (!visible)
            {
                items[index] = items[index] with { Source = null };
            }
        }

        if (_sourceAccessLookup is not null)
        {
            var accessRefs = items
                .Where(x => x.Source is not null)
                .Select(x => new TaskSourceRef(x.Source!.EntityType, x.Source.EntityId))
                .Distinct()
                .ToArray();
            if (accessRefs.Length > 0)
            {
                var inaccessible = await _sourceAccessLookup
                    .GetInaccessibleAsync(tenantId, actorId, accessRefs, cancellationToken)
                    .ConfigureAwait(false);
                if (inaccessible.Count > 0)
                {
                    for (var index = 0; index < items.Count; index++)
                    {
                        if (items[index].Source is { } source &&
                            inaccessible.Contains(new TaskSourceRef(source.EntityType, source.EntityId)))
                        {
                            items[index] = items[index] with { Source = null };
                        }
                    }
                }
            }
        }

        if (_sourceTitleLookup is not null)
        {
            var refs = items
                .Where(x => x.Source is not null)
                .Select(x => new TaskSourceRef(x.Source!.EntityType, x.Source.EntityId))
                .Distinct()
                .ToArray();
            if (refs.Length > 0)
            {
                var titles = await _sourceTitleLookup
                    .GetAsync(tenantId, refs, cancellationToken)
                    .ConfigureAwait(false);
                for (var index = 0; index < items.Count; index++)
                {
                    if (items[index].Source is not { } source)
                    {
                        continue;
                    }

                    var key = new TaskSourceRef(source.EntityType, source.EntityId);
                    if (titles.TryGetValue(key, out var lookup) &&
                        (!string.IsNullOrWhiteSpace(lookup.Title) || !string.IsNullOrWhiteSpace(lookup.Code)))
                    {
                        items[index] = items[index] with
                        {
                            Source = source with
                            {
                                Code = lookup.Code ?? source.Code,
                                Title = lookup.Title ?? source.Title
                            }
                        };
                    }
                }
            }
        }

        return items;
    }

    private static TaskListResponse EmptyResponse() =>
        new([], new TaskColumnCounts(0, 0, 0, 0, 0), 0, null);

    private static Error NotFound() =>
        Error.NotFound(PlatformErrorCodes.TaskNotFound, PlatformErrorCodes.English(PlatformErrorCodes.TaskNotFound));

    private Guid CurrentTenant() => _tenantContext.Current.Value;

    private async Task<NpgsqlConnection> OpenAsync(CancellationToken cancellationToken)
    {
        var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        return connection;
    }

    private static async Task SetTenantAsync(
        DbConnection connection,
        DbTransaction transaction,
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        await using var command = Command(connection, transaction, "SELECT set_config('app.tenant_id', @tenantId::text, true);");
        Add(command, "tenantId", tenantId.ToString());
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private static NpgsqlCommand Command(DbConnection connection, DbTransaction? transaction, string sql)
    {
        var command = new NpgsqlCommand(sql, (NpgsqlConnection)connection, (NpgsqlTransaction?)transaction);
        return command;
    }

    private static void Add(DbCommand command, string name, object? value) =>
        command.Parameters.Add(new NpgsqlParameter(name, value ?? DBNull.Value));

    private static string EncodeCursor(DateTimeOffset createdAt, Guid id) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes(
            string.Create(CultureInfo.InvariantCulture, $"{createdAt.UtcTicks}|{id:D}")));

    private static bool TryDecodeCursor(string cursor, out DateTimeOffset createdAt, out Guid id)
    {
        createdAt = default;
        id = default;
        try
        {
            var raw = Encoding.UTF8.GetString(Convert.FromBase64String(cursor));
            var parts = raw.Split('|');
            if (parts.Length != 2 ||
                !long.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var ticks) ||
                !Guid.TryParse(parts[1], out id))
            {
                return false;
            }

            createdAt = new DateTimeOffset(ticks, TimeSpan.Zero);
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private readonly record struct TaskRow(Guid Id, Guid AssigneeId, Guid? ProjectId, string Status, int RowVersion, string Number);

    private sealed record TaskScope(bool CanViewAllTasks, bool ProjectViewAll, HashSet<Guid> VisibleProjectIds)
    {
        public bool CanAccessProject(Guid projectId) =>
            ProjectViewAll || VisibleProjectIds.Contains(projectId);
    }
}
