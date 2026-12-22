using Construction.Kernel;
using Construction.Modules;
using Construction.Planning.Contracts;
using Construction.Web.Errors;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Construction.Planning.Api;

public static class ProgressCurveEndpoints
{
    public static IEndpointRouteBuilder MapProgressCurveEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/planning/projects/{projectId:guid}/progress-curve")
            .WithTags("Planning Progress").WithMetadata(new ModuleCodeEndpointMetadata(ModuleInfo.Code));
        group.MapGet("", async (IProgressCurveQuery query, Guid projectId, DateOnly? from, DateOnly? to,
            CancellationToken ct) =>
        {
            var toDate = to ?? DateOnly.FromDateTime(DateTime.UtcNow);
            var fromDate = from ?? toDate.AddDays(-90);
            if (fromDate > toDate)
            {
                var (status, problem) = Error.Validation("planning.progress_snapshot_invalid",
                    PlanningErrorCodes.English("planning.progress_snapshot_invalid")).ToProblemDetails();
                return Results.Json(problem, statusCode: status, contentType: "application/problem+json");
            }
            var result = await query.GetCurveAsync(projectId, fromDate, toDate, ct).ConfigureAwait(false);
            if (result.IsSuccess) return Results.Ok(result.Value);
            var (errorStatus, errorProblem) = result.Error.ToProblemDetails();
            return Results.Json(errorProblem, statusCode: errorStatus, contentType: "application/problem+json");
        }).RequireAuthorization(PlanningPermissions.ProgressView).WithName("GetProgressCurve")
        .WithSummary("Daily planned, reported and verified progress curve");
        return app;
    }
}
