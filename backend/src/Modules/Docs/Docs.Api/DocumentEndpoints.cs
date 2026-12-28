using System.Security.Claims;
using Construction.Docs.Contracts;
using Construction.Docs.Contracts.Dtos;
using Construction.Docs.Core.Application;
using Construction.Kernel;
using Construction.Modules;
using Construction.Web.Errors;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Construction.Docs.Api;

public static class DocumentEndpoints
{
    public static IEndpointRouteBuilder MapDocumentEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/docs/documents")
            .WithTags("Docs Documents")
            .WithMetadata(new ModuleCodeEndpointMetadata("docs"));

        group.MapPost("", async (HttpContext context, IDocumentService service,
            RegisterDocumentRequest request, CancellationToken ct) =>
        {
            if (!TryActor(context.User, out var actorId)) return Results.Forbid();
            var result = await service.RegisterAsync(actorId, request, ct).ConfigureAwait(false);
            return result.IsSuccess
                ? Results.Created($"/api/v1/docs/documents/{result.Value.Id}", result.Value)
                : FromError(context, result.Error);
        }).RequireAuthorization(DocsPermissions.Create).WithName("RegisterDocument");

        group.MapGet("", async (HttpContext context, IDocumentService service,
            Guid? projectId, string? status, CancellationToken ct) =>
        {
            var result = await service.ListAsync(projectId, status, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : FromError(context, result.Error);
        }).RequireAuthorization(DocsPermissions.View).WithName("ListDocuments");

        group.MapGet("/{id:guid}", async (HttpContext context, IDocumentService service,
            Guid id, CancellationToken ct) =>
        {
            var result = await service.GetAsync(id, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : FromError(context, result.Error);
        }).RequireAuthorization(DocsPermissions.View).WithName("GetDocument");

        group.MapPost("/{id:guid}/revisions", async (HttpContext context, IDocumentService service,
            Guid id, AddDocumentRevisionRequest request, CancellationToken ct) =>
        {
            if (!TryActor(context.User, out var actorId)) return Results.Forbid();
            var result = await service.AddRevisionAsync(actorId, id, request, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Created($"/api/v1/docs/documents/{id}", result.Value)
                : FromError(context, result.Error);
        }).RequireAuthorization(DocsPermissions.Update).WithName("AddDocumentRevision");

        group.MapPost("/{id:guid}/revisions/{revisionId:guid}/decision", async (
            HttpContext context, IDocumentService service, Guid id, Guid revisionId,
            RecordDocumentDecisionRequest request, CancellationToken ct) =>
        {
            if (!TryActor(context.User, out var actorId)) return Results.Forbid();
            var result = await service.RecordDecisionAsync(actorId, id, revisionId, request, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : FromError(context, result.Error);
        }).RequireAuthorization(DocsPermissions.RecordDecision).WithName("RecordDocumentDecision");

        group.MapPost("/{id:guid}/void", async (HttpContext context, IDocumentService service,
            Guid id, CancellationToken ct) =>
        {
            if (!TryActor(context.User, out var actorId)) return Results.Forbid();
            var result = await service.VoidAsync(actorId, id, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : FromError(context, result.Error);
        }).RequireAuthorization(DocsPermissions.Update)
            .WithName("VoidDocument")
            .WithSummary("Void a document");

        return endpoints;
    }

    private static bool TryActor(ClaimsPrincipal principal, out Guid id) =>
        Guid.TryParse((principal.FindFirst(ClaimTypes.NameIdentifier) ?? principal.FindFirst("sub"))?.Value, out id)
        && id != Guid.Empty;

    private static IResult FromError(HttpContext context, Error error)
    {
        var message = error.Code.StartsWith("docs.", StringComparison.Ordinal)
            ? (context.Request.Headers["Accept-Language"].ToString().Contains("ar", StringComparison.OrdinalIgnoreCase)
                ? DocsErrorCodes.Arabic(error.Code)
                : DocsErrorCodes.English(error.Code))
            : error.Message;
        var localized = error with { Message = message };
        var (status, problem) = localized.ToProblemDetails();
        return Results.Json(problem, statusCode: status, contentType: "application/problem+json");
    }
}
