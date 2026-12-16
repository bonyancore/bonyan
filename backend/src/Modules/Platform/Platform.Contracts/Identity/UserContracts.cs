namespace Construction.Platform.Contracts.Identity;

/// <summary>
/// Optional project membership &amp; approval limits assigned when inviting an employee (Spec 01 §7.2, PLT-111).
/// </summary>
public sealed record InviteProjectAssignmentInput(
    Guid ProjectId,
    IReadOnlyList<string>? RoleCodes = null,
    IReadOnlyDictionary<string, ProjectMemberLimitDto>? Limits = null,
    bool? CanSeeCosts = null,
    DateOnly? EndedOn = null);

/// <summary>
/// Request payload for a tenant administrator inviting a new employee (Spec 01 §7.2: POST /users, PLT-111).
/// </summary>
public sealed record InviteUserRequest(
    string Email,
    string? FullNameAr = null,
    string? FullNameEn = null,
    string? Phone = null,
    string? JobTitle = null,
    string Locale = "ar",
    IReadOnlyList<string>? RoleCodes = null,
    IReadOnlyList<InviteProjectAssignmentInput>? Projects = null);

/// <summary>
/// Summary projection returned by <c>GET /api/v1/platform/users</c> (Spec 01 §7.2).
/// </summary>
public sealed record UserListItemDto(
    Guid Id,
    Guid TenantId,
    string Email,
    string? FullNameAr,
    string? FullNameEn,
    string? Phone,
    string? JobTitle,
    string Status,
    IReadOnlyList<string> Roles,
    DateTimeOffset? LastLoginAt,
    DateTime CreatedAt);
