using System.Security.Claims;
using Construction.Cost.Contracts;
using Construction.Cost.Core.Application;
using Construction.Cost.Core.Application.Periods;
using Construction.Kernel;
using Construction.Modules;
using Construction.Platform.Contracts.Identity;
using Construction.Web.Errors;
using Construction.Web.ETag;
using Construction.Web.Idempotency;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Construction.Cost.Api;

/// <summary>
/// Period endpoints (CST-205, spec 08 §5.4). Every mutation carries <c>If-Match</c> and a permission;
/// <c>reopen</c> has its own permission because it is the one action that lets postings land in a
/// month somebody already signed off.
/// </summary>
public static class PeriodEndpoints
{
    public static IEndpointRouteBuilder MapPeriodEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/cost/periods")
            .WithTags("Cost Periods")
            .WithMetadata(new ModuleCodeEndpointMetadata("cost"));

        group.MapGet("", async (
                IProjectContext projects,
                ICostPeriodService service,
                Guid projectId,
                int? year,
                CancellationToken cancellationToken) =>
            {
                var denied = await CostProjectAccess.EnsureProjectAsync(
                    projects, projectId, isWrite: false, CostPermissions.PeriodView, cancellationToken)
                    .ConfigureAwait(false);
                if (denied is not null)
                {
                    return denied;
                }

                var result = await service.ListAsync(projectId, year, cancellationToken)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? Results.Ok(result.Value)
                    : FromError(result.Error);
            })
            .RequireAuthorization(CostPermissions.PeriodView)
            .WithName("ListCostPeriods")
            .WithSummary("List a project's cost periods")
            .WithDescription("Returns the periods of one project, oldest first. Requires cost.period.view.");

        group.MapGet("/{id:guid}", async (
                HttpContext httpContext,
                IProjectContext projects,
                ICostProjectScopeReader scopeReader,
                ICostPeriodService service,
                Guid id,
                CancellationToken cancellationToken) =>
            {
                var denied = await CostProjectAccess.EnsureResourceAsync(
                    projects, ct => scopeReader.GetPeriodProjectIdAsync(id, ct),
                    isWrite: false, CostPermissions.PeriodView, cancellationToken)
                    .ConfigureAwait(false);
                if (denied is not null)
                {
                    return denied;
                }

                var result = await service.GetAsync(id, cancellationToken).ConfigureAwait(false);

                return result.IsSuccess
                    ? CostApiIfMatch.OkWithETag(
                        httpContext, result.Value, unchecked((uint)result.Value.RowVersion))
                    : FromError(result.Error);
            })
            .RequireAuthorization(CostPermissions.PeriodView)
            .WithName("GetCostPeriod")
            .WithSummary("Get one cost period")
            .WithDescription("Returns one period with its status and snapshot version. Requires cost.period.view.");

        group.MapPost("", async (
                HttpContext httpContext,
                IProjectContext projects,
                ICostPeriodService service,
                CreatePeriodRequest request,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var denied = await CostProjectAccess.EnsureProjectAsync(
                    projects, request.ProjectId, isWrite: true, CostPermissions.PeriodPrepare, cancellationToken)
                    .ConfigureAwait(false);
                if (denied is not null)
                {
                    return denied;
                }

                var result = await service.GetOrCreateAsync(
                    request.ProjectId, request.Year, request.Month, actorId, cancellationToken)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? CostApiIfMatch.OkWithETag(
                        httpContext, result.Value, unchecked((uint)result.Value.RowVersion))
                    : FromError(result.Error);
            })
            .RequireAuthorization(CostPermissions.PeriodPrepare)
            .WithMetadata(IdempotencyMetadata.Required)
            .WithName("GetOrCreateCostPeriod")
            .WithSummary("Get or create the period for a month")
            .WithDescription("Returns the existing period for a project month, creating it open if absent. Requires cost.period.prepare.");

        group.MapPost("/{id:guid}/prepare", async (
                HttpContext httpContext,
                IProjectContext projects,
                ICostProjectScopeReader scopeReader,
                ICostPeriodService service,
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
                    projects, ct => scopeReader.GetPeriodProjectIdAsync(id, ct),
                    isWrite: true, CostPermissions.PeriodPrepare, cancellationToken)
                    .ConfigureAwait(false);
                if (denied is not null)
                {
                    return denied;
                }

                var result = await service.PrepareAsync(id, actorId, expected, cancellationToken)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? CostApiIfMatch.OkWithETag(
                        httpContext, result.Value, unchecked((uint)result.Value.RowVersion))
                    : FromError(result.Error);
            })
            .RequireAuthorization(CostPermissions.PeriodPrepare)
            .WithMetadata(IdempotencyMetadata.Optional)
            .WithName("PrepareCostPeriod")
            .WithSummary("Record who prepared the period")
            .WithDescription("Marks the period prepared by the caller. Requires cost.period.prepare.");

        group.MapPost("/{id:guid}/close", async (
                HttpContext httpContext,
                IProjectContext projects,
                ICostProjectScopeReader scopeReader,
                ICostPeriodService service,
                IIfMatchAccessor ifMatch,
                Guid id,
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
                    projects, ct => scopeReader.GetPeriodProjectIdAsync(id, ct),
                    isWrite: true, CostPermissions.PeriodClose, cancellationToken)
                    .ConfigureAwait(false);
                if (denied is not null)
                {
                    return denied;
                }

                var result = await service.CloseAsync(id, actorId, expected, cancellationToken)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? CostApiIfMatch.OkWithETag(
                        httpContext, result.Value, unchecked((uint)result.Value.RowVersion))
                    : FromError(result.Error);
            })
            .RequireAuthorization(CostPermissions.PeriodClose)
            .WithIfMatchRequired()
            .WithMetadata(IdempotencyMetadata.Optional)
            .WithName("CloseCostPeriod")
            .WithSummary("Close a prepared period")
            .WithDescription("Closes the period and writes its snapshot. The preparer cannot close it. Requires cost.period.close and If-Match.");

        group.MapPost("/{id:guid}/reopen", async (
                HttpContext httpContext,
                IProjectContext projects,
                ICostProjectScopeReader scopeReader,
                ICostPeriodService service,
                IIfMatchAccessor ifMatch,
                Guid id,
                ReopenPeriodRequest request,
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
                    projects, ct => scopeReader.GetPeriodProjectIdAsync(id, ct),
                    isWrite: true, CostPermissions.PeriodReopen, cancellationToken)
                    .ConfigureAwait(false);
                if (denied is not null)
                {
                    return denied;
                }

                var result = await service.ReopenAsync(
                    id, actorId, request.Reason, expected, cancellationToken)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? CostApiIfMatch.OkWithETag(
                        httpContext, result.Value, unchecked((uint)result.Value.RowVersion))
                    : FromError(result.Error);
            })
            .RequireAuthorization(CostPermissions.PeriodReopen)
            .WithIfMatchRequired()
            .WithMetadata(IdempotencyMetadata.Optional)
            .WithName("ReopenCostPeriod")
            .WithSummary("Reopen a closed period with a reason")
            .WithDescription("Reopens the latest closed period of the project. A reason is mandatory. Requires cost.period.reopen and If-Match.");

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
