using Construction.Modules;
using Construction.Planning.Contracts;
using Construction.Planning.Contracts.Dtos;
using Construction.Planning.Core.Application.Progress;
using Construction.Web.Errors;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Construction.Planning.Api;

public static class WorkPackageStageEndpoints
{
    public static IEndpointRouteBuilder MapWorkPackageStageEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/planning/work-packages/{workPackageId:guid}/stages")
            .WithTags("Planning Progress").WithMetadata(new ModuleCodeEndpointMetadata(ModuleInfo.Code));
        group.MapGet("", async (IWorkPackageStageService service, Guid projectId, Guid workPackageId, CancellationToken ct) =>
        {
            var result = await service.GetAsync(projectId, workPackageId, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : Error(result.Error);
        }).RequireAuthorization(PlanningPermissions.ProgressView).WithName("GetWorkPackageStages");
        group.MapPut("", async (IWorkPackageStageService service, Guid projectId, Guid workPackageId,
            ConfigureWorkPackageStagesInput input, CancellationToken ct) =>
        {
            var result = await service.ConfigureAsync(projectId, workPackageId, input, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : Error(result.Error);
        }).RequireAuthorization(PlanningPermissions.ProgressConfigManage).WithName("ConfigureWorkPackageStages");
        return app;
    }

    private static IResult Error(Construction.Kernel.Error error)
    {
        var (status, problem) = error.ToProblemDetails();
        return Results.Json(problem, statusCode: status, contentType: "application/problem+json");
    }
}
