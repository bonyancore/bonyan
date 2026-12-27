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

public static class BudgetEndpoints
{
    public static IEndpointRouteBuilder MapBudgetEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/cost/budgets")
            .WithTags("Cost Budgets")
            .WithMetadata(new ModuleCodeEndpointMetadata("cost"));

        group.MapGet("", async (
                HttpContext httpContext,
                IProjectContext projects,
                IBudgetService service,
                IAuthorizationContext authorization,
                Guid projectId,
                CancellationToken cancellationToken) =>
            {
                var denied = await CostProjectAccess.EnsureProjectAsync(
                    projects, projectId, isWrite: false, CostPermissions.BudgetView, cancellationToken)
                    .ConfigureAwait(false);
                if (denied is not null)
                {
                    return denied;
                }

                var includeAmounts = await CanViewAmountsAsync(
                    httpContext, authorization, cancellationToken).ConfigureAwait(false);

                var result = await service.ListAsync(projectId, includeAmounts, cancellationToken)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? Results.Ok(result.Value)
                    : FromError(result.Error);
            })
            .RequireAuthorization(CostPermissions.BudgetView)
            .WithName("ListBudgets")
            .WithSummary("List a project's budget versions")
            .WithDescription(
                "Returns every budget version of one project, newest version first. Requires cost.budget.view. " +
                "Amount fields are omitted unless the caller also holds cost.budget.view_amounts.");

        group.MapGet("/{id:guid}", async (
                HttpContext httpContext,
                IProjectContext projects,
                ICostProjectScopeReader scopeReader,
                IBudgetService service,
                IAuthorizationContext authorization,
                Guid id,
                CancellationToken cancellationToken) =>
            {
                var denied = await CostProjectAccess.EnsureResourceAsync(
                    projects, ct => scopeReader.GetBudgetProjectIdAsync(id, ct),
                    isWrite: false, CostPermissions.BudgetView, cancellationToken)
                    .ConfigureAwait(false);
                if (denied is not null)
                {
                    return denied;
                }

                var includeAmounts = await CanViewAmountsAsync(
                    httpContext, authorization, cancellationToken).ConfigureAwait(false);

                var result = await service.GetAsync(id, includeAmounts, cancellationToken)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? CostApiIfMatch.OkWithETag(
                        httpContext, result.Value, unchecked((uint)result.Value.RowVersion))
                    : FromError(result.Error);
            })
            .RequireAuthorization(CostPermissions.BudgetView)
            .WithName("GetBudget")
            .WithSummary("Get a budget version with its lines")
            .WithDescription(
                "Returns one budget version, its lines and status. Requires cost.budget.view. " +
                "Amount fields are omitted unless the caller also holds cost.budget.view_amounts.");

        group.MapPost("", async (
                HttpContext httpContext,
                IProjectContext projects,
                IBudgetService service,
                CreateBudgetRequest request,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var denied = await CostProjectAccess.EnsureProjectAsync(
                    projects, request.ProjectId, isWrite: true, CostPermissions.BudgetCreate, cancellationToken)
                    .ConfigureAwait(false);
                if (denied is not null)
                {
                    return denied;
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
                IProjectContext projects,
                ICostProjectScopeReader scopeReader,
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

                var sourceDenied = await CostProjectAccess.EnsureResourceAsync(
                    projects, ct => scopeReader.GetBudgetProjectIdAsync(id, ct),
                    isWrite: true, CostPermissions.BudgetCreate, cancellationToken)
                    .ConfigureAwait(false);
                if (sourceDenied is not null)
                {
                    return sourceDenied;
                }

                var targetDenied = await CostProjectAccess.EnsureProjectAsync(
                    projects, request.ProjectId, isWrite: true, CostPermissions.BudgetCreate, cancellationToken)
                    .ConfigureAwait(false);
                if (targetDenied is not null)
                {
                    return targetDenied;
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
                IProjectContext projects,
                ICostProjectScopeReader scopeReader,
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

                var denied = await CostProjectAccess.EnsureResourceAsync(
                    projects, ct => scopeReader.GetBudgetProjectIdAsync(id, ct),
                    isWrite: true, CostPermissions.BudgetUpdate, cancellationToken)
                    .ConfigureAwait(false);
                if (denied is not null)
                {
                    return denied;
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
                IProjectContext projects,
                ICostProjectScopeReader scopeReader,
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

                var denied = await CostProjectAccess.EnsureResourceAsync(
                    projects, ct => scopeReader.GetBudgetProjectIdAsync(id, ct),
                    isWrite: true, CostPermissions.BudgetUpdate, cancellationToken)
                    .ConfigureAwait(false);
                if (denied is not null)
                {
                    return denied;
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
                IProjectContext projects,
                ICostProjectScopeReader scopeReader,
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

                var denied = await CostProjectAccess.EnsureResourceAsync(
                    projects, ct => scopeReader.GetBudgetProjectIdAsync(id, ct),
                    isWrite: true, CostPermissions.BudgetSubmit, cancellationToken)
                    .ConfigureAwait(false);
                if (denied is not null)
                {
                    return denied;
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
                IProjectContext projects,
                ICostProjectScopeReader scopeReader,
                IBudgetService service,
                IIfMatchAccessor ifMatch,
                Guid id,
                CancellationToken cancellationToken) =>
            {
                if (!CostApiIfMatch.TryRead(ifMatch, required: true, out var expected, out var ifMatchError))
                {
                    return ifMatchError!;
                }

                var denied = await CostProjectAccess.EnsureResourceAsync(
                    projects, ct => scopeReader.GetBudgetProjectIdAsync(id, ct),
                    isWrite: true, CostPermissions.BudgetCancel, cancellationToken)
                    .ConfigureAwait(false);
                if (denied is not null)
                {
                    return denied;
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

        group.MapGet("/{id:guid}/compare/{otherId:guid}", async (
                HttpContext httpContext,
                IProjectContext projects,
                ICostProjectScopeReader scopeReader,
                IBudgetService service,
                IAuthorizationContext authorization,
                Guid id,
                Guid otherId,
                CancellationToken cancellationToken) =>
            {
                var denied = await CostProjectAccess.EnsureResourceAsync(
                    projects, ct => scopeReader.GetBudgetProjectIdAsync(id, ct),
                    isWrite: false, CostPermissions.BudgetView, cancellationToken)
                    .ConfigureAwait(false);
                if (denied is not null) return denied;

                var otherDenied = await CostProjectAccess.EnsureResourceAsync(
                    projects, ct => scopeReader.GetBudgetProjectIdAsync(otherId, ct),
                    isWrite: false, CostPermissions.BudgetView, cancellationToken)
                    .ConfigureAwait(false);
                if (otherDenied is not null) return otherDenied;

                var includeAmounts = await CanViewAmountsAsync(httpContext, authorization, cancellationToken).ConfigureAwait(false);

                var result = await service.CompareAsync(id, otherId, includeAmounts, cancellationToken)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? Results.Ok(result.Value)
                    : FromError(result.Error);
            })
            .RequireAuthorization(CostPermissions.BudgetView)
            .WithName("CompareBudgets")
            .WithSummary("Compare two budget versions")
            .WithDescription("Line-by-line comparison of two budget versions. Requires cost.budget.view.");

        return endpoints;
    }

    private static IResult FromError(Error error)
    {
        var (statusCode, problem) = error.ToProblemDetails();
        return Results.Json(problem, statusCode: statusCode, contentType: "application/problem+json");
    }

    /// <summary>
    /// True when the caller may see money on a budget. Resolved from the database-backed
    /// authorization context (never from a token claim), and it fails closed: an unauthenticated
    /// caller, a missing tenant, or an authorization lookup that throws all hide the amounts.
    /// </summary>
    private static async Task<bool> CanViewAmountsAsync(
        HttpContext httpContext,
        IAuthorizationContext authorization,
        CancellationToken cancellationToken)
    {
        if (!TryGetActor(httpContext.User, out var actorId)
            || !TryGetTenant(httpContext.User, out var tenantId))
        {
            return false;
        }

        try
        {
            return await authorization.HasPermissionAsync(
                tenantId, actorId, CostPermissions.BudgetViewAmounts, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return false;
        }
    }

    private static bool TryGetTenant(ClaimsPrincipal principal, out Guid tenantId)
    {
        var claim = principal.FindFirst("tenant_id") ?? principal.FindFirst("tenant");
        return Guid.TryParse(claim?.Value, out tenantId) && tenantId != Guid.Empty;
    }

    private static bool TryGetActor(ClaimsPrincipal principal, out Guid actorId)
    {
        var claim = principal.FindFirst(ClaimTypes.NameIdentifier) ?? principal.FindFirst("sub");
        return Guid.TryParse(claim?.Value, out actorId) && actorId != Guid.Empty;
    }
}
