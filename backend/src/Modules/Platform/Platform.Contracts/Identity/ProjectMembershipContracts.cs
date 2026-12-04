using System.Text.Json;
using System.Text.Json.Serialization;
using Construction.Kernel;

namespace Construction.Platform.Contracts.Identity;

/// <summary>
/// Request-scoped project authorization guard and visible-project resolver
/// (Spec 01 §6.2 BR-PLT-12, BR-PLT-13).
/// </summary>
public interface IProjectContext
{
    /// <summary>
    /// Verifies whether the current authenticated user can access <paramref name="projectId"/>
    /// and, when <paramref name="requiredPermissionCode"/> is provided, whether that permission
    /// survives project-level <c>role_codes</c> narrowing (BR-PLT-10, BR-PLT-12).
    /// Returns <see cref="Result.Success"/> if allowed, <c>404 platform.not_found</c> when not an active member
    /// (unless <c>platform.project.view_all</c> for reads only), or <c>403 platform.forbidden</c> when an active
    /// member lacks the narrowed permission on this project.
    /// </summary>
    Task<Result> EnsureAccessAsync(
        Guid projectId,
        bool isWrite,
        string? requiredPermissionCode = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Computes the set of projects visible to the current user once per request (BR-PLT-13).
    /// </summary>
    Task<VisibleProjectsResult> GetVisibleProjectsAsync(
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the active membership scope for the current user on <paramref name="projectId"/>,
    /// or <c>null</c> if the user is not an active member.
    /// </summary>
    Task<ProjectMemberEffectiveScope?> GetMemberScopeAsync(
        Guid projectId,
        CancellationToken cancellationToken = default);
}

public sealed record VisibleProjectsResult(
    bool HasViewAll,
    IReadOnlySet<Guid> ProjectIds);

public sealed record ProjectMemberEffectiveScope(
    Guid ProjectId,
    IReadOnlyList<string> RoleCodes,
    IReadOnlyDictionary<string, ProjectMemberLimitDto> Limits,
    bool? CanSeeCosts,
    DateOnly? EndedOn);

public sealed record ProjectMemberLimitDto(
    decimal MaxAmount,
    string Currency);

public sealed record AddProjectMemberRequest(
    Guid UserId,
    IReadOnlyList<string>? RoleCodes = null,
    IReadOnlyDictionary<string, ProjectMemberLimitDto>? Limits = null,
    bool? CanSeeCosts = null,
    DateOnly? EndedOn = null);

/// <summary>
/// Patch payload for updating or reactivating a project membership (Spec 01 §7.3).
/// Tracks explicit property presence so an omitted <c>endedOn</c> preserves the current value,
/// while an explicit <c>"endedOn": null</c> reactivates an ended membership.
/// </summary>
[JsonConverter(typeof(UpdateProjectMemberRequestJsonConverter))]
public sealed record UpdateProjectMemberRequest
{
    public bool HasRoleCodes { get; init; }
    public IReadOnlyList<string>? RoleCodes { get; init; }

    public bool HasLimits { get; init; }
    public IReadOnlyDictionary<string, ProjectMemberLimitDto>? Limits { get; init; }

    public bool HasCanSeeCosts { get; init; }
    public bool? CanSeeCosts { get; init; }

    public bool HasEndedOn { get; init; }
    public DateOnly? EndedOn { get; init; }
}

public sealed class UpdateProjectMemberRequestJsonConverter : JsonConverter<UpdateProjectMemberRequest>
{
    public override UpdateProjectMemberRequest Read(
        ref Utf8JsonReader reader,
        Type typeToConvert,
        JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.StartObject)
        {
            throw new JsonException("Expected JSON object for UpdateProjectMemberRequest.");
        }

        using var doc = JsonDocument.ParseValue(ref reader);
        var root = doc.RootElement;

        bool hasRoleCodes = false;
        IReadOnlyList<string>? roleCodes = null;
        bool hasLimits = false;
        IReadOnlyDictionary<string, ProjectMemberLimitDto>? limits = null;
        bool hasCanSeeCosts = false;
        bool? canSeeCosts = null;
        bool hasEndedOn = false;
        DateOnly? endedOn = null;

        foreach (var prop in root.EnumerateObject())
        {
            if (string.Equals(prop.Name, "roleCodes", StringComparison.OrdinalIgnoreCase))
            {
                hasRoleCodes = true;
                roleCodes = prop.Value.ValueKind == JsonValueKind.Null
                    ? []
                    : JsonSerializer.Deserialize<List<string>>(prop.Value.GetRawText(), options);
            }
            else if (string.Equals(prop.Name, "limits", StringComparison.OrdinalIgnoreCase))
            {
                hasLimits = true;
                limits = prop.Value.ValueKind == JsonValueKind.Null
                    ? new Dictionary<string, ProjectMemberLimitDto>(StringComparer.Ordinal)
                    : JsonSerializer.Deserialize<Dictionary<string, ProjectMemberLimitDto>>(prop.Value.GetRawText(), options);
            }
            else if (string.Equals(prop.Name, "canSeeCosts", StringComparison.OrdinalIgnoreCase))
            {
                hasCanSeeCosts = true;
                canSeeCosts = prop.Value.ValueKind == JsonValueKind.Null
                    ? null
                    : prop.Value.GetBoolean();
            }
            else if (string.Equals(prop.Name, "endedOn", StringComparison.OrdinalIgnoreCase))
            {
                hasEndedOn = true;
                endedOn = prop.Value.ValueKind == JsonValueKind.Null
                    ? null
                    : JsonSerializer.Deserialize<DateOnly>(prop.Value.GetRawText(), options);
            }
        }

        return new UpdateProjectMemberRequest
        {
            HasRoleCodes = hasRoleCodes,
            RoleCodes = roleCodes,
            HasLimits = hasLimits,
            Limits = limits,
            HasCanSeeCosts = hasCanSeeCosts,
            CanSeeCosts = canSeeCosts,
            HasEndedOn = hasEndedOn,
            EndedOn = endedOn
        };
    }

    public override void Write(
        Utf8JsonWriter writer,
        UpdateProjectMemberRequest value,
        JsonSerializerOptions options)
    {
        writer.WriteStartObject();
        if (value.HasRoleCodes)
        {
            writer.WritePropertyName("roleCodes");
            JsonSerializer.Serialize(writer, value.RoleCodes, options);
        }

        if (value.HasLimits)
        {
            writer.WritePropertyName("limits");
            JsonSerializer.Serialize(writer, value.Limits, options);
        }

        if (value.HasCanSeeCosts)
        {
            writer.WritePropertyName("canSeeCosts");
            if (value.CanSeeCosts.HasValue)
            {
                writer.WriteBooleanValue(value.CanSeeCosts.Value);
            }
            else
            {
                writer.WriteNullValue();
            }
        }

        if (value.HasEndedOn)
        {
            writer.WritePropertyName("endedOn");
            if (value.EndedOn.HasValue)
            {
                JsonSerializer.Serialize(writer, value.EndedOn.Value, options);
            }
            else
            {
                writer.WriteNullValue();
            }
        }

        writer.WriteEndObject();
    }
}

public sealed record ProjectMemberResponse(
    Guid Id,
    Guid ProjectId,
    Guid UserId,
    string? Email,
    string? FullNameAr,
    string? FullNameEn,
    IReadOnlyList<string> RoleCodes,
    IReadOnlyDictionary<string, ProjectMemberLimitDto> Limits,
    bool? CanSeeCosts,
    Guid AddedBy,
    DateTimeOffset AddedAt,
    DateOnly? EndedOn,
    bool IsActive,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record MePermissionsResponse(
    Guid UserId,
    Guid TenantId,
    Guid? ProjectId,
    IReadOnlyList<string> Roles,
    IReadOnlyList<string> Permissions,
    bool HasProjectViewAll,
    IReadOnlyList<Guid> VisibleProjectIds,
    ProjectMemberEffectiveScope? ProjectScope);
