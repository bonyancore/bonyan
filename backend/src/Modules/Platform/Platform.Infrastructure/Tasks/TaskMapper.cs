using System.Data.Common;
using System.Text.Json;
using Construction.Platform.Contracts.Tasks;
using Construction.Platform.Core.Application.Tasks;

namespace Construction.Platform.Infrastructure.Tasks;

internal static class TaskMapper
{
    public const string TaskEntityType = "platform.task";

    public const string SelectColumns = """
        t.id, t.number, t.kind, t.title_code, t.title_params, t.title_text, t.description,
        t.status, t.priority, t.due_date, t.snoozed_until, t.snooze_reason,
        t.completed_at, t.completed_by, t.completion_note,
        t.assignee_id, au.full_name_en, au.full_name_ar, au.email,
        t.assigned_by, bu.full_name_en, bu.full_name_ar, bu.email,
        t.project_id,
        t.entity_type, t.entity_id, t.link,
        t.row_version, t.created_at, t.updated_at
        """;

    public const string FromJoins = """
        FROM platform.tasks t
        JOIN platform.users au ON au.tenant_id = t.tenant_id AND au.id = t.assignee_id
        LEFT JOIN platform.users bu ON bu.tenant_id = t.tenant_id AND bu.id = t.assigned_by
        """;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static TaskSummaryDto Map(DbDataReader reader, int offset = 0)
    {
        var id = reader.GetGuid(offset + 0);
        var number = reader.GetString(offset + 1);
        var kind = reader.GetString(offset + 2);
        var titleCode = reader.IsDBNull(offset + 3) ? null : reader.GetString(offset + 3);
        var titleParams = ReadParams(reader, offset + 4);
        var titleText = reader.IsDBNull(offset + 5) ? null : reader.GetString(offset + 5);
        var description = reader.IsDBNull(offset + 6) ? null : reader.GetString(offset + 6);
        var status = reader.GetString(offset + 7);
        var priority = reader.GetString(offset + 8);
        DateOnly? dueDate = reader.IsDBNull(offset + 9) ? null : reader.GetFieldValue<DateOnly>(offset + 9);
        DateTimeOffset? snoozedUntil = reader.IsDBNull(offset + 10) ? null : reader.GetFieldValue<DateTimeOffset>(offset + 10);
        var snoozeReason = reader.IsDBNull(offset + 11) ? null : reader.GetString(offset + 11);
        DateTimeOffset? completedAt = reader.IsDBNull(offset + 12) ? null : reader.GetFieldValue<DateTimeOffset>(offset + 12);
        Guid? completedBy = reader.IsDBNull(offset + 13) ? null : reader.GetGuid(offset + 13);
        var completionNote = reader.IsDBNull(offset + 14) ? null : reader.GetString(offset + 14);

        var assignee = new TaskUserDto(
            reader.GetGuid(offset + 15),
            reader.IsDBNull(offset + 16) ? null : reader.GetString(offset + 16),
            reader.IsDBNull(offset + 17) ? null : reader.GetString(offset + 17),
            reader.IsDBNull(offset + 18) ? null : reader.GetString(offset + 18));

        TaskUserDto? assignedBy = reader.IsDBNull(offset + 19)
            ? null
            : new TaskUserDto(
                reader.GetGuid(offset + 19),
                reader.IsDBNull(offset + 20) ? null : reader.GetString(offset + 20),
                reader.IsDBNull(offset + 21) ? null : reader.GetString(offset + 21),
                reader.IsDBNull(offset + 22) ? null : reader.GetString(offset + 22));

        TaskProjectDto? project = reader.IsDBNull(offset + 23)
            ? null
            : new TaskProjectDto(reader.GetGuid(offset + 23), null, null, null);

        var entityType = reader.IsDBNull(offset + 24) ? null : reader.GetString(offset + 24);
        Guid? entityId = reader.IsDBNull(offset + 25) ? null : reader.GetGuid(offset + 25);
        var link = reader.IsDBNull(offset + 26) ? null : reader.GetString(offset + 26);

        var title = ResolveTitle(titleText, titleCode, titleParams);

        TaskSourceDto? source = null;
        if (!string.IsNullOrWhiteSpace(entityType) && entityId is not null)
        {
            var module = TaskTransitions.ModuleOfEntityType(entityType) ?? "site";
            var sourceCode = titleParams is not null && titleParams.TryGetValue("recordNumber", out var recordNumber)
                ? recordNumber
                : null;
            var explicitTitle = titleParams is not null && titleParams.TryGetValue("sourceTitle", out var rawTitle)
                ? rawTitle
                : null;
            var sourceTitle = string.IsNullOrWhiteSpace(explicitTitle) ? title : explicitTitle;
            source = new TaskSourceDto(module, entityType, entityId.Value, sourceCode, sourceTitle, link);
        }

        return new TaskSummaryDto(
            id,
            number,
            kind,
            title,
            titleCode,
            titleParams,
            description,
            status,
            priority,
            dueDate,
            snoozedUntil,
            snoozeReason,
            completedAt,
            completedBy,
            completionNote,
            assignee,
            assignedBy,
            project,
            source,
            reader.GetInt32(offset + 27),
            reader.GetFieldValue<DateTimeOffset>(offset + 28),
            reader.IsDBNull(offset + 29) ? null : reader.GetFieldValue<DateTimeOffset>(offset + 29));
    }

    public static IReadOnlyDictionary<string, string?>? ReadParams(DbDataReader reader, int ordinal)
    {
        if (reader.IsDBNull(ordinal))
        {
            return null;
        }

        var raw = reader.GetString(ordinal);
        try
        {
            var parsed = JsonSerializer.Deserialize<Dictionary<string, string?>>(raw, JsonOptions);
            return parsed;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static string? ResolveTitle(
        string? titleText,
        string? titleCode,
        IReadOnlyDictionary<string, string?>? titleParams)
    {
        if (!string.IsNullOrWhiteSpace(titleText))
        {
            return titleText;
        }

        var reference = titleParams is not null && titleParams.TryGetValue("recordNumber", out var number)
            ? number
            : null;

        return titleCode switch
        {
            TaskRules.ApprovalTitleCode => string.IsNullOrWhiteSpace(reference)
                ? "Approve pending record"
                : $"Approve {reference}",
            TaskRules.ApprovalCompletedTitleCode => string.IsNullOrWhiteSpace(reference)
                ? "Approval decided"
                : $"Approval decided {reference}",
            null or "" => null,
            _ => titleCode
        };
    }
}
