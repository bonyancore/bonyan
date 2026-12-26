using System.Security.Claims;
using Construction.Kernel.Tenancy;
using Construction.Modules;
using Construction.Platform.Contracts;
using Construction.Platform.Core.Application.Approvals;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Construction.Platform.Api;

/// <summary>PLT-208 one-step approval endpoints (spec 01 §7.6).</summary>
public static class ApprovalEndpoints
{
    public const string ViewAllPermission = "platform.approval.view_all";
    public const string PolicyViewPermission = "platform.approval_policy.view";
    public const string PolicyManagePermission = "platform.approval_policy.manage";
    public const string DecidePermission = "platform.approval.decide";
    public const string DelegatePermission = "platform.approval.delegate";
    public const string ReassignPermission = "platform.approval.reassign";
    public const string CancelAnyPermission = "platform.approval.cancel_any";
    public const string ViewPermission = ViewAllPermission;
    public const string ManagePermission = PolicyManagePermission;

    public static IServiceCollection AddApprovalPolicies(this IServiceCollection services)
    {
        // PLT-107: All platform.* authorization policies resolve dynamically through
        // PlatformAuthorizationPolicyProvider (DB-backed PermissionRequirement for official codes,
        // fail-closed Deny Policy for unsupported codes).
        services.AddAuthorization();

        return services;
    }

    public static IEndpointRouteBuilder MapApprovalEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/platform/approvals")
            .WithTags("Platform Approvals")
            .WithMetadata(new ModuleCodeEndpointMetadata("platform"));

        group.MapGet("/instances/{id:guid}", async (
                HttpContext httpContext,
                IApprovalService approvals,
                ITenantSetter tenantSetter,
                Guid id,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var tenantId, out _))
                {
                    return Results.Forbid();
                }

                using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
                var instance = await approvals.GetAsync(id, cancellationToken);
                return instance is null
                    ? PlatformApiResults.FromError(Construction.Kernel.Error.NotFound(
                        PlatformErrorCodes.ApprovalNotFound,
                        PlatformErrorCodes.English(PlatformErrorCodes.ApprovalNotFound)))
                    : Results.Ok(instance);
            })
            .RequireAuthorization(ViewAllPermission)
            .WithMetadata(new Construction.Web.Idempotency.IdempotencyMetadata(
                Construction.Web.Idempotency.IdempotencyMode.Disabled))
            .WithName("GetApprovalInstance")
            .WithSummary("Read an approval instance and its active step")
            .WithDescription("Requires platform.approval.view_all.");

        group.MapGet("/instances/{id:guid}/decisions", async (
                HttpContext httpContext,
                IApprovalService approvals,
                ITenantSetter tenantSetter,
                Guid id,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var tenantId, out _))
                {
                    return Results.Forbid();
                }

                using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
                var instance = await approvals.GetAsync(id, cancellationToken);
                if (instance is null)
                {
                    return Results.NotFound();
                }

                var items = await approvals.ListDecisionsAsync(id, cancellationToken);
                return Results.Ok(items);
            })
            .RequireAuthorization(ViewAllPermission)
            .WithMetadata(new Construction.Web.Idempotency.IdempotencyMetadata(
                Construction.Web.Idempotency.IdempotencyMode.Disabled))
            .WithName("ListApprovalDecisions")
            .Produces<IReadOnlyList<ApprovalDecisionDto>>()
            .WithSummary("List recorded decisions for an approval instance")
            .WithDescription("Requires platform.approval.view_all.");

        group.MapGet("/inbox", async (
                HttpContext httpContext,
                IPendingApprovalQuery pendingApprovals,
                ITenantSetter tenantSetter,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var tenantId, out var actorId))
                {
                    return Results.Forbid();
                }

                using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
                var items = await pendingApprovals.ListAsync(cancellationToken).ConfigureAwait(false);
                var visible = items
                    .Where(item => item.ApproverIds.Contains(actorId))
                    .OrderBy(item => item.RequestedAt)
                    .ToArray();
                return Results.Ok(visible);
            })
            .RequireAuthorization(DecidePermission)
            .WithMetadata(new Construction.Web.Idempotency.IdempotencyMetadata(
                Construction.Web.Idempotency.IdempotencyMode.Disabled))
            .WithName("ListApprovalInbox")
            .WithSummary("List pending approval instances assigned to the current user")
            .WithDescription("Requires platform.approval.decide.");

        MapDecision(group, "approve", approve: true);
        MapDecision(group, "reject", approve: false);

        group.MapPost("/instances/{id:guid}/return", async (
                HttpContext httpContext,
                IApprovalService approvals,
                ITenantSetter tenantSetter,
                Guid id,
                ApprovalActionReasonRequest request,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var tenantId, out var actorId))
                {
                    return Results.Forbid();
                }

                if (!TryGetVersion(httpContext, out var version, out var failure))
                {
                    return failure!;
                }

                using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
                var result = await approvals.ReturnAsync(id, request.Reason, version, actorId, cancellationToken);
                return result.IsSuccess ? Results.Ok(result.Value) : PlatformApiResults.FromError(result.Error);
            })
            .RequireAuthorization(DecidePermission)
            .WithName("ReturnApprovalStep")
            .WithSummary("Return the active approval step for rework (requires If-Match)")
            .WithDescription("Requires a reason and platform.approval.decide.");

        group.MapPost("/instances/{id:guid}/reassign", async (
                HttpContext httpContext,
                IApprovalService approvals,
                ITenantSetter tenantSetter,
                Guid id,
                ApprovalReassignRequest request,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var tenantId, out var actorId))
                {
                    return Results.Forbid();
                }

                if (!TryGetVersion(httpContext, out var version, out var failure))
                {
                    return failure!;
                }

                using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
                var result = await approvals.ReassignAsync(
                    id, request.ApproverId, request.Reason, version, actorId, cancellationToken);
                return result.IsSuccess ? Results.Ok(result.Value) : PlatformApiResults.FromError(result.Error);
            })
            .RequireAuthorization(ReassignPermission)
            .WithName("ReassignApprovalStep")
            .WithSummary("Reassign the active approval step to another eligible actor (requires If-Match)")
            .WithDescription("Requires a reason and platform.approval.reassign.");

        group.MapPost("/instances/{id:guid}/cancel", async (
                HttpContext httpContext,
                IApprovalService approvals,
                ITenantSetter tenantSetter,
                Guid id,
                ApprovalActionReasonRequest request,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var tenantId, out var actorId))
                {
                    return Results.Forbid();
                }

                if (!TryGetVersion(httpContext, out var version, out var failure))
                {
                    return failure!;
                }

                using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
                var result = await approvals.CancelAsync(id, request.Reason, version, actorId, cancellationToken);
                return result.IsSuccess ? Results.Ok(result.Value) : PlatformApiResults.FromError(result.Error);
            })
            .RequireAuthorization(CancelAnyPermission)
            .WithName("CancelApprovalInstance")
            .WithSummary("Cancel an open approval instance with a reason (requires If-Match)")
            .WithDescription("Requires a reason and platform.approval.cancel_any.");

        group.MapGet("/delegations", async (
                HttpContext httpContext,
                IApprovalService approvals,
                ITenantSetter tenantSetter,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var tenantId, out var actorId))
                {
                    return Results.Forbid();
                }

                using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
                var items = await approvals.ListDelegationsAsync(actorId, cancellationToken);
                return Results.Ok(new { items });
            })
            .RequireAuthorization(DecidePermission)
            .WithMetadata(new Construction.Web.Idempotency.IdempotencyMetadata(
                Construction.Web.Idempotency.IdempotencyMode.Disabled))
            .WithName("ListApprovalDelegations")
            .WithSummary("List approval delegations involving the current user")
            .WithDescription("Requires platform.approval.decide.");

        group.MapPost("/delegations", async (
                HttpContext httpContext,
                IApprovalService approvals,
                ITenantSetter tenantSetter,
                CreateApprovalDelegationRequest request,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var tenantId, out var actorId))
                {
                    return Results.Forbid();
                }

                using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
                var result = await approvals.CreateDelegationAsync(actorId, request, cancellationToken);
                return result.IsSuccess
                    ? Results.Created($"/api/v1/platform/approvals/delegations/{result.Value.Id}", result.Value)
                    : PlatformApiResults.FromError(result.Error);
            })
            .RequireAuthorization(DelegatePermission)
            .WithName("CreateApprovalDelegation")
            .WithSummary("Delegate approval authority for an effective date window and optional scope")
            .WithDescription("Requires platform.approval.delegate. The delegator is taken from the token.");

        group.MapPost("/delegations/{id:guid}/revoke", async (
                HttpContext httpContext,
                IApprovalService approvals,
                ITenantSetter tenantSetter,
                Guid id,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var tenantId, out var actorId))
                {
                    return Results.Forbid();
                }

                using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
                var result = await approvals.RevokeDelegationAsync(id, actorId, cancellationToken);
                return result.IsSuccess ? Results.Ok(result.Value) : PlatformApiResults.FromError(result.Error);
            })
            .RequireAuthorization(DelegatePermission)
            .WithName("RevokeApprovalDelegation")
            .WithSummary("Revoke an approval delegation created by the current user")
            .WithDescription("Requires platform.approval.delegate.");

        group.MapPost("/policies/simulate", async (
                HttpContext httpContext,
                IApprovalService approvals,
                ITenantSetter tenantSetter,
                ApprovalSimulationRequest request,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var tenantId, out _))
                {
                    return Results.Forbid();
                }

                using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
                return Results.Ok(await approvals.SimulateAsync(request, cancellationToken));
            })
            .RequireAuthorization(PolicyViewPermission)
            .WithName("SimulateApprovalPolicy")
            .WithSummary("Dry-run policy and approver selection (no writes)")
            .WithDescription("Requires platform.approval_policy.view. Writes nothing and emits no event.");

        group.MapGet("/policies", async (
                HttpContext httpContext,
                IApprovalService approvals,
                ITenantSetter tenantSetter,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var tenantId, out _))
                {
                    return Results.Forbid();
                }

                using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
                return Results.Ok(new { items = await approvals.ListPoliciesAsync(cancellationToken) });
            })
            .RequireAuthorization(PolicyViewPermission)
            .WithMetadata(new Construction.Web.Idempotency.IdempotencyMetadata(
                Construction.Web.Idempotency.IdempotencyMode.Disabled))
            .WithName("ListApprovalPolicies")
            .WithSummary("List tenant approval policies")
            .WithDescription("Requires platform.approval_policy.view.");

        group.MapPost("/policies", async (
                HttpContext httpContext,
                IApprovalService approvals,
                ITenantSetter tenantSetter,
                CreateApprovalPolicyRequest request,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var tenantId, out _))
                {
                    return Results.Forbid();
                }

                using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
                var result = await approvals.CreatePolicyAsync(request, cancellationToken);
                return result.IsSuccess
                    ? Results.Created($"/api/v1/platform/approvals/policies/{result.Value.Id}", result.Value)
                    : PlatformApiResults.FromError(result.Error);
            })
            .RequireAuthorization(PolicyManagePermission)
            .WithName("CreateApprovalPolicy")
            .WithSummary("Create an approval policy with ordered multi-step rules")
            .WithDescription("Steps support any, all and n_of rule modes; limit_amount activates additional steps at higher amounts. Overlapping policies with equal specificity and priority are rejected. Requires platform.approval_policy.manage.");

        return endpoints;
    }

    private static void MapDecision(RouteGroupBuilder group, string action, bool approve)
    {
        group.MapPost($"/instances/{{id:guid}}/{action}", async (
                HttpContext httpContext,
                IApprovalService approvals,
                ITenantSetter tenantSetter,
                Guid id,
                ApprovalDecisionRequest request,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var tenantId, out var actorId))
                {
                    return Results.Forbid();
                }

                var ifMatch = httpContext.Request.Headers.IfMatch.ToString();
                if (string.IsNullOrWhiteSpace(ifMatch))
                {
                    return PlatformApiResults.FromError(new Construction.Kernel.Error(
                        PlatformErrorCodes.PreconditionRequired,
                        PlatformErrorCodes.English(PlatformErrorCodes.PreconditionRequired),
                        Construction.Kernel.ErrorType.PreconditionRequired));
                }

                if (!TryParseVersion(ifMatch, out var version))
                {
                    return PlatformApiResults.FromError(new Construction.Kernel.Error(
                        PlatformErrorCodes.PreconditionFailed,
                        "The If-Match header must carry the instance row version.",
                        Construction.Kernel.ErrorType.PreconditionFailed));
                }

                using var scope = tenantSetter.BeginScope(new TenantId(tenantId));
                var result = await approvals.DecideAsync(
                    id, approve, request.Comment, version, actorId, cancellationToken);

                return result.IsSuccess
                    ? Results.Ok(result.Value)
                    : PlatformApiResults.FromError(result.Error);
            })
            .RequireAuthorization(DecidePermission)
            .WithName(approve ? "ApproveApprovalStep" : "RejectApprovalStep")
            .WithSummary(approve
                ? "Approve the active step (requires If-Match)"
                : "Reject the active step with a reason (requires If-Match)")
            .WithDescription(
                "Segregation of duties is enforced server-side; the actor is never taken from the body. Requires platform.approval.decide.");
    }

    private static bool TryGetVersion(HttpContext httpContext, out int version, out IResult? failure)
    {
        version = 0;
        failure = null;
        var ifMatch = httpContext.Request.Headers.IfMatch.ToString();
        if (string.IsNullOrWhiteSpace(ifMatch))
        {
            failure = PlatformApiResults.FromError(new Construction.Kernel.Error(
                PlatformErrorCodes.PreconditionRequired,
                PlatformErrorCodes.English(PlatformErrorCodes.PreconditionRequired),
                Construction.Kernel.ErrorType.PreconditionRequired));
            return false;
        }

        if (!TryParseVersion(ifMatch, out version))
        {
            failure = PlatformApiResults.FromError(new Construction.Kernel.Error(
                PlatformErrorCodes.PreconditionFailed,
                "The If-Match header must carry the instance row version.",
                Construction.Kernel.ErrorType.PreconditionFailed));
            return false;
        }

        return true;
    }

    private static bool TryParseVersion(string ifMatch, out int version)
    {
        var trimmed = ifMatch.Trim();
        if (trimmed.Length >= 2 && trimmed[0] == '"' && trimmed[^1] == '"')
        {
            trimmed = trimmed[1..^1];
        }

        return int.TryParse(
            trimmed,
            System.Globalization.NumberStyles.Integer,
            System.Globalization.CultureInfo.InvariantCulture,
            out version) && version > 0;
    }

    private static bool TryGetActor(ClaimsPrincipal principal, out Guid tenantId, out Guid actorId)
    {
        tenantId = Guid.Empty;
        actorId = Guid.Empty;
        var tenant = principal.FindFirst("tid");
        var actor = principal.FindFirst(ClaimTypes.NameIdentifier) ?? principal.FindFirst("sub");
        return Guid.TryParse(tenant?.Value, out tenantId) && tenantId != Guid.Empty
            && Guid.TryParse(actor?.Value, out actorId) && actorId != Guid.Empty;
    }
}
