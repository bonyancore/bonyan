using Construction.Platform.Contracts.Audit;
using Construction.Platform.Core.Application.Identity;

namespace Construction.Platform.Infrastructure.Audit;

/// <summary>
/// Platform-module record-level read authorization checker for <c>GET /api/v1/platform/audit/records/{entityType}/{entityId}</c>.
/// Verifies that the caller holds the read permission for the requested Platform entity type.
/// </summary>
public sealed class PlatformAuditRecordAccessChecker(IAuthorizationContext authorizationContext)
    : IAuditRecordAccessChecker
{
    private static readonly Dictionary<string, string> EntityTypePermissions =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["user"] = "platform.user.view",
            ["role"] = "platform.role.view",
            ["role_permission"] = "platform.role.view",
            ["file"] = "platform.file.view",
            ["number_series"] = "platform.number_series.view",
            ["project_member"] = "platform.project_member.manage"
        };

    private readonly IAuthorizationContext _authorizationContext =
        authorizationContext ?? throw new ArgumentNullException(nameof(authorizationContext));

    public bool CanHandle(string entityType) =>
        !string.IsNullOrWhiteSpace(entityType) && EntityTypePermissions.ContainsKey(entityType.Trim());

    public async Task<bool> CanReadRecordAsync(
        Guid tenantId,
        Guid actorUserId,
        string entityType,
        Guid entityId,
        CancellationToken cancellationToken = default)
    {
        if (!EntityTypePermissions.TryGetValue(entityType.Trim(), out var requiredPermission))
        {
            return false;
        }

        var effective = await _authorizationContext
            .GetEffectiveAuthorizationAsync(tenantId, actorUserId, cancellationToken)
            .ConfigureAwait(false);

        return effective.Permissions.ContainsKey(requiredPermission);
    }
}

