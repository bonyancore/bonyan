namespace Construction.Platform.Contracts.Identity;

public sealed record PermissionCatalogueItemDto(
    Guid Id,
    string Code,
    string Module,
    string Resource,
    string Action,
    string NameAr,
    string NameEn,
    string Description,
    bool IsAmountLimited,
    bool IsProjectScoped,
    bool IsSensitive,
    string MinPlan,
    string Release);

public sealed record RoleSummaryDto(
    Guid Id,
    string Code,
    string NameAr,
    string NameEn,
    string? Description,
    string Kind,
    string Audience,
    bool IsAssignable,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record RolePermissionDto(
    string PermissionCode,
    string NameAr,
    string NameEn,
    string Description,
    string FieldScope,
    bool IsSensitive,
    DateTimeOffset? DeprecatedAt);

public sealed record RoleLimitDto(
    string RecordType,
    decimal MaxAmount,
    bool IsUnlimited,
    string Currency);

public sealed record RoleDetailDto(
    Guid Id,
    string Code,
    string NameAr,
    string NameEn,
    string? Description,
    string Kind,
    string Audience,
    bool IsAssignable,
    IReadOnlyList<RolePermissionDto> Permissions,
    IReadOnlyList<RoleLimitDto> Limits,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record CreateRoleRequest(
    string Code,
    string NameAr,
    string NameEn,
    string? Description = null,
    string? CloneFrom = null,
    string? Reason = null);

public sealed record UpdateRoleRequest(
    string? NameAr = null,
    string? NameEn = null,
    string? Description = null);

public sealed record RolePermissionGrantInput(
    string PermissionCode,
    string FieldScope = "all");

public sealed record SetRolePermissionsRequest(
    IReadOnlyList<RolePermissionGrantInput> Permissions,
    string? Reason = null);

public sealed record RoleLimitInput(
    string RecordType,
    decimal MaxAmount,
    string Currency,
    bool IsUnlimited = false);

public sealed record SetRoleLimitsRequest(
    IReadOnlyList<RoleLimitInput> Limits);

public sealed record UserRoleAssignmentDto(
    Guid RoleId,
    string RoleCode,
    string RoleNameAr,
    string RoleNameEn,
    string Audience,
    DateOnly? ValidFrom,
    DateOnly? ValidTo,
    DateTimeOffset AssignedAt,
    Guid? AssignedBy);

public sealed record UserRoleAssignmentInput(
    string RoleCode,
    DateOnly? ValidFrom = null,
    DateOnly? ValidTo = null);

public sealed record AssignUserRolesRequest(
    IReadOnlyList<UserRoleAssignmentInput> Roles);
