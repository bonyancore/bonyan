using System.Security.Claims;
using Construction.Kernel.Users;
using Microsoft.AspNetCore.Http;

namespace Construction.Api.Users;

/// <summary>
/// Claims-based HTTP <see cref="IUserContext"/> for tenant users (PLT-114 / D5).
/// Reads exclusively from <see cref="IHttpContextAccessor.HttpContext"/>.<see cref="HttpContext.User"/>;
/// never trusts client-supplied headers, query parameters, or request bodies.
/// Operator principals (<c>actor_type=operator</c> or <c>aud=operator</c> without a tenant <c>tid</c>)
/// belong to a separate identity namespace (<c>platform.operator_users</c>) and are excluded from
/// tenant-user attribution.
/// </summary>
public sealed class ClaimsPrincipalUserContext(IHttpContextAccessor httpContextAccessor) : IUserContext
{
    private const string SubjectClaimType = "sub";
    private const string ActorTypeClaimType = "actor_type";
    private const string AudienceClaimType = "aud";
    private const string TenantClaimType = "tid";
    private const string OperatorActorType = "operator";

    public bool IsAuthenticated => ResolveTenantUserId().HasValue;

    public Guid? UserId => ResolveTenantUserId();

    private Guid? ResolveTenantUserId()
    {
        var user = httpContextAccessor.HttpContext?.User;
        if (user?.Identity?.IsAuthenticated != true)
        {
            return null;
        }

        if (IsOperatorPrincipal(user))
        {
            return null;
        }

        var subjectClaims = user.FindAll(SubjectClaimType)
            .Select(c => c.Value)
            .ToList();

        var nameIdClaims = user.FindAll(ClaimTypes.NameIdentifier)
            .Select(c => c.Value)
            .ToList();

        if (subjectClaims.Count > 1)
        {
            throw new InvalidOperationException(
                "Security violation: Multiple 'sub' claims detected on authenticated principal.");
        }

        if (nameIdClaims.Count > 1)
        {
            throw new InvalidOperationException(
                "Security violation: Multiple NameIdentifier claims detected on authenticated principal.");
        }

        if (subjectClaims.Count == 1 && nameIdClaims.Count == 1
            && !string.Equals(subjectClaims[0], nameIdClaims[0], StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "Security violation: Conflicting 'sub' and NameIdentifier claims detected on authenticated principal.");
        }

        var rawUserId = subjectClaims.Count == 1
            ? subjectClaims[0]
            : nameIdClaims.Count == 1
                ? nameIdClaims[0]
                : null;

        if (string.IsNullOrWhiteSpace(rawUserId))
        {
            throw new InvalidOperationException(
                "Security violation: Authenticated principal does not contain a valid 'sub' claim.");
        }

        if (!Guid.TryParse(rawUserId, out var userId) || userId == Guid.Empty)
        {
            throw new InvalidOperationException(
                $"Security violation: Malformed or empty subject claim value: '{rawUserId}'.");
        }

        return userId;
    }

    private static bool IsOperatorPrincipal(ClaimsPrincipal user)
    {
        if (user.Claims.Any(c =>
                string.Equals(c.Type, ActorTypeClaimType, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(c.Value, OperatorActorType, StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        var hasOperatorAudience = user.Claims.Any(c =>
            string.Equals(c.Type, AudienceClaimType, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(c.Value, OperatorActorType, StringComparison.OrdinalIgnoreCase));

        var hasTenantClaim = user.Claims.Any(c =>
            string.Equals(c.Type, TenantClaimType, StringComparison.OrdinalIgnoreCase) &&
            !string.IsNullOrWhiteSpace(c.Value));

        return hasOperatorAudience && !hasTenantClaim;
    }
}

