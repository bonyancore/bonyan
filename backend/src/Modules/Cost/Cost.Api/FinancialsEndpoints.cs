using Construction.Cost.Contracts;
using Construction.Cost.Contracts.Queries;
using Construction.Kernel;
using Construction.Modules;
using Construction.Platform.Contracts.Identity;
using Construction.Web.Errors;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Construction.Cost.Api;

public static class FinancialsEndpoints
{
    public static IEndpointRouteBuilder MapFinancialsEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/cost/financials")
            .WithTags("Cost Financials")
            .WithMetadata(new ModuleCodeEndpointMetadata("cost"));

        group.MapGet("/work-packages", (
                IProjectContext projects,
                ICostFinancialsQuery query,
                Guid projectId,
                DateOnly? asOf,
                CancellationToken cancellationToken) =>
                GetAsync(projects, query, projectId, asOf, byCostCode: false, cancellationToken))
            .RequireAuthorization(CostPermissions.LedgerView)
            .WithName("GetWorkPackageFinancials")
            .WithSummary("Read budget, ledger measures, earned value, and source records per work package");

        group.MapGet("/cost-codes", (
                IProjectContext projects,
                ICostFinancialsQuery query,
                Guid projectId,
                DateOnly? asOf,
                CancellationToken cancellationToken) =>
                GetAsync(projects, query, projectId, asOf, byCostCode: true, cancellationToken))
            .RequireAuthorization(CostPermissions.LedgerView)
            .WithName("GetCostCodeFinancials")
            .WithSummary("Read budget, ledger measures, and source records per cost code");

        return endpoints;
    }

    private static async Task<IResult> GetAsync(
        IProjectContext projects,
        ICostFinancialsQuery query,
        Guid projectId,
        DateOnly? asOf,
        bool byCostCode,
        CancellationToken cancellationToken)
    {
        if (projectId == Guid.Empty)
        {
            return FromError(Error.Validation(
                CostErrorCodes.LedgerProjectRequired, "cost.error.ledger_project_required"));
        }

        var denied = await CostProjectAccess.EnsureProjectAsync(
            projects, projectId, isWrite: false, CostPermissions.LedgerView, cancellationToken)
            .ConfigureAwait(false);
        if (denied is not null)
        {
            return denied;
        }

        var view = await query.GetAsync(projectId, asOf, byCostCode, cancellationToken)
            .ConfigureAwait(false);
        return Results.Ok(view);
    }

    private static IResult FromError(Error error)
    {
        var (statusCode, problem) = error.ToProblemDetails();
        return Results.Json(problem, statusCode: statusCode, contentType: "application/problem+json");
    }
}
