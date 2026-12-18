using Construction.Modules;
using Construction.Reporting.Contracts;
using Construction.Reporting.Contracts.Dtos;
using Construction.Reporting.Core.Application;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace Construction.Reporting.Api;

public static class DashboardEndpoints
{
    public static IEndpointRouteBuilder MapReportingApi(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/reporting/projects/{projectId:guid}")
            .WithTags("Reporting")
            .WithMetadata(new ModuleCodeEndpointMetadata(ModuleInfo.EntitlementCode));

        group.MapGet("/dashboard", async (
                HttpContext http, IAuthorizationService authorization, IDashboardQuery query, Guid projectId, CancellationToken ct) =>
            {
                var result = await query.GetDashboardAsync(projectId, await SeesCostAsync(http, authorization), ct).ConfigureAwait(false);
                return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
            })
            .RequireAuthorization(ReportingPermissions.DashboardView)
            .Produces<ProjectDashboardDto>()
            .WithName("GetProjectDashboard")
            .WithSummary("Project summary: progress, late trades and the cost position");

        group.MapGet("/kpi-trends", async (
                HttpContext http, IAuthorizationService authorization, IDashboardQuery query,
                Guid projectId, int? weeks, CancellationToken ct) =>
            {
                var result = await query
                    .GetTrendsAsync(projectId, await SeesCostAsync(http, authorization), weeks ?? 8, ct)
                    .ConfigureAwait(false);
                return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
            })
            .RequireAuthorization(ReportingPermissions.DashboardView)
            .Produces<KpiTrendsDto>()
            .WithName("GetProjectKpiTrends")
            .WithSummary("Weekly KPI history for the dashboard sparklines");

        group.MapGet("/trade-scorecard", async (
                HttpContext http, IAuthorizationService authorization, IDashboardQuery query, Guid projectId, CancellationToken ct) =>
            {
                var result = await query.GetScorecardAsync(projectId, await SeesCostAsync(http, authorization), ct).ConfigureAwait(false);
                return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
            })
            .RequireAuthorization(ReportingPermissions.ScorecardView)
            .Produces<IReadOnlyList<TradeScorecardRowDto>>()
            .WithName("GetTradeScorecard")
            .WithSummary("One row per work package with its status");

        group.MapGet("/trade-scorecard/{workPackageId:guid}", async (
                HttpContext http, IAuthorizationService authorization, IDashboardQuery query,
                Guid projectId, Guid workPackageId, CancellationToken ct) =>
            {
                var result = await query.GetScorecardAsync(projectId, await SeesCostAsync(http, authorization), ct).ConfigureAwait(false);
                if (result.IsFailure)
                    return FromError(result.Error);
                var row = result.Value.FirstOrDefault(x => x.WorkPackageId == workPackageId);
                return row is null
                    ? FromError(Construction.Kernel.Error.NotFound(
                        "reporting.work_package_not_found",
                        "Work package scorecard row was not found."))
                    : Results.Ok(row);
            })
            .RequireAuthorization(ReportingPermissions.ScorecardView)
            .Produces<TradeScorecardRowDto>()
            .WithName("GetTradeScorecardRow")
            .WithSummary("The scorecard row of one work package");

        app.MapExceptionEndpoints();
        app.MapPortfolioEndpoints();
        return app;
    }

    internal static async Task<bool> SeesCostAsync(HttpContext http, IAuthorizationService authorization) =>
        (await authorization.AuthorizeAsync(http.User, ReportingPermissions.DashboardViewCost).ConfigureAwait(false)).Succeeded;

    internal static IResult FromError(Construction.Kernel.Error error)
    {
        var status = error.Type switch
        {
            Construction.Kernel.ErrorType.NotFound => StatusCodes.Status404NotFound,
            Construction.Kernel.ErrorType.Forbidden => StatusCodes.Status403Forbidden,
            Construction.Kernel.ErrorType.Unauthorized => StatusCodes.Status401Unauthorized,
            Construction.Kernel.ErrorType.Conflict => StatusCodes.Status409Conflict,
            Construction.Kernel.ErrorType.PreconditionFailed => StatusCodes.Status412PreconditionFailed,
            Construction.Kernel.ErrorType.PreconditionRequired => StatusCodes.Status428PreconditionRequired,
            Construction.Kernel.ErrorType.BadRequest => StatusCodes.Status400BadRequest,
            _ => StatusCodes.Status422UnprocessableEntity
        };
        var problem = new ProblemDetails { Status = status, Title = error.Code, Detail = error.Message };
        problem.Extensions["code"] = error.Code;
        problem.Extensions["messageAr"] = ReportingErrorCodes.Arabic(error.Code);
        return Results.Json(problem, statusCode: status, contentType: "application/problem+json");
    }
}
