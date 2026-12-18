using System.Security.Claims;
using Construction.Modules;
using Construction.Platform.Contracts.Identity;
using Construction.Procurement.Contracts;
using Construction.Procurement.Contracts.Dtos;
using Construction.Procurement.Core.Application.Ports;
using Construction.Web.Errors;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Construction.Procurement.Api;

/// <summary>PRC-409 return-note endpoints: draft, edit, read, post and cancel.</summary>
public static class ReturnNoteEndpoints
{
    public static IEndpointRouteBuilder MapReturnNoteEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/procurement/return-notes")
            .WithTags("Procurement Return Notes")
            .WithMetadata(new ModuleCodeEndpointMetadata("procurement"));

        group.MapGet("", async (IProjectContext projects, IReturnNoteService service,
            Guid projectId, Guid? goodsReceiptId, int? page, int? pageSize, CancellationToken ct) =>
        {
            var access = await projects.EnsureAccessAsync(projectId, isWrite: false, ReturnNotePermissions.View, ct).ConfigureAwait(false);
            if (access.IsFailure) return FromError(access.Error);
            var result = await service.ListAsync(projectId, goodsReceiptId, page ?? 1, pageSize ?? 50, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
        })
        .RequireAuthorization(ReturnNotePermissions.View)
        .WithName("ListReturnNotes")
        .WithSummary("List return notes for a project or goods receipt");

        group.MapPost("", async (HttpContext context, IProjectContext projects, IReturnNoteService service,
            CreateReturnNoteRequest request, CancellationToken ct) =>
        {
            if (!TryGetActor(context.User, out var actor)) return Results.Forbid();
            var access = await projects.EnsureAccessAsync(request.ProjectId, true, ReturnNotePermissions.Create, ct).ConfigureAwait(false);
            if (access.IsFailure) return FromError(access.Error);
            var result = await service.CreateAsync(actor, request, ct).ConfigureAwait(false);
            return result.IsSuccess
                ? Results.Created($"/api/v1/procurement/return-notes/{result.Value.Id}", result.Value)
                : FromError(result.Error);
        })
        .RequireAuthorization(ReturnNotePermissions.Create)
        .WithName("CreateReturnNote")
        .WithSummary("Create a return note draft against a posted goods receipt");

        group.MapGet("/{id:guid}", async (IProjectContext projects, IReturnNoteService service, Guid id, CancellationToken ct) =>
        {
            var existing = await service.GetAsync(id, ct).ConfigureAwait(false);
            if (existing.IsFailure) return FromError(existing.Error);
            var access = await projects.EnsureAccessAsync(existing.Value.ProjectId, false, ReturnNotePermissions.View, ct).ConfigureAwait(false);
            return access.IsSuccess ? Results.Ok(existing.Value) : FromError(access.Error);
        })
        .RequireAuthorization(ReturnNotePermissions.View)
        .WithName("GetReturnNote")
        .WithSummary("Read a return note with its lines");

        group.MapPatch("/{id:guid}", async (HttpContext context, IProjectContext projects, IReturnNoteService service,
            Guid id, UpdateReturnNoteRequest request, CancellationToken ct) =>
        {
            if (!TryGetActor(context.User, out var actor)) return Results.Forbid();
            var existing = await service.GetAsync(id, ct).ConfigureAwait(false);
            if (existing.IsFailure) return FromError(existing.Error);
            var access = await projects.EnsureAccessAsync(existing.Value.ProjectId, true, ReturnNotePermissions.Edit, ct).ConfigureAwait(false);
            if (access.IsFailure) return FromError(access.Error);
            var result = await service.UpdateAsync(id, actor, request, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
        })
        .RequireAuthorization(ReturnNotePermissions.Edit)
        .WithName("UpdateReturnNote")
        .WithSummary("Replace a draft return note");

        group.MapPost("/{id:guid}/post", async (HttpContext context, IProjectContext projects, IReturnNoteService service,
            Guid id, CancellationToken ct) =>
        {
            if (!TryGetActor(context.User, out var actor)) return Results.Forbid();
            var existing = await service.GetAsync(id, ct).ConfigureAwait(false);
            if (existing.IsFailure) return FromError(existing.Error);
            var access = await projects.EnsureAccessAsync(existing.Value.ProjectId, true, ReturnNotePermissions.Post, ct).ConfigureAwait(false);
            if (access.IsFailure) return FromError(access.Error);
            var result = await service.PostAsync(id, actor, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
        })
        .RequireAuthorization(ReturnNotePermissions.Post)
        .WithName("PostReturnNote")
        .WithSummary("Post a return note and allocate its return number");

        group.MapPost("/{id:guid}/cancel", async (HttpContext context, IProjectContext projects, IReturnNoteService service,
            Guid id, CancelReturnNoteRequest request, CancellationToken ct) =>
        {
            if (!TryGetActor(context.User, out var actor)) return Results.Forbid();
            var existing = await service.GetAsync(id, ct).ConfigureAwait(false);
            if (existing.IsFailure) return FromError(existing.Error);
            var access = await projects.EnsureAccessAsync(existing.Value.ProjectId, true, ReturnNotePermissions.Cancel, ct).ConfigureAwait(false);
            if (access.IsFailure) return FromError(access.Error);
            var result = await service.CancelAsync(id, actor, request, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
        })
        .RequireAuthorization(ReturnNotePermissions.Cancel)
        .WithName("CancelReturnNote")
        .WithSummary("Cancel a return note with a reason");

        return endpoints;
    }

    private static IResult FromError(Construction.Kernel.Error error)
    {
        var (statusCode, problem) = error.ToProblemDetails();
        return Results.Json(problem, statusCode: statusCode, contentType: "application/problem+json");
    }

    private static bool TryGetActor(ClaimsPrincipal user, out Guid actorId)
    {
        var claim = user.FindFirst(ClaimTypes.NameIdentifier) ?? user.FindFirst("sub");
        return Guid.TryParse(claim?.Value, out actorId) && actorId != Guid.Empty;
    }
}
