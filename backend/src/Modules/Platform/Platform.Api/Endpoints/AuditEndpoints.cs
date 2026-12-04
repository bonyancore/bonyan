using System.Security.Claims;
using Construction.Kernel.Tenancy;
using Construction.Modules;
using Construction.Platform.Contracts;
using Construction.Platform.Contracts.Audit;
using Construction.Platform.Core.Application.Audit;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace Construction.Platform.Api.Endpoints;

/// <summary>
/// Minimal API endpoints for Platform Audit Log search, per-record history, and hash-chain verification
/// (Spec 01 §6.4 BR-PLT-33, BR-PLT-36 &amp; §7.5).
/// </summary>
public static class AuditEndpoints
{
    public const string ViewPermission = "platform.audit.view";
    public const string ViewRecordPermission = "platform.audit.view_record";
    public const string VerifyPermission = "platform.audit.verify";

    public static IEndpointRouteBuilder MapAuditEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/platform/audit")
            .WithTags("Platform Audit")
            .WithMetadata(new ModuleCodeEndpointMetadata("platform"));

        // GET /api/v1/platform/audit
        group.MapGet("", async (
            HttpContext httpContext,
            [FromServices] IAuditQueryService auditQueryService,
            [FromServices] ITenantSetter tenantSetter,
            Guid? userId,
            string? entityType,
            Guid? entityId,
            string? action,
            Guid? projectId,
            DateTimeOffset? from,
            DateTimeOffset? to,
            DateTimeOffset? cursorAt,
            Guid? cursorId,
            int? limit,
            CancellationToken ct) =>
        {
            if (!TryGetTenantAndActor(httpContext.User, out var tenantId, out _))
            {
                return Results.Forbid();
            }

            var pageLimit = limit ?? 50;
            if (pageLimit is < 1 or > 100 || cursorAt.HasValue != cursorId.HasValue)
            {
                return PlatformApiResults.FromError(Construction.Kernel.Error.Validation(
                    PlatformErrorCodes.InvalidPagination,
                    "limit must be between 1 and 100, and cursorAt and cursorId must be supplied together."));
            }

            if (from.HasValue && to.HasValue && from.Value > to.Value)
            {
                return PlatformApiResults.FromError(Construction.Kernel.Error.Validation(
                    PlatformErrorCodes.InvalidFilter,
                    "'from' must be less than or equal to 'to'."));
            }

            using var scope = tenantSetter.BeginScope(TenantId.From(tenantId));
            var page = await auditQueryService.SearchAsync(
                tenantId,
                new AuditSearchFilter(
                    UserId: userId,
                    EntityType: entityType,
                    EntityId: entityId,
                    Action: action,
                    ProjectId: projectId,
                    From: from,
                    To: to,
                    CursorAt: cursorAt,
                    CursorId: cursorId,
                    Limit: pageLimit),
                ct);

            return Results.Ok(page);
        })
        .RequireAuthorization(ViewPermission)
        .WithName("SearchAuditLog")
        .WithSummary("Search tenant audit log")
        .WithDescription("Keyset-paginated audit log search ordered by -at. Requires platform.audit.view.");

        // GET /api/v1/platform/audit/records/{entityType}/{entityId}
        group.MapGet("/records/{entityType}/{entityId:guid}", async (
            HttpContext httpContext,
            [FromServices] IAuditQueryService auditQueryService,
            [FromServices] IAuditRecordAccessEvaluator accessEvaluator,
            [FromServices] ITenantSetter tenantSetter,
            string entityType,
            Guid entityId,
            DateTimeOffset? cursorAt,
            Guid? cursorId,
            int? limit,
            CancellationToken ct) =>
        {
            if (!TryGetTenantAndActor(httpContext.User, out var tenantId, out var actorId))
            {
                return Results.Forbid();
            }

            var pageLimit = limit ?? 50;
            if (pageLimit is < 1 or > 100 || cursorAt.HasValue != cursorId.HasValue)
            {
                return PlatformApiResults.FromError(Construction.Kernel.Error.Validation(
                    PlatformErrorCodes.InvalidPagination,
                    "limit must be between 1 and 100, and cursorAt and cursorId must be supplied together."));
            }

            using var scope = tenantSetter.BeginScope(TenantId.From(tenantId));
            var canRead = await accessEvaluator.CanReadRecordAsync(tenantId, actorId, entityType, entityId, ct);
            if (!canRead)
            {
                return Results.Forbid();
            }

            var page = await auditQueryService.GetRecordHistoryAsync(
                tenantId,
                entityType,
                entityId,
                cursorAt,
                cursorId,
                pageLimit,
                ct);

            return Results.Ok(page);
        })
        .RequireAuthorization(ViewRecordPermission)
        .WithName("GetAuditRecordHistory")
        .WithSummary("Get audit history for a single record")
        .WithDescription("Requires platform.audit.view_record plus record-level read authorization (fail-closed).");

        // POST /api/v1/platform/audit/verify-chain
        group.MapPost("/verify-chain", async (
            HttpContext httpContext,
            [FromServices] IAuditQueryService auditQueryService,
            [FromServices] ITenantSetter tenantSetter,
            [FromBody] AuditVerifyChainRequest? request,
            CancellationToken ct) =>
        {
            if (!TryGetTenantAndActor(httpContext.User, out var tenantId, out _))
            {
                return Results.Forbid();
            }

            var from = request?.From;
            var to = request?.To;
            if (from.HasValue && to.HasValue && from.Value > to.Value)
            {
                return PlatformApiResults.FromError(Construction.Kernel.Error.Validation(
                    PlatformErrorCodes.InvalidFilter,
                    "'from' must be less than or equal to 'to'."));
            }

            using var scope = tenantSetter.BeginScope(TenantId.From(tenantId));
            var result = await auditQueryService.VerifyChainAsync(tenantId, from, to, ct);
            return Results.Ok(result);
        })
        .RequireAuthorization(VerifyPermission)
        .WithName("VerifyAuditChain")
        .WithSummary("Verify cryptographic hash chain integrity")
        .WithDescription("Verifies full chain from Genesis (when from/to omitted) or bounded range with boundary checks. Requires platform.audit.verify.");

        return endpoints;
    }

    private static bool TryGetTenantAndActor(ClaimsPrincipal principal, out Guid tenantId, out Guid actorId)
    {
        tenantId = Guid.Empty;
        actorId = Guid.Empty;
        var tenantClaim = principal.FindFirstValue("tid");
        var actorClaim = principal.FindFirstValue(ClaimTypes.NameIdentifier) ?? principal.FindFirstValue("sub");
        return Guid.TryParse(tenantClaim, out tenantId)
            && tenantId != Guid.Empty
            && Guid.TryParse(actorClaim, out actorId)
            && actorId != Guid.Empty;
    }
}

