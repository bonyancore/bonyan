using System.Security.Claims;
using Construction.Kernel;
using Construction.Kernel.Identity;
using Construction.Kernel.Tenancy;
using Construction.Modules;
using Construction.Platform.Contracts.Identity;
using Construction.Platform.Core.Domain.Identity;
using Construction.Web.Idempotency;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace Construction.Platform.Api.Endpoints;

/// <summary>
/// Minimal API endpoints for Authentication & Session management (Spec 01 §7.2).
/// </summary>
public static class AuthEndpoints
{
    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/platform/auth")
            .WithTags("Platform Auth")
            .WithMetadata(new ModuleCodeEndpointMetadata("platform"));

        // POST /api/v1/platform/auth/login
        group.MapPost("/login", async (
            [FromBody] LoginRequest request,
            [FromServices] IIdentityService identityService,
            HttpContext httpContext,
            CancellationToken ct) =>
        {
            var ip = httpContext.Connection.RemoteIpAddress?.ToString();
            var userAgent = httpContext.Request.Headers.UserAgent.ToString();

            var result = await identityService.LoginAsync(request, ip, userAgent, ct);
            if (result.IsFailure)
            {
                return MapErrorToResult(result.Error);
            }

            return Results.Ok(result.Value);
        })
        .AllowAnonymous()
        .WithName("Login");

        // POST /api/v1/platform/auth/refresh
        group.MapPost("/refresh", async (
            [FromBody] RefreshTokenRequest request,
            [FromServices] IIdentityService identityService,
            HttpContext httpContext,
            CancellationToken ct) =>
        {
            var ip = httpContext.Connection.RemoteIpAddress?.ToString();
            var userAgent = httpContext.Request.Headers.UserAgent.ToString();

            var result = await identityService.RefreshTokenAsync(request.RefreshToken, ip, userAgent, ct);
            if (result.IsFailure)
            {
                return MapErrorToResult(result.Error);
            }

            return Results.Ok(result.Value);
        })
        .AllowAnonymous()
        .WithName("RefreshToken");

        // POST /api/v1/platform/auth/logout
        group.MapPost("/logout", async (
            [FromServices] IIdentityService identityService,
            ClaimsPrincipal user,
            HttpContext httpContext,
            CancellationToken ct) =>
        {
            var userIdStr = user.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? user.FindFirst("sub")?.Value;
            if (!Guid.TryParse(userIdStr, out var userGuid))
            {
                return Results.Unauthorized();
            }

            TenantId? tenantId = null;
            var tenantIdStr = user.FindFirst("tid")?.Value;
            if (Guid.TryParse(tenantIdStr, out var tenantGuid) && tenantGuid != Guid.Empty)
            {
                tenantId = TenantId.From(tenantGuid);
            }

            Guid? familyId = null;
            var sidStr = user.FindFirst("sid")?.Value;
            if (Guid.TryParse(sidStr, out var parsedFamilyId))
            {
                familyId = parsedFamilyId;
            }

            var ip = httpContext.Connection.RemoteIpAddress?.ToString();
            var userAgent = httpContext.Request.Headers.UserAgent.ToString();

            var result = await identityService.LogoutAsync(
                UserId.From(userGuid),
                tenantId,
                familyId,
                ip,
                userAgent,
                ct);
            if (result.IsFailure)
            {
                return MapErrorToResult(result.Error);
            }

            return Results.NoContent();
        })
        .RequireAuthorization()
        .WithName("Logout");

        // GET /api/v1/platform/auth/me
        group.MapGet("/me", async (
            [FromServices] IIdentityService identityService,
            ClaimsPrincipal user,
            CancellationToken ct) =>
        {
            var userIdStr = user.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? user.FindFirst("sub")?.Value;
            var tenantIdStr = user.FindFirst("tid")?.Value;

            if (!Guid.TryParse(userIdStr, out var userGuid) || !Guid.TryParse(tenantIdStr, out var tenantGuid))
            {
                return Results.Unauthorized();
            }

            var result = await identityService.GetCurrentUserProfileAsync(UserId.From(userGuid), TenantId.From(tenantGuid), ct);
            if (result.IsFailure)
            {
                return MapErrorToResult(result.Error);
            }

            return Results.Ok(result.Value);
        })
        .RequireAuthorization()
        .WithName("GetCurrentUser");

        // POST /api/v1/platform/invitations/accept (Spec 01 §7.2, PLT-111; token in JSON body to prevent URL/access-log leakage)
        endpoints.MapPost("/api/v1/platform/invitations/accept", async (
            [FromBody] AcceptInvitationRequest request,
            [FromServices] IIdentityService identityService,
            HttpContext httpContext,
            CancellationToken ct) =>
        {
            var ip = httpContext.Connection.RemoteIpAddress?.ToString();
            var userAgent = httpContext.Request.Headers.UserAgent.ToString();

            var result = await identityService.AcceptInvitationAsync(request, ip, userAgent, ct);
            if (result.IsFailure)
            {
                return MapErrorToResult(result.Error);
            }

            return Results.Ok(result.Value);
        })
        .AllowAnonymous()
        .RequireRateLimiting("platform-auth-public")
        .WithTags("Platform Auth")
        .WithMetadata(new ModuleCodeEndpointMetadata("platform"))
        .WithMetadata(new IdempotencyMetadata(IdempotencyMode.Disabled))
        .WithName("AcceptInvitation");

        return endpoints;
    }

    private static IResult MapErrorToResult(Error error)
    {
        var statusCode = error.Code switch
        {
            "platform.invalid_credentials" => StatusCodes.Status401Unauthorized,
            "platform.account_locked" => StatusCodes.Status423Locked,
            "platform.tenant_suspended" => StatusCodes.Status403Forbidden,
            "platform.token_revoked" => StatusCodes.Status401Unauthorized,
            "platform.token_expired" => StatusCodes.Status401Unauthorized,
            "platform.token_invalid" => StatusCodes.Status400BadRequest,
            "platform.password_policy" => StatusCodes.Status422UnprocessableEntity,
            "platform.user_not_found" => StatusCodes.Status404NotFound,
            _ => StatusCodes.Status400BadRequest
        };

        var problem = new ProblemDetails
        {
            Status = statusCode,
            Title = error.Code,
            Detail = error.Message,
            Type = "https://errors.constructionconnect.example/platform/" + error.Code.Replace('.', '-')
        };
        problem.Extensions["code"] = error.Code;

        return Results.Problem(problem);
    }
}
