using System.Data;
using Construction.Platform.Contracts.Identity;
using Construction.Platform.Contracts.Search;
using Construction.Platform.Core.Application.Identity;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace Construction.Platform.Infrastructure.Search;

/// <summary>
/// Platform-module <see cref="ISearchProvider"/> searching tenant-scoped Platform entities
/// (tasks, users, notifications) under strict PostgreSQL RLS, permission, and project visibility checks.
/// </summary>
public sealed class PlatformSearchProvider : ISearchProvider
{
    private readonly string _connectionString;
    private readonly IAuthorizationContext _authorization;
    private readonly IProjectVisibilityService _projectVisibility;

    public PlatformSearchProvider(
        IConfiguration configuration,
        IAuthorizationContext authorization,
        IProjectVisibilityService projectVisibility)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        _connectionString = configuration.GetConnectionString("Default")
            ?? throw new InvalidOperationException("Connection string 'Default' is not configured.");
        _authorization = authorization ?? throw new ArgumentNullException(nameof(authorization));
        _projectVisibility = projectVisibility ?? throw new ArgumentNullException(nameof(projectVisibility));
    }

    public string Module => "platform";

    public async Task<IReadOnlyList<SearchHit>> SearchAsync(
        Guid tenantId,
        Guid actorId,
        SearchQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (tenantId == Guid.Empty || actorId == Guid.Empty)
        {
            return [];
        }

        var normalized = GlobalSearchService.NormalizeQuery(query.Query);
        if (normalized.Length < SearchQueryLimits.MinQueryLength)
        {
            return [];
        }

        var limit = Math.Clamp(query.PerProviderLimit, 1, SearchQueryLimits.MaxPerProviderLimit);
        var pattern = $"%{GlobalSearchService.EscapeLikePattern(normalized)}%";

        var visibility = await _projectVisibility
            .GetVisibilityAsync(tenantId, actorId, cancellationToken)
            .ConfigureAwait(false);

        if (query.ProjectId is not null && !visibility.CanAccess(query.ProjectId.Value))
        {
            return [];
        }

        var canViewAllTasks = await _authorization
            .HasPermissionAsync(tenantId, actorId, "platform.task.view_all", cancellationToken)
            .ConfigureAwait(false);
        var canViewUsers = await _authorization
            .HasPermissionAsync(tenantId, actorId, "platform.user.view", cancellationToken)
            .ConfigureAwait(false);

        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken).ConfigureAwait(false);

        var hits = new List<SearchHit>(limit * 2);

        await SearchTasksAsync(
            connection,
            transaction,
            tenantId,
            actorId,
            pattern,
            query.ProjectId,
            canViewAllTasks,
            visibility,
            limit,
            hits,
            cancellationToken).ConfigureAwait(false);

        if (canViewUsers)
        {
            await SearchUsersAsync(
                connection,
                transaction,
                tenantId,
                pattern,
                query.ProjectId,
                limit,
                hits,
                cancellationToken).ConfigureAwait(false);
        }

        if (query.ProjectId is null)
        {
            await SearchNotificationsAsync(
                connection,
                transaction,
                tenantId,
                actorId,
                pattern,
                limit,
                hits,
                cancellationToken).ConfigureAwait(false);
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);

        return hits
            .OrderByDescending(h => h.UpdatedAt ?? DateTimeOffset.MinValue)
            .ThenBy(h => h.Title, StringComparer.OrdinalIgnoreCase)
            .Take(limit)
            .ToArray();
    }

    private static async Task SearchTasksAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        Guid tenantId,
        Guid actorId,
        string pattern,
        Guid? projectId,
        bool canViewAllTasks,
        ProjectVisibilityScope visibility,
        int limit,
        List<SearchHit> hits,
        CancellationToken cancellationToken)
    {
        var visibleProjects = visibility.VisibleProjectIds.ToArray();

        const string sql = """
            SELECT id, number, title_text, title_code, status, project_id, link, COALESCE(updated_at, created_at) AS effective_at
            FROM platform.tasks
            WHERE tenant_id = @tenantId
              AND status <> 'cancelled'
              AND (@projectId IS NULL OR project_id = @projectId)
              AND (
                  assignee_id = @actorId
                  OR (
                      @canViewAllTasks = true
                      AND (project_id IS NULL OR @viewAllProjects = true OR project_id = ANY(@visibleProjectIds))
                  )
              )
              AND (
                  number ILIKE @pattern ESCAPE '\'
                  OR COALESCE(title_text, '') ILIKE @pattern ESCAPE '\'
                  OR COALESCE(description, '') ILIKE @pattern ESCAPE '\'
              )
            ORDER BY COALESCE(updated_at, created_at) DESC, id ASC
            LIMIT @limit;
            """;

        await using var cmd = new NpgsqlCommand(sql, connection, transaction);
        cmd.Parameters.AddWithValue("tenantId", tenantId);
        cmd.Parameters.AddWithValue("actorId", actorId);
        cmd.Parameters.Add("projectId", NpgsqlTypes.NpgsqlDbType.Uuid).Value = projectId ?? (object)DBNull.Value;
        cmd.Parameters.AddWithValue("canViewAllTasks", canViewAllTasks);
        cmd.Parameters.AddWithValue("viewAllProjects", visibility.ViewAll);
        cmd.Parameters.Add("visibleProjectIds", NpgsqlTypes.NpgsqlDbType.Array | NpgsqlTypes.NpgsqlDbType.Uuid).Value = visibleProjects;
        cmd.Parameters.AddWithValue("pattern", pattern);
        cmd.Parameters.AddWithValue("limit", limit);

        await using var reader = await cmd.ExecuteReaderAsync(CommandBehavior.SequentialAccess, cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var id = reader.GetGuid(0);
            var number = reader.GetString(1);
            var titleText = reader.IsDBNull(2) ? null : reader.GetString(2);
            var titleCode = reader.IsDBNull(3) ? null : reader.GetString(3);
            var status = reader.GetString(4);
            var taskProjectId = reader.IsDBNull(5) ? (Guid?)null : reader.GetGuid(5);
            var link = reader.IsDBNull(6) ? null : reader.GetString(6);
            var updatedAt = reader.GetFieldValue<DateTimeOffset>(7);

            hits.Add(new SearchHit(
                Module: "platform",
                EntityType: "platform.task",
                EntityId: id,
                Title: titleText ?? titleCode ?? number,
                Subtitle: status,
                Code: number,
                Link: string.IsNullOrWhiteSpace(link) ? $"/tasks/{id}" : link,
                ProjectId: taskProjectId,
                UpdatedAt: updatedAt));
        }
    }

    private static async Task SearchUsersAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        Guid tenantId,
        string pattern,
        Guid? projectId,
        int limit,
        List<SearchHit> hits,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT u.id, u.email::text, u.full_name_en, u.full_name_ar, u.job_title, u.updated_at
            FROM platform.users u
            WHERE u.tenant_id = @tenantId
              AND u.status IN ('active', 'invited')
              AND (
                  @projectId IS NULL
                  OR EXISTS (
                      SELECT 1
                      FROM platform.project_members pm
                      WHERE pm.tenant_id = u.tenant_id
                        AND pm.project_id = @projectId
                        AND pm.user_id = u.id
                  )
              )
              AND (
                  COALESCE(u.full_name_en, '') ILIKE @pattern ESCAPE '\'
                  OR COALESCE(u.full_name_ar, '') ILIKE @pattern ESCAPE '\'
                  OR u.email::text ILIKE @pattern ESCAPE '\'
                  OR COALESCE(u.job_title, '') ILIKE @pattern ESCAPE '\'
              )
            ORDER BY u.updated_at DESC, u.id ASC
            LIMIT @limit;
            """;

        await using var cmd = new NpgsqlCommand(sql, connection, transaction);
        cmd.Parameters.AddWithValue("tenantId", tenantId);
        cmd.Parameters.Add("projectId", NpgsqlTypes.NpgsqlDbType.Uuid).Value = projectId ?? (object)DBNull.Value;
        cmd.Parameters.AddWithValue("pattern", pattern);
        cmd.Parameters.AddWithValue("limit", limit);

        await using var reader = await cmd.ExecuteReaderAsync(CommandBehavior.SequentialAccess, cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var id = reader.GetGuid(0);
            var email = reader.GetString(1);
            var fullNameEn = reader.IsDBNull(2) ? null : reader.GetString(2);
            var fullNameAr = reader.IsDBNull(3) ? null : reader.GetString(3);
            var jobTitle = reader.IsDBNull(4) ? null : reader.GetString(4);
            var updatedAtRaw = reader.GetDateTime(5);
            var updatedAt = new DateTimeOffset(DateTime.SpecifyKind(updatedAtRaw, DateTimeKind.Utc));

            var displayName = !string.IsNullOrWhiteSpace(fullNameEn)
                ? fullNameEn
                : !string.IsNullOrWhiteSpace(fullNameAr)
                    ? fullNameAr
                    : email;

            hits.Add(new SearchHit(
                Module: "platform",
                EntityType: "platform.user",
                EntityId: id,
                Title: displayName,
                Subtitle: jobTitle ?? email,
                Code: email,
                Link: $"/settings/users/{id}",
                ProjectId: projectId,
                UpdatedAt: updatedAt));
        }
    }

    private static async Task SearchNotificationsAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        Guid tenantId,
        Guid actorId,
        string pattern,
        int limit,
        List<SearchHit> hits,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT id, title, body, category, link, created_at
            FROM platform.notifications
            WHERE tenant_id = @tenantId
              AND recipient_id = @actorId
              AND archived_at IS NULL
              AND (
                  title ILIKE @pattern ESCAPE '\'
                  OR body ILIKE @pattern ESCAPE '\'
              )
            ORDER BY created_at DESC, id ASC
            LIMIT @limit;
            """;

        await using var cmd = new NpgsqlCommand(sql, connection, transaction);
        cmd.Parameters.AddWithValue("tenantId", tenantId);
        cmd.Parameters.AddWithValue("actorId", actorId);
        cmd.Parameters.AddWithValue("pattern", pattern);
        cmd.Parameters.AddWithValue("limit", limit);

        await using var reader = await cmd.ExecuteReaderAsync(CommandBehavior.SequentialAccess, cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var id = reader.GetGuid(0);
            var title = reader.GetString(1);
            var body = reader.GetString(2);
            var category = reader.GetString(3);
            var link = reader.IsDBNull(4) ? null : reader.GetString(4);
            var createdAt = reader.GetFieldValue<DateTimeOffset>(5);

            hits.Add(new SearchHit(
                Module: "platform",
                EntityType: "platform.notification",
                EntityId: id,
                Title: title,
                Subtitle: body.Length > 120 ? body[..120] : body,
                Code: category,
                Link: string.IsNullOrWhiteSpace(link) ? "/notifications" : link,
                ProjectId: null,
                UpdatedAt: createdAt));
        }
    }

    private static async Task SetTenantAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        await using var cmd = new NpgsqlCommand("SELECT set_config('app.tenant_id', @tid, true);", connection, transaction);
        cmd.Parameters.AddWithValue("tid", tenantId.ToString("D"));
        await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }
}
