using Construction.Platform.Core.Domain.Operators;
using Construction.Platform.Infrastructure.Operators;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;

namespace Construction.Platform.Infrastructure.Identity;

/// <summary>
/// Dynamic authorization policy provider for the closed "platform.*" namespace:
/// 1. Official permission code from PlatformPermissions.All -> authenticated + DB-backed PermissionRequirement.
/// 2. Closed legacy alias from PlatformPermissionAliases -> authenticated-only or DB-backed target PermissionRequirement.
/// 3. Any other / unrecognized "platform.*" policy -> fail-closed Deny Policy (401 unauthenticated, 403 authenticated, never 500).
/// 4. Non-platform policies -> delegate to DefaultAuthorizationPolicyProvider.
///
/// Explicit AuthorizationOptions policies are intentionally never consulted for "platform.*" names so
/// no explicit override can bypass DB-backed RBAC or fail-closed denial.
/// </summary>
public sealed class PlatformAuthorizationPolicyProvider : DefaultAuthorizationPolicyProvider
{
    public PlatformAuthorizationPolicyProvider(IOptions<AuthorizationOptions> options)
        : base(options)
    {
    }

    public override Task<AuthorizationPolicy?> GetPolicyAsync(string policyName)
    {
        if (policyName.StartsWith("platform.", StringComparison.OrdinalIgnoreCase))
        {
            // 1. Exact official permission code from closed catalogue (46 codes)
            if (PlatformPermissions.All.Contains(policyName))
            {
                return Task.FromResult<AuthorizationPolicy?>(
                    new AuthorizationPolicyBuilder()
                        .RequireAuthenticatedUser()
                        .AddRequirements(new PermissionRequirement(policyName))
                        .Build());
            }

            // 2. Explicitly reviewed legacy alias from closed alias map
            if (PlatformPermissionAliases.TryResolve(policyName, out var targetPermission))
            {
                if (targetPermission is null)
                {
                    return Task.FromResult<AuthorizationPolicy?>(
                        new AuthorizationPolicyBuilder()
                            .RequireAuthenticatedUser()
                            .Build());
                }

                return Task.FromResult<AuthorizationPolicy?>(
                    new AuthorizationPolicyBuilder()
                        .RequireAuthenticatedUser()
                        .AddRequirements(new PermissionRequirement(targetPermission))
                        .Build());
            }

            // 3. Fail-closed Deny Policy for any unrecognized "platform." policy string
            return Task.FromResult<AuthorizationPolicy?>(
                new AuthorizationPolicyBuilder()
                    .RequireAuthenticatedUser()
                    .RequireAssertion(_ => false)
                    .Build());
        }

        if (policyName.StartsWith("operator.", StringComparison.OrdinalIgnoreCase))
        {
            if (policyName is OperatorPermissionCatalog.TenantRead
                or OperatorPermissionCatalog.TenantCreate
                or OperatorPermissionCatalog.EntitlementGrant
                or OperatorPermissionCatalog.CatalogManage)
            {
                return Task.FromResult<AuthorizationPolicy?>(
                    new AuthorizationPolicyBuilder(OperatorJwtDefaults.Scheme)
                        .RequireAuthenticatedUser()
                        .AddRequirements(new OperatorPermissionRequirement(policyName))
                        .Build());
            }

            return Task.FromResult<AuthorizationPolicy?>(
                new AuthorizationPolicyBuilder(OperatorJwtDefaults.Scheme)
                    .RequireAuthenticatedUser()
                    .RequireAssertion(_ => false)
                    .Build());
        }

        if (ModulePermissionCatalog.All.Contains(policyName))
        {
            return Task.FromResult<AuthorizationPolicy?>(
                new AuthorizationPolicyBuilder()
                    .RequireAuthenticatedUser()
                    .AddRequirements(new PermissionRequirement(policyName))
                    .Build());
        }

        // 4. Fallback to base provider for standard non-platform policies
        return base.GetPolicyAsync(policyName);
    }
}
