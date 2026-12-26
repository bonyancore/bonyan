using System.Security.Claims;
using Construction.Cost.Contracts;
using Construction.Cost.Contracts.EarnedValue;
using Construction.Cost.Core.Application;
using Construction.Cost.Core.Application.EarnedValue;
using Construction.Kernel;
using Construction.Modules;
using Construction.Platform.Contracts.Identity;
using Construction.Platform.Core.Application.Identity;
using Construction.Web.Errors;
using Construction.Web.Idempotency;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Construction.Cost.Api;

/// <summary>
/// CST-204 read surface. PV, SV and SPI come back null with <c>missingInputs: ["schedule_baseline"]</c>
/// until Planning publishes a versioned current baseline; the endpoint does not substitute a frozen
/// schedule or a test fixture. Amounts are omitted unless the caller holds
/// <c>cost.budget.view_amounts</c>.
/// </summary>
public static class EarnedValueEndpoints
{
    public static IEndpointRouteBuilder MapEarnedValueEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/cost/earned-value")
            .WithTags("Cost Earned Value")
            .WithMetadata(new ModuleCodeEndpointMetadata(ModuleInfo.Code));

        group.MapGet("", async (
                HttpContext httpContext,
                IProjectContext projects,
                IEarnedValueService service,
                IAuthorizationContext authorization,
                IClock clock,
                Guid projectId,
                DateOnly? statusDate,
                Guid? workPackageId,
                CancellationToken cancellationToken) =>
            {
                var denied = await CostProjectAccess.EnsureProjectAsync(
                    projects, projectId, isWrite: false, CostPermissions.BudgetView, cancellationToken)
                    .ConfigureAwait(false);
                if (denied is not null)
                {
                    return denied;
                }

                var includeAmounts = await CanViewAmountsAsync(httpContext, authorization, cancellationToken)
                    .ConfigureAwait(false);

                var query = new EarnedValueQuery(
                    projectId,
                    statusDate ?? DateOnly.FromDateTime(clock.UtcNow.UtcDateTime),
                    workPackageId);

                var result = await service.GetAsync(query, includeAmounts, cancellationToken)
                    .ConfigureAwait(false);

                return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
            })
            .RequireAuthorization(CostPermissions.BudgetView)
            .WithName("GetEarnedValue")
            .WithSummary("Read PV, EV, AC, CV, SV, CPI and SPI for a status date")
            .WithDescription(
                "Calculates from the current approved budget (BAC), the accrued ledger (AC) and verified " +
                "Planning progress. PV, SV and SPI are null while no schedule baseline is published. " +
                "Requires cost.budget.view; amounts also need cost.budget.view_amounts.");

        group.MapGet("/s-curve", async (
                HttpContext httpContext,
                IProjectContext projects,
                IEarnedValueService service,
                IAuthorizationContext authorization,
                IClock clock,
                Guid projectId,
                DateOnly? from,
                DateOnly? to,
                Guid? workPackageId,
                CancellationToken cancellationToken) =>
            {
                var denied = await CostProjectAccess.EnsureProjectAsync(
                    projects, projectId, isWrite: false, CostPermissions.BudgetView, cancellationToken)
                    .ConfigureAwait(false);
                if (denied is not null)
                {
                    return denied;
                }

                var includeAmounts = await CanViewAmountsAsync(httpContext, authorization, cancellationToken)
                    .ConfigureAwait(false);

                var start = from ?? new DateOnly(clock.UtcNow.Year, 1, 1);
                var end = to ?? DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);

                var result = await service.GetCurveAsync(
                    new EarnedValueQuery(projectId, start, workPackageId), end, includeAmounts,
                    cancellationToken).ConfigureAwait(false);

                return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
            })
            .RequireAuthorization(CostPermissions.BudgetView)
            .WithName("GetEarnedValueSCurve")
            .WithSummary("Read the earned-value S-curve between two dates")
            .WithDescription(
                "One point per month end plus the end date, at most 60 points. Requires cost.budget.view; " +
                "amounts also need cost.budget.view_amounts.");

        group.MapPost("/snapshots", async (
                HttpContext httpContext,
                IProjectContext projects,
                IEarnedValueService service,
                EarnedValueQuery request,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var denied = await CostProjectAccess.EnsureProjectAsync(
                    projects, request.ProjectId, isWrite: true, CostPermissions.BudgetView, cancellationToken)
                    .ConfigureAwait(false);
                if (denied is not null)
                {
                    return denied;
                }

                var result = await service.CreateSnapshotAsync(request, actorId, cancellationToken)
                    .ConfigureAwait(false);

                return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
            })
            .RequireAuthorization(CostPermissions.BudgetView)
            .WithMetadata(IdempotencyMetadata.Required)
            .WithName("CreateEarnedValueSnapshot")
            .WithSummary("Store the calculation inputs and results for a status date")
            .WithDescription(
                "BR-CST-36: keeps the budget version, baseline, progress identity, percentages, accrued " +
                "cost, every result and formulaVersion so a past figure can be rebuilt. A second call for " +
                "the same project, work package, date and formula returns the stored row.");

        group.MapGet("/snapshots/{id:guid}", async (
                HttpContext httpContext,
                IProjectContext projects,
                ICostProjectScopeReader scopeReader,
                IEarnedValueService service,
                IAuthorizationContext authorization,
                Guid id,
                CancellationToken cancellationToken) =>
            {
                var denied = await CostProjectAccess.EnsureResourceAsync(
                    projects, ct => scopeReader.GetEarnedValueSnapshotProjectIdAsync(id, ct),
                    isWrite: false, CostPermissions.BudgetView, cancellationToken)
                    .ConfigureAwait(false);
                if (denied is not null)
                {
                    return denied;
                }

                var includeAmounts = await CanViewAmountsAsync(httpContext, authorization, cancellationToken)
                    .ConfigureAwait(false);

                var result = await service.GetSnapshotAsync(id, includeAmounts, cancellationToken)
                    .ConfigureAwait(false);

                return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
            })
            .RequireAuthorization(CostPermissions.BudgetView)
            .WithName("GetEarnedValueSnapshot")
            .WithSummary("Read one stored earned-value calculation")
            .WithDescription(
                "Returns the stored inputs and results. A foreign tenant's id and an unknown id both " +
                "return 404. Requires cost.budget.view.");

        group.MapGet("/snapshots", async (
                HttpContext httpContext,
                IProjectContext projects,
                IEarnedValueService service,
                IAuthorizationContext authorization,
                Guid projectId,
                Guid? workPackageId,
                CancellationToken cancellationToken) =>
            {
                var denied = await CostProjectAccess.EnsureProjectAsync(
                    projects, projectId, isWrite: false, CostPermissions.BudgetView, cancellationToken)
                    .ConfigureAwait(false);
                if (denied is not null)
                {
                    return denied;
                }

                var includeAmounts = await CanViewAmountsAsync(httpContext, authorization, cancellationToken)
                    .ConfigureAwait(false);

                var result = await service.ListSnapshotsAsync(
                    projectId, workPackageId, includeAmounts, cancellationToken).ConfigureAwait(false);

                return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
            })
            .RequireAuthorization(CostPermissions.BudgetView)
            .WithName("ListEarnedValueSnapshots")
            .WithSummary("List stored earned-value calculations")
            .WithDescription("Newest first, at most 200 rows. Requires cost.budget.view.");

        return endpoints;
    }

    private static IResult FromError(Error error)
    {
        var (statusCode, problem) = error.ToProblemDetails();
        return Results.Json(problem, statusCode: statusCode, contentType: "application/problem+json");
    }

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
