using System.Security.Claims;
using Construction.Platform.Core.Application.Identity;
using Microsoft.AspNetCore.Authorization;

namespace Construction.Platform.Infrastructure.Identity;

/// <summary>
/// Evaluates PermissionRequirement against the database-backed IAuthorizationContext.
/// Never trusts JWT permission claims. Fails closed on missing/invalid identity claims.
/// </summary>
public sealed class PermissionAuthorizationHandler : AuthorizationHandler<PermissionRequirement>
{
    private readonly IAuthorizationContext _authorizationContext;

    public PermissionAuthorizationHandler(IAuthorizationContext authorizationContext)
    {
        _authorizationContext = authorizationContext;
    }

    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        PermissionRequirement requirement)
    {
        if (context.User?.Identity?.IsAuthenticated != true)
        {
            return;
        }

        var tenantClaim = context.User.FindFirstValue("tid");
        var userClaim = context.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? context.User.FindFirstValue("sub");

        if (!Guid.TryParse(tenantClaim, out var tenantId) || tenantId == Guid.Empty
            || !Guid.TryParse(userClaim, out var userId) || userId == Guid.Empty)
        {
            return;
        }

        var allowed = await _authorizationContext.HasPermissionAsync(
            tenantId,
            userId,
            requirement.PermissionCode);

        if (allowed)
        {
            context.Succeed(requirement);
        }
    }
}
