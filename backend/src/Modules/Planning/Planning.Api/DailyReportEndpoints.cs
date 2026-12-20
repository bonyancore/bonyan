using System.Security.Claims;
using Construction.Modules;
using Construction.Planning.Contracts;
using Construction.Planning.Contracts.Dtos;
using Construction.Planning.Core.Application.DailyReports;
using Construction.Web.ETag;
using Construction.Web.Errors;
using Construction.Web.Idempotency;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Construction.Planning.Api;

public static class DailyReportEndpoints
{
    public static IEndpointRouteBuilder MapDailyReportEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/planning/daily-reports")
            .WithTags("Planning Daily Reports")
            .WithMetadata(new ModuleCodeEndpointMetadata(ModuleInfo.Code));

        group.MapPost("", async (HttpContext context, IDailyReportService service,
            CreateDailyReportRequest request, CancellationToken ct) =>
        {
            if (!TryActor(context.User, out var actor)) return Results.Forbid();
            var result = await service.CreateAsync(actor, request, ct).ConfigureAwait(false);
            return result.IsSuccess ? Created(context, result.Value) : Error(result.Error);
        }).RequireAuthorization(PlanningPermissions.DailyReportCreate)
            .WithMetadata(IdempotencyMetadata.Required).WithName("CreateDailyReport");

        group.MapGet("/{id:guid}", async (HttpContext context, IDailyReportService service, Guid id, CancellationToken ct) =>
        {
            var result = await service.GetAsync(id, ct).ConfigureAwait(false);
            return result.IsSuccess ? Ok(context, result.Value) : Error(result.Error);
        }).RequireAuthorization(PlanningPermissions.DailyReportView).WithName("GetDailyReport");

        group.MapGet("", async (IDailyReportService service, Guid projectId, CancellationToken ct) =>
        {
            var result = await service.ListAsync(projectId, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : Error(result.Error);
        }).RequireAuthorization(PlanningPermissions.DailyReportView).WithName("ListDailyReports");

        group.MapPatch("/{id:guid}", async (HttpContext context, IDailyReportService service,
            IIfMatchAccessor ifMatch, Guid id, EditDailyReportRequest request, CancellationToken ct) =>
        {
            if (!TryActor(context.User, out var actor)) return Results.Forbid();
            if (!PlanningApiIfMatch.TryRead(ifMatch, true, out var version, out var error)) return error!;
            var result = await service.EditAsync(actor, id, version, request, ct).ConfigureAwait(false);
            return result.IsSuccess ? Ok(context, result.Value) : Error(result.Error);
        }).RequireAuthorization(PlanningPermissions.DailyReportCreate).WithIfMatchRequired().WithName("EditDailyReport");

        group.MapPost("/{id:guid}/submit", async (HttpContext context, IDailyReportService service,
            IIfMatchAccessor ifMatch, Guid id, CancellationToken ct) =>
        {
            if (!TryActor(context.User, out var actor)) return Results.Forbid();
            if (!PlanningApiIfMatch.TryRead(ifMatch, true, out var version, out var error)) return error!;
            var result = await service.SubmitAsync(actor, id, version, ct).ConfigureAwait(false);
            return result.IsSuccess ? Ok(context, result.Value) : Error(result.Error);
        }).RequireAuthorization(PlanningPermissions.DailyReportCreate).WithIfMatchRequired().WithName("SubmitDailyReport");

        group.MapPost("/{id:guid}/review", async (HttpContext context, IDailyReportService service,
            IIfMatchAccessor ifMatch, Guid id, ReviewDailyReportRequest request, CancellationToken ct) =>
        {
            if (!TryActor(context.User, out var actor)) return Results.Forbid();
            if (!PlanningApiIfMatch.TryRead(ifMatch, true, out var version, out var error)) return error!;
            var result = await service.ReviewAsync(actor, id, version, false, request.Note, ct).ConfigureAwait(false);
            return result.IsSuccess ? Ok(context, result.Value) : Error(result.Error);
        }).RequireAuthorization(PlanningPermissions.DailyReportReview).WithIfMatchRequired().WithName("ReviewDailyReport");

        group.MapPost("/{id:guid}/return", async (HttpContext context, IDailyReportService service,
            IIfMatchAccessor ifMatch, Guid id, ReviewDailyReportRequest request, CancellationToken ct) =>
        {
            if (!TryActor(context.User, out var actor)) return Results.Forbid();
            if (!PlanningApiIfMatch.TryRead(ifMatch, true, out var version, out var error)) return error!;
            var result = await service.ReviewAsync(actor, id, version, true, request.Note, ct).ConfigureAwait(false);
            return result.IsSuccess ? Ok(context, result.Value) : Error(result.Error);
        }).RequireAuthorization(PlanningPermissions.DailyReportReview).WithIfMatchRequired().WithName("ReturnDailyReport");

        group.MapPost("/{id:guid}/reopen", async (HttpContext context, IDailyReportService service,
            IIfMatchAccessor ifMatch, Guid id, ReviewDailyReportRequest request, CancellationToken ct) =>
        {
            if (!TryActor(context.User, out var actor)) return Results.Forbid();
            if (!PlanningApiIfMatch.TryRead(ifMatch, true, out var version, out var error)) return error!;
            var result = await service.ReopenAsync(actor, id, version, request.Note, ct).ConfigureAwait(false);
            return result.IsSuccess ? Ok(context, result.Value) : Error(result.Error);
        }).RequireAuthorization(PlanningPermissions.DailyReportReview).WithIfMatchRequired().WithName("ReopenDailyReport");
        return app;
    }

    private static IResult Created(HttpContext context, DailyReportDto value)
    {
        context.Response.Headers.ETag = ETagHelper.ToETag(value.RowVersion);
        return Results.Created($"/api/v1/planning/daily-reports/{value.Id}", value);
    }
    private static IResult Ok(HttpContext context, DailyReportDto value)
    {
        context.Response.Headers.ETag = ETagHelper.ToETag(value.RowVersion);
        return Results.Ok(value);
    }
    private static IResult Error(Construction.Kernel.Error error)
    {
        var (status, problem) = error.ToProblemDetails();
        return Results.Json(problem, statusCode: status, contentType: "application/problem+json");
    }
    private static bool TryActor(ClaimsPrincipal principal, out Guid id) =>
        Guid.TryParse((principal.FindFirst(ClaimTypes.NameIdentifier) ?? principal.FindFirst("sub"))?.Value, out id) && id != Guid.Empty;
}
