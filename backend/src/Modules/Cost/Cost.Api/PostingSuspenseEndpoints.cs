using Construction.Cost.Contracts;
using Construction.Cost.Contracts.Ledger;
using Construction.Cost.Core.Application;
using Construction.Cost.Core.Application.Ledger;
using Construction.Kernel;
using Construction.Modules;
using Construction.Platform.Contracts.Identity;
using Construction.Web.Errors;
using Construction.Web.Idempotency;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Construction.Cost.Api;

/// <summary>
/// CST-202 &amp; CST-205 posting suspense review and replay endpoints (BR-CST-26).
/// </summary>
public static class PostingSuspenseEndpoints
{
    public static IEndpointRouteBuilder MapPostingSuspenseEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/cost/posting-suspense")
            .WithTags("Cost Posting Suspense")
            .WithMetadata(new ModuleCodeEndpointMetadata("cost"));

        group.MapGet("", async (
                IProjectContext projects,
                ICostLedgerOperationsService service,
                Guid projectId,
                Guid? periodId,
                CancellationToken cancellationToken) =>
            {
                var denied = await CostProjectAccess.EnsureProjectAsync(
                    projects, projectId, isWrite: false, CostPermissions.LedgerView, cancellationToken)
                    .ConfigureAwait(false);
                if (denied is not null)
                {
                    return denied;
                }

                var result = await service.ListSuspenseAsync(projectId, periodId, cancellationToken)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? Results.Ok(result.Value)
                    : FromError(result.Error);
            })
            .RequireAuthorization(CostPermissions.LedgerView)
            .WithName("ListPostingSuspense")
            .WithSummary("List parked posting suspense entries")
            .WithDescription("Returns closed-period postings parked in cost.posting_suspense for review. Requires cost.ledger.view.");

        group.MapPost("/{id:guid}/replay", async (
                IProjectContext projects,
                ICostProjectScopeReader scopeReader,
                ICostLedgerOperationsService service,
                Guid id,
                ReplaySuspenseRequest? request,
                CancellationToken cancellationToken) =>
            {
                var denied = await CostProjectAccess.EnsureResourceAsync(
                    projects, ct => scopeReader.GetPostingSuspenseProjectIdAsync(id, ct),
                    isWrite: true, CostPermissions.PeriodPrepare, cancellationToken)
                    .ConfigureAwait(false);
                if (denied is not null)
                {
                    return denied;
                }

                if (request?.TargetPeriodId is { } targetPeriodId && targetPeriodId != Guid.Empty)
                {
                    var targetDenied = await CostProjectAccess.EnsureResourceAsync(
                        projects, ct => scopeReader.GetPeriodProjectIdAsync(targetPeriodId, ct),
                        isWrite: true, CostPermissions.PeriodPrepare, cancellationToken)
                        .ConfigureAwait(false);
                    if (targetDenied is not null)
                    {
                        return targetDenied;
                    }
                }

                var result = await service.ReplaySuspenseAsync(
                    id,
                    request ?? new ReplaySuspenseRequest(),
                    cancellationToken).ConfigureAwait(false);

                return result.IsSuccess
                    ? Results.Ok(result.Value)
                    : FromError(result.Error);
            })
            .RequireAuthorization(CostPermissions.PeriodPrepare)
            .WithMetadata(IdempotencyMetadata.Required)
            .WithName("ReplayPostingSuspense")
            .WithSummary("Replay a parked posting suspense entry")
            .WithDescription(
                "Posts a parked suspense entry either into the next open period (roll_forward) or into " +
                "its reopened original period (reopened_period) and removes it from suspense. Requires cost.period.prepare.");

        return endpoints;
    }

    private static IResult FromError(Error error)
    {
        var (statusCode, problem) = error.ToProblemDetails();
        return Results.Json(problem, statusCode: statusCode, contentType: "application/problem+json");
    }
}
