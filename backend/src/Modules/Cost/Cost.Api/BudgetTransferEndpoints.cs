using System.Security.Claims;
using Construction.Cost.Contracts;
using Construction.Cost.Core.Application;
using Construction.Cost.Core.Application.Budgets;
using Construction.Kernel;
using Construction.Modules;
using Construction.Platform.Contracts.Identity;
using Construction.Platform.Core.Application.Identity;
using Construction.Web.Errors;
using Construction.Web.ETag;
using Construction.Web.Idempotency;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Construction.Cost.Api;

public static class BudgetTransferEndpoints
{
    public static IEndpointRouteBuilder MapBudgetTransferEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/cost/budgets/{budgetId:guid}/transfers")
            .WithTags("Cost Budget Transfers")
            .WithMetadata(new ModuleCodeEndpointMetadata("cost"));

        group.MapPost("", async (
                HttpContext httpContext,
                IProjectContext projects,
                ICostProjectScopeReader scopeReader,
                IBudgetTransferService service,
                IIfMatchAccessor ifMatch,
                Guid budgetId,
                CreateBudgetTransferRequest request,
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

                var denied = await CostProjectAccess.EnsureResourceAsync(
                    projects, ct => scopeReader.GetBudgetProjectIdAsync(budgetId, ct),
                    isWrite: true, CostPermissions.BudgetUpdate, cancellationToken)
                    .ConfigureAwait(false);
                if (denied is not null) return denied;

                var result = await service.CreateAsync(actorId, budgetId, request, expected, cancellationToken)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? Results.Created($"/api/v1/cost/budgets/{budgetId}/transfers/{result.Value.Id}", result.Value)
                    : FromError(result.Error);
            })
            .RequireAuthorization(CostPermissions.BudgetUpdate)
            .WithIfMatchRequired()
            .WithMetadata(IdempotencyMetadata.Required)
            .WithName("CreateBudgetTransfer")
            .WithSummary("Create a zero-sum budget transfer")
            .WithDescription("Applies a zero-sum transfer between budget lines of a draft budget. Requires cost.budget.update.");

        group.MapGet("", async (
                IProjectContext projects,
                ICostProjectScopeReader scopeReader,
                IBudgetTransferService service,
                Guid budgetId,
                CancellationToken cancellationToken) =>
            {
                var denied = await CostProjectAccess.EnsureResourceAsync(
                    projects, ct => scopeReader.GetBudgetProjectIdAsync(budgetId, ct),
                    isWrite: false, CostPermissions.BudgetView, cancellationToken)
                    .ConfigureAwait(false);
                if (denied is not null) return denied;

                var result = await service.ListAsync(budgetId, cancellationToken)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? Results.Ok(result.Value)
                    : FromError(result.Error);
            })
            .RequireAuthorization(CostPermissions.BudgetView)
            .WithName("ListBudgetTransfers")
            .WithSummary("List budget transfers for a budget")
            .WithDescription("Returns all transfers applied to a budget. Requires cost.budget.view.");

        group.MapGet("/{transferId:guid}", async (
                IProjectContext projects,
                ICostProjectScopeReader scopeReader,
                IBudgetTransferService service,
                Guid budgetId,
                Guid transferId,
                CancellationToken cancellationToken) =>
            {
                var denied = await CostProjectAccess.EnsureResourceAsync(
                    projects, ct => scopeReader.GetBudgetProjectIdAsync(budgetId, ct),
                    isWrite: false, CostPermissions.BudgetView, cancellationToken)
                    .ConfigureAwait(false);
                if (denied is not null) return denied;

                var result = await service.GetAsync(budgetId, transferId, cancellationToken)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? Results.Ok(result.Value)
                    : FromError(result.Error);
            })
            .RequireAuthorization(CostPermissions.BudgetView)
            .WithName("GetBudgetTransfer")
            .WithSummary("Get a budget transfer")
            .WithDescription("Returns one budget transfer with its line deltas. Requires cost.budget.view.");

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
