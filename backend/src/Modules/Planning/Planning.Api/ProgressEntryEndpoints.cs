using System.Security.Claims;
using Construction.Modules;
using Construction.Planning.Contracts;
using Construction.Planning.Contracts.Dtos;
using Construction.Planning.Core.Application.Progress;
using Construction.Web.ETag;
using Construction.Web.Errors;
using Construction.Web.Idempotency;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Construction.Planning.Api;

public static class ProgressEntryEndpoints
{
    public static IEndpointRouteBuilder MapProgressEntryEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/planning/progress-entries")
            .WithTags("Planning Progress").WithMetadata(new ModuleCodeEndpointMetadata(ModuleInfo.Code));
        group.MapPost("", async (HttpContext context, IProgressEntryService service, CreateProgressEntryInput input, CancellationToken ct) =>
        {
            if (!TryActor(context.User, out var actor)) return Results.Forbid();
            var result = await service.CreateAsync(actor, input, ct).ConfigureAwait(false);
            return result.IsSuccess ? Created(context, result.Value) : Error(result.Error);
        }).RequireAuthorization(PlanningPermissions.ProgressCreate).WithMetadata(IdempotencyMetadata.Required).WithName("CreateProgressEntry");
        group.MapGet("/{id:guid}", async (HttpContext context, IProgressEntryService service, Guid id, CancellationToken ct) =>
        {
            var result = await service.GetAsync(id, ct).ConfigureAwait(false);
            return result.IsSuccess ? Ok(context, result.Value) : Error(result.Error);
        }).RequireAuthorization(PlanningPermissions.ProgressView).WithName("GetProgressEntry");
        group.MapGet("", async (IProgressEntryService service, Guid projectId, CancellationToken ct) =>
        {
            var result = await service.ListAsync(projectId, false, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : Error(result.Error);
        }).RequireAuthorization(PlanningPermissions.ProgressView).WithName("ListProgressEntries");
        group.MapGet("/verification-queue", async (IProgressEntryService service, Guid projectId, CancellationToken ct) =>
        {
            var result = await service.ListAsync(projectId, true, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : Error(result.Error);
        }).RequireAuthorization(PlanningPermissions.ProgressVerify).WithName("ProgressVerificationQueue");
        group.MapPost("/bulk-verify", async (HttpContext context, IProgressEntryService service,
            BulkVerifyProgressInput input, CancellationToken ct) =>
        {
            if (!TryActor(context.User, out var actor)) return Results.Forbid();
            var result = await service.BulkVerifyAsync(actor, input.Ids, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : Error(result.Error);
        }).RequireAuthorization(PlanningPermissions.ProgressVerify).WithName("BulkVerifyProgressEntries");
        group.MapPost("/{id:guid}/correct", async (HttpContext context, IProgressEntryService service,
            IIfMatchAccessor ifMatch, Guid id, CorrectProgressEntryInput input, CancellationToken ct) =>
        {
            if (!TryActor(context.User, out var actor)) return Results.Forbid();
            if (!PlanningApiIfMatch.TryRead(ifMatch, true, out var version, out var error)) return error!;
            var result = await service.CorrectAsync(actor, id, version, input, ct).ConfigureAwait(false);
            return result.IsSuccess ? Created(context, result.Value) : Error(result.Error);
        }).RequireAuthorization(PlanningPermissions.ProgressCreate).WithIfMatchRequired().WithName("CorrectProgressEntry");
        group.MapPost("/{id:guid}/verify", async (HttpContext context, IProgressEntryService service,
            IIfMatchAccessor ifMatch, Guid id, VerifyProgressEntryInput input, CancellationToken ct) =>
        {
            if (!TryActor(context.User, out var actor)) return Results.Forbid();
            if (!PlanningApiIfMatch.TryRead(ifMatch, true, out var version, out var error)) return error!;
            var result = await service.VerifyAsync(actor, id, version, input, ct).ConfigureAwait(false);
            return result.IsSuccess ? Ok(context, result.Value) : Error(result.Error);
        }).RequireAuthorization(PlanningPermissions.ProgressVerify).WithIfMatchRequired().WithName("VerifyProgressEntry");
        group.MapPost("/{id:guid}/reject", async (HttpContext context, IProgressEntryService service,
            IIfMatchAccessor ifMatch, Guid id, RejectProgressEntryInput input, CancellationToken ct) =>
        {
            if (!TryActor(context.User, out var actor)) return Results.Forbid();
            if (!PlanningApiIfMatch.TryRead(ifMatch, true, out var version, out var error)) return error!;
            var result = await service.RejectAsync(actor, id, version, input.Reason, ct).ConfigureAwait(false);
            return result.IsSuccess ? Ok(context, result.Value) : Error(result.Error);
        }).RequireAuthorization(PlanningPermissions.ProgressVerify).WithIfMatchRequired().WithName("RejectProgressEntry");
        return app;
    }
    private static IResult Created(HttpContext context, ProgressEntryDto value)
    {
        context.Response.Headers.ETag = ETagHelper.ToETag(value.RowVersion);
        return Results.Created($"/api/v1/planning/progress-entries/{value.Id}", value);
    }
    private static IResult Ok(HttpContext context, ProgressEntryDto value)
    {
        context.Response.Headers.ETag = ETagHelper.ToETag(value.RowVersion);
        return Results.Ok(value);
    }
    private static IResult Error(Construction.Kernel.Error error)
    {
        var (status, problem) = error.ToProblemDetails();
        return Results.Json(problem, statusCode: status, contentType: "application/problem+json");
    }
    private static bool TryActor(ClaimsPrincipal user, out Guid id) =>
        Guid.TryParse((user.FindFirst(ClaimTypes.NameIdentifier) ?? user.FindFirst("sub"))?.Value, out id) && id != Guid.Empty;
}
