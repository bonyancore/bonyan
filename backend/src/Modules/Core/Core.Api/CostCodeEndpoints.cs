using System.Security.Claims;
using Construction.Core.Contracts;
using Construction.Core.Contracts.Dtos;
using Construction.Core.Core.Application.Ports;
using Construction.Modules;
using Construction.Web.Errors;
using Construction.Web.ETag;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Construction.Core.Api;

public static class CostCodeEndpoints
{
    public static IEndpointRouteBuilder MapCostCodeEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/core/cost-codes")
            .WithTags("Core Cost Codes")
            .WithMetadata(new ModuleCodeEndpointMetadata("core"));

        // GET /api/v1/core/cost-codes?parentId=&isActive=&category=&tradeId=&isPostable=&q=
        group.MapGet("", async (
                ICostCodeService service,
                Guid? parentId,
                bool? isActive,
                string? category,
                Guid? tradeId,
                bool? isPostable,
                string? q,
                CancellationToken cancellationToken) =>
            {
                var result = await service.ListAsync(parentId, isActive, cancellationToken)
                    .ConfigureAwait(false);
                if (result.IsFailure)
                {
                    return FromError(result.Error);
                }

                IEnumerable<CostCodeSummary> items = result.Value;
                if (!string.IsNullOrWhiteSpace(category))
                {
                    items = items.Where(c => string.Equals(c.Category, category.Trim(), StringComparison.OrdinalIgnoreCase));
                }
                if (tradeId is { } tid)
                {
                    items = items.Where(c => c.TradeId == tid);
                }
                if (isPostable is { } postable)
                {
                    items = items.Where(c => c.IsPostable == postable);
                }
                if (!string.IsNullOrWhiteSpace(q))
                {
                    var term = q.Trim();
                    items = items.Where(c =>
                        c.Code.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                        c.NameAr.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                        (c.NameEn != null && c.NameEn.Contains(term, StringComparison.OrdinalIgnoreCase)));
                }

                return Results.Ok(items.ToList());
            })
            .RequireAuthorization(CorePermissions.CostCodeView)
            .WithName("ListCostCodes")
            .WithSummary("List cost codes")
            .WithDescription("Returns cost codes ordered by level and path, optionally filtered by parent and active state. Requires core.cost_code.view.");

        // GET /api/v1/core/cost-codes/tree
        group.MapGet("/tree", async (
                ICostCodeService service,
                CancellationToken cancellationToken) =>
            {
                var result = await service.GetTreeAsync(cancellationToken).ConfigureAwait(false);
                return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.CostCodeView)
            .WithName("GetCostCodeTree")
            .WithSummary("Get the full cost code tree")
            .WithDescription("Returns every cost code in hierarchy order (level, then path). Requires core.cost_code.view.");

        // GET /api/v1/core/cost-codes/{id}
        group.MapGet("/{id:guid}", async (
                HttpContext httpContext,
                ICostCodeService service,
                Guid id,
                CancellationToken cancellationToken) =>
            {
                var result = await service.GetAsync(id, cancellationToken).ConfigureAwait(false);
                return result.IsSuccess
                    ? CoreApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion)
                    : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.CostCodeView)
            .WithName("GetCostCode")
            .WithSummary("Get a cost code")
            .WithDescription("Retrieves a single cost code by ID. Requires core.cost_code.view.");

        // POST /api/v1/core/cost-codes
        group.MapPost("", async (
                HttpContext httpContext,
                ICostCodeService service,
                CreateCostCodeRequest request,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var result = await service.CreateAsync(actorId, request, cancellationToken)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? CoreApiIfMatch.CreatedWithETag(
                        httpContext,
                        $"/api/v1/core/cost-codes/{result.Value.Id}",
                        result.Value,
                        result.Value.RowVersion)
                    : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.CostCodeManage)
            .WithName("CreateCostCode")
            .WithSummary("Create a cost code")
            .WithDescription("Creates a root or child cost code (max 6 levels). A postable code requires a category and cannot have children; the stored code is the parent's code plus the given segment. Requires core.cost_code.manage.");

        // PATCH /api/v1/core/cost-codes/{id}
        group.MapPatch("/{id:guid}", async (
                HttpContext httpContext,
                ICostCodeService service,
                IIfMatchAccessor ifMatch,
                Guid id,
                UpdateCostCodeRequest request,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                if (!CoreApiIfMatch.TryValidate(ifMatch, out var expectedRowVersion, out var ifMatchError))
                {
                    return ifMatchError!;
                }

                var result = await service.UpdateAsync(id, actorId, request, expectedRowVersion, cancellationToken)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? CoreApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion)
                    : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.CostCodeManage)
            .WithIfMatchRequired()
            .WithName("UpdateCostCode")
            .WithSummary("Update a cost code")
            .WithDescription("Updates names, sort order, category and default unit. Requires core.cost_code.manage and If-Match.");

        // POST /api/v1/core/cost-codes/{id}/deactivate
        group.MapPost("/{id:guid}/deactivate", async (
                HttpContext httpContext,
                ICostCodeService service,
                IIfMatchAccessor ifMatch,
                Guid id,
                CancellationToken cancellationToken) =>
            {
                if (!CoreApiIfMatch.TryParseOptional(ifMatch, out var expectedRowVersion, out var ifMatchError))
                {
                    return ifMatchError!;
                }

                var result = await service.DeactivateAsync(id, expectedRowVersion, cancellationToken)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? CoreApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion)
                    : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.CostCodeManage)
            .WithName("DeactivateCostCode")
            .WithSummary("Deactivate a cost code")
            .WithDescription("Retires a cost code; used codes are deactivated, never deleted. Fails while active children exist. Requires core.cost_code.manage.");

        // POST /api/v1/core/cost-codes/{id}/reactivate
        group.MapPost("/{id:guid}/reactivate", async (
                HttpContext httpContext,
                ICostCodeService service,
                IIfMatchAccessor ifMatch,
                Guid id,
                CancellationToken cancellationToken) =>
            {
                if (!CoreApiIfMatch.TryParseOptional(ifMatch, out var expectedRowVersion, out var ifMatchError))
                {
                    return ifMatchError!;
                }

                var result = await service.ReactivateAsync(id, expectedRowVersion, cancellationToken)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? CoreApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion)
                    : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.CostCodeManage)
            .WithName("ReactivateCostCode")
            .WithSummary("Reactivate a cost code")
            .WithDescription("Brings a retired cost code back into use. Requires core.cost_code.manage.");

        // GET /api/v1/core/cost-codes/{id}/usage
        group.MapGet("/{id:guid}/usage", async (
                ICostCodeService service,
                Guid id,
                CancellationToken cancellationToken) =>
            {
                var result = await service.GetUsageAsync(id, cancellationToken).ConfigureAwait(false);
                return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.CostCodeView)
            .WithName("GetCostCodeUsage")
            .WithSummary("Get where a cost code is used")
            .WithDescription("Returns the usage and open counts reported by each module. Requires core.cost_code.view.");

        // POST /api/v1/core/cost-codes/{id}/move
        group.MapPost("/{id:guid}/move", async (
                HttpContext httpContext,
                ICostCodeService service,
                IIfMatchAccessor ifMatch,
                Guid id,
                MoveCostCodeRequest request,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                if (!CoreApiIfMatch.TryValidate(ifMatch, out var expectedRowVersion, out var ifMatchError))
                {
                    return ifMatchError!;
                }

                var result = await service.MoveAsync(id, actorId, request, expectedRowVersion, cancellationToken)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? CoreApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion)
                    : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.CostCodeManage)
            .WithIfMatchRequired()
            .WithName("MoveCostCode")
            .WithSummary("Move a cost code")
            .WithDescription("Moves an unused cost code and its descendants under another parent. Requires core.cost_code.manage and If-Match.");

        return endpoints;
    }

    private static IResult FromError(Construction.Kernel.Error error)
    {
        var (statusCode, problem) = error.ToProblemDetails();
        return Results.Json(problem, statusCode: statusCode, contentType: "application/problem+json");
    }

    private static bool TryGetActor(ClaimsPrincipal principal, out Guid actorId)
    {
        var claim = principal.FindFirst(ClaimTypes.NameIdentifier) ?? principal.FindFirst("sub");
        return Guid.TryParse(claim?.Value, out actorId) && actorId != Guid.Empty;
    }
}
