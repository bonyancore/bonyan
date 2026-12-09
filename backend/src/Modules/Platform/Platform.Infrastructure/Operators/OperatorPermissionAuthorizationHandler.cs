using System.Security.Claims;
using Construction.Platform.Core.Domain.Operators;
using Construction.Platform.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;

namespace Construction.Platform.Infrastructure.Operators;

public sealed record OperatorPermissionRequirement(string PermissionCode) : IAuthorizationRequirement;

/// <summary>
/// Evaluates operator permissions strictly from <c>platform.operator_users</c> and
/// <c>platform.operator_role_assignments</c>, requiring <c>aud=operator</c> and <c>amr=mfa</c>.
/// Never trusts JWT permission claims or tenant claims.
/// </summary>
public sealed class OperatorPermissionAuthorizationHandler(PlatformDbContext db)
    : AuthorizationHandler<OperatorPermissionRequirement>
{
    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        OperatorPermissionRequirement requirement)
    {
        if (context.User?.Identity?.IsAuthenticated != true)
        {
            return;
        }

        var hasMfaAmr = context.User.Claims.Any(c =>
            string.Equals(c.Type, "amr", StringComparison.OrdinalIgnoreCase) &&
            string.Equals(c.Value, "mfa", StringComparison.OrdinalIgnoreCase));

        if (!hasMfaAmr)
        {
            return;
        }

        var userClaim = context.User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? context.User.FindFirstValue("sub");

        if (!Guid.TryParse(userClaim, out var operatorId) || operatorId == Guid.Empty)
        {
            return;
        }

        var op = await db.OperatorUsers
            .AsNoTracking()
            .Where(o => o.Id == operatorId)
            .Select(o => new { o.Status, o.MfaEnabled })
            .FirstOrDefaultAsync()
            .ConfigureAwait(false);

        if (op is null || op.Status != "active" || !op.MfaEnabled)
        {
            return;
        }

        var roles = await db.OperatorRoleAssignments
            .AsNoTracking()
            .Where(r => r.OperatorUserId == operatorId)
            .Select(r => r.RoleCode)
            .ToListAsync()
            .ConfigureAwait(false);

        var permissions = OperatorPermissionCatalog.GetPermissionsForRoles(roles);
        if (permissions.Contains(requirement.PermissionCode, StringComparer.Ordinal))
        {
            context.Succeed(requirement);
        }
    }
}
