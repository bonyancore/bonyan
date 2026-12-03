using System.Security.Claims;
using Construction.Cost.Contracts;
using Construction.Cost.Core.Application.Budgets;
using Construction.Kernel;
using Construction.Modules;
using Construction.Web.Errors;
using Construction.Web.ETag;
using Construction.Web.Idempotency;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Construction.Cost.Api;

public static class BudgetEndpoints
{
    public static IEndpointRouteBuilder MapBudgetEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/cost/budgets")
            .WithTags("Cost Budgets")
            .WithMetadata(new ModuleCodeEndpointMetadata("cost"));

        group.MapGet("/{id:guid}", async (
                HttpContext httpContext,
                IBudgetService service,
                Guid id,
                CancellationToken cancellationToken) =>
            {
                var result = await service.GetAsync(id, cancellationToken).ConfigureAwait(false);
                return result.IsSuccess
                    ? CostApiIfMatch.OkWithETag(
                        httpContext, result.Value, unchecked((uint)result.Value.RowVersion))
                    : FromError(result.Error);
            })
            .RequireAuthorization(CostPermissions.BudgetView)
            .WithName("GetBudget")
            .WithSummary("Get a budget version with its lines")
            .WithDescription("Returns one budget version, its lines and status. Requires cost.budget.view.");

        group.MapPost("", async (
                HttpContext httpContext,
                IBudgetService service,
                CreateBudgetRequest request,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var result = await service.CreateAsync(actorId, request, cancellationToken)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? CostApiIfMatch.CreatedWithETag(
                        httpContext,
                        $"/api/v1/cost/budgets/{result.Value.Id}",
                        result.Value,
                        unchecked((uint)result.Value.RowVersion))
                    : FromError(result.Error);
            })
            .RequireAuthorization(CostPermissions.BudgetCreate)
            .WithMetadata(IdempotencyMetadata.Required)
            .WithName("CreateBudget")
            .WithSummary("Create a budget draft")
            .WithDescription("Starts version 1 of a project budget. One draft per project is enforced by a partial unique index. Requires cost.budget.create.");

        group.MapPost("/{id:guid}/versions", async (
                HttpContext httpContext,
                IBudgetService service,
                IIfMatchAccessor ifMatch,
                Guid id,
                CreateBudgetRequest request,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                if (!CostApiIfMatch.TryRead(ifMatch, required: false, out _, out var ifMatchError))
                {
                    return ifMatchError!;
                }

                var result = await service.CreateVersionAsync(actorId, id, request, cancellationToken)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? CostApiIfMatch.CreatedWithETag(
                        httpContext,
                        $"/api/v1/cost/budgets/{result.Value.Id}",
                        result.Value,
                        unchecked((uint)result.Value.RowVersion))
                    : FromError(result.Error);
            })
            .RequireAuthorization(CostPermissions.BudgetCreate)
            .WithName("CreateBudgetVersion")
            .WithSummary("Start the next budget version")
            .WithDescription("Copies an approved version into a new draft with supersedesId and a mandatory changeReason (BR-X-03). Requires cost.budget.create.");

        group.MapPut("/{id:guid}/lines", async (
                HttpContext httpContext,
                IBudgetService service,
                IIfMatchAccessor ifMatch,
                Guid id,
                BulkBudgetLinesRequest request,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                if (!CostApiIfMatch.TryRead(ifMatch, required: true, out var expected, out var ifMatchError))
                {
                    return ifMatchError!;
                }

                var result = await service.ReplaceLinesAsync(id, actorId, expected, request, cancellationToken)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? CostApiIfMatch.OkWithETag(
                        httpContext, result.Value, unchecked((uint)result.Value.RowVersion))
                    : FromError(result.Error);
            })
            .RequireAuthorization(CostPermissions.BudgetUpdate)
            .WithIfMatchRequired()
            .WithMetadata(IdempotencyMetadata.Optional)
            .WithName("ReplaceBudgetLines")
            .WithSummary("Replace every line of a draft")
            .WithDescription("Replaces the lines atomically and recomputes the total from them. Drafts only; requires cost.budget.update and If-Match.");

        group.MapDelete("/{id:guid}/lines/{lineId:guid}", async (
                HttpContext httpContext,
                IBudgetService service,
                IIfMatchAccessor ifMatch,
                Guid id,
                Guid lineId,
                CancellationToken cancellationToken) =>
            {
                if (!CostApiIfMatch.TryRead(ifMatch, required: true, out var expected, out var ifMatchError))
                {
                    return ifMatchError!;
                }

                var result = await service.RemoveLineAsync(id, lineId, expected, cancellationToken)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? CostApiIfMatch.OkWithETag(
                        httpContext, result.Value, unchecked((uint)result.Value.RowVersion))
                    : FromError(result.Error);
            })
            .RequireAuthorization(CostPermissions.BudgetUpdate)
            .WithIfMatchRequired()
            .WithName("RemoveBudgetLine")
            .WithSummary("Remove one line from a draft")
            .WithDescription("Removes a single line and recomputes the total. Drafts only; requires cost.budget.update and If-Match.");

        group.MapPost("/{id:guid}/submit", async (
                HttpContext httpContext,
                IBudgetService service,
                IIfMatchAccessor ifMatch,
                Guid id,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                if (!CostApiIfMatch.TryRead(ifMatch, required: false, out var expected, out var ifMatchError))
                {
                    return ifMatchError!;
                }

                var result = await service.SubmitAsync(id, actorId, expected, cancellationToken)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? CostApiIfMatch.OkWithETag(
                        httpContext, result.Value, unchecked((uint)result.Value.RowVersion))
                    : FromError(result.Error);
            })
            .RequireAuthorization(CostPermissions.BudgetSubmit)
            .WithMetadata(IdempotencyMetadata.Required)
            .WithName("SubmitBudget")
            .WithSummary("Submit a budget for approval")
            .WithDescription("Allocates the BUD number and creates the approval instance in the same transaction; a rollback consumes neither. Requires cost.budget.submit.");

        group.MapPost("/{id:guid}/cancel", async (
                HttpContext httpContext,
                IBudgetService service,
                IIfMatchAccessor ifMatch,
                Guid id,
                CancellationToken cancellationToken) =>
            {
                if (!CostApiIfMatch.TryRead(ifMatch, required: true, out var expected, out var ifMatchError))
                {
                    return ifMatchError!;
                }

                var result = await service.CancelAsync(id, expected, cancellationToken)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? CostApiIfMatch.OkWithETag(
                        httpContext, result.Value, unchecked((uint)result.Value.RowVersion))
                    : FromError(result.Error);
            })
            .RequireAuthorization(CostPermissions.BudgetCancel)
            .WithIfMatchRequired()
            .WithMetadata(IdempotencyMetadata.Optional)
            .WithName("CancelBudget")
            .WithSummary("Cancel a draft or a submitted budget")
            .WithDescription("Cancels a budget that has not been decided; a decided version is terminal. Requires cost.budget.cancel and If-Match.");

        return endpoints;
    }

    private static IResult FromError(Error error)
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
