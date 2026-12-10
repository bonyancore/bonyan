using System.Security.Claims;
using Construction.Modules;
using Construction.Platform.Contracts.Identity;
using Construction.Procurement.Contracts;
using Construction.Procurement.Contracts.Dtos;
using Construction.Procurement.Core.Application.Ports;
using Construction.Web.Errors;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Construction.Procurement.Api;

public static class GoodsReceiptEndpoints
{
    public static IEndpointRouteBuilder MapGoodsReceiptEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/procurement/goods-receipts")
            .WithTags("Procurement Goods Receipts")
            .WithMetadata(new ModuleCodeEndpointMetadata("procurement"));

        group.MapPost("", async (HttpContext context, IProjectContext projects, IGoodsReceiptService service,
            CreateGoodsReceiptRequest request, CancellationToken ct) =>
        {
            if (!TryGetActor(context.User, out var actor)) return Results.Forbid();
            var access = await projects.EnsureAccessAsync(request.ProjectId, true, GoodsReceiptPermissions.Create, ct).ConfigureAwait(false);
            if (access.IsFailure) return FromError(access.Error);
            var result = await service.CreateAsync(actor, request, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Created($"/api/v1/procurement/goods-receipts/{result.Value.Id}", result.Value) : FromError(result.Error);
        })
        .RequireAuthorization(GoodsReceiptPermissions.Create)
        .WithName("CreateGoodsReceipt")
        .WithSummary("Create a goods receipt draft against an issued purchase order");

        group.MapPost(":bulk", async (HttpContext context, IProjectContext projects, IGoodsReceiptService service,
            IReadOnlyList<CreateGoodsReceiptRequest> requests, CancellationToken ct) =>
        {
            if (!TryGetActor(context.User, out var actor)) return Results.Forbid();
            if (requests.Count is < 1 or > 500) return Results.BadRequest(new { code = "procurement.bulk_size_invalid", message = "Submit between 1 and 500 receipts." });
            var results = new List<object>(requests.Count);
            foreach (var request in requests)
            {
                var access = await projects.EnsureAccessAsync(request.ProjectId, true, GoodsReceiptPermissions.Create, ct).ConfigureAwait(false);
                if (access.IsFailure) { results.Add(new { clientRef = request.ClientRef, error = access.Error.Code }); continue; }
                var result = await service.CreateAsync(actor, request, ct).ConfigureAwait(false);
                results.Add(result.IsSuccess ? new { clientRef = request.ClientRef, id = result.Value.Id, receipt = result.Value, error = (string?)null }
                    : new { clientRef = request.ClientRef, id = (Guid?)null, receipt = (GoodsReceiptDetails?)null, error = result.Error.Code });
            }
            return Results.Json(results, statusCode: StatusCodes.Status207MultiStatus);
        })
        .RequireAuthorization(GoodsReceiptPermissions.Create)
        .WithName("BulkCreateGoodsReceipts")
        .WithSummary("Synchronize up to 500 offline goods receipt drafts");

        group.MapGet("", async (IProjectContext projects, IGoodsReceiptService service,
            Guid projectId, Guid? purchaseOrderId, DateOnly? fromDate, DateOnly? toDate,
            int? page, int? pageSize, CancellationToken ct) =>
        {
            var access = await projects.EnsureAccessAsync(projectId, false, GoodsReceiptPermissions.View, ct).ConfigureAwait(false);
            if (access.IsFailure) return FromError(access.Error);
            var result = await service.ListAsync(projectId, purchaseOrderId, fromDate, toDate,
                page ?? 1, pageSize ?? 50, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
        })
        .RequireAuthorization(GoodsReceiptPermissions.View)
        .WithName("ListGoodsReceipts")
        .WithSummary("List goods receipts for a project");

        group.MapGet("/{id:guid}", async (HttpContext context, IProjectContext projects,
            IGoodsReceiptService service, Guid id, CancellationToken ct) =>
        {
            var result = await service.GetAsync(id, ct).ConfigureAwait(false);
            if (result.IsFailure) return FromError(result.Error);
            var access = await projects.EnsureAccessAsync(result.Value.ProjectId, false, GoodsReceiptPermissions.View, ct).ConfigureAwait(false);
            return access.IsSuccess ? Results.Ok(result.Value) : FromError(access.Error);
        })
        .RequireAuthorization(GoodsReceiptPermissions.View)
        .WithName("GetGoodsReceipt")
        .WithSummary("Read a goods receipt and its lines and evidence");

        group.MapPatch("/{id:guid}", async (HttpContext context, IProjectContext projects,
            IGoodsReceiptService service, Guid id, UpdateGoodsReceiptRequest request, CancellationToken ct) =>
        {
            if (!TryGetActor(context.User, out var actor)) return Results.Forbid();
            var existing = await service.GetAsync(id, ct).ConfigureAwait(false);
            if (existing.IsFailure) return FromError(existing.Error);
            var access = await projects.EnsureAccessAsync(existing.Value.ProjectId, true, GoodsReceiptPermissions.Edit, ct).ConfigureAwait(false);
            if (access.IsFailure) return FromError(access.Error);
            var result = await service.UpdateAsync(id, actor, request, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
        })
        .RequireAuthorization(GoodsReceiptPermissions.Edit)
        .WithName("UpdateGoodsReceipt")
        .WithSummary("Update a draft goods receipt");

        group.MapPost("/{id:guid}/post", async (HttpContext context, IProjectContext projects,
            IAuthorizationService authorization, IGoodsReceiptService service, Guid id,
            PostGoodsReceiptRequest request, CancellationToken ct) =>
        {
            if (!TryGetActor(context.User, out var actor)) return Results.Forbid();
            var existing = await service.GetAsync(id, ct).ConfigureAwait(false);
            if (existing.IsFailure) return FromError(existing.Error);
            var access = await projects.EnsureAccessAsync(existing.Value.ProjectId, true, GoodsReceiptPermissions.Post, ct).ConfigureAwait(false);
            if (access.IsFailure) return FromError(access.Error);
            var mayAcceptOver = (await authorization.AuthorizeAsync(context.User, GoodsReceiptPermissions.AcceptOverTolerance).ConfigureAwait(false)).Succeeded;
            var result = await service.PostAsync(id, actor, mayAcceptOver, request.AcceptOverReason, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
        })
        .RequireAuthorization(GoodsReceiptPermissions.Post)
        .WithName("PostGoodsReceipt")
        .WithSummary("Post a goods receipt and update received quantities");

        group.MapPost("/{id:guid}/reverse", async (HttpContext context, IProjectContext projects,
            IGoodsReceiptService service, Guid id, ReverseGoodsReceiptRequest request, CancellationToken ct) =>
        {
            if (!TryGetActor(context.User, out var actor)) return Results.Forbid();
            var existing = await service.GetAsync(id, ct).ConfigureAwait(false);
            if (existing.IsFailure) return FromError(existing.Error);
            var access = await projects.EnsureAccessAsync(existing.Value.ProjectId, true, GoodsReceiptPermissions.Reverse, ct).ConfigureAwait(false);
            if (access.IsFailure) return FromError(access.Error);
            var result = await service.ReverseAsync(id, actor, request, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
        })
        .RequireAuthorization(GoodsReceiptPermissions.Reverse)
        .WithName("ReverseGoodsReceipt")
        .WithSummary("Reverse a posted goods receipt when no invoice depends on it");

        group.MapPost("/{id:guid}/discard", async (HttpContext context, IProjectContext projects,
            IGoodsReceiptService service, Guid id, CancellationToken ct) =>
        {
            if (!TryGetActor(context.User, out var actor)) return Results.Forbid();
            var existing = await service.GetAsync(id, ct).ConfigureAwait(false);
            if (existing.IsFailure) return FromError(existing.Error);
            var access = await projects.EnsureAccessAsync(existing.Value.ProjectId, true, GoodsReceiptPermissions.Edit, ct).ConfigureAwait(false);
            if (access.IsFailure) return FromError(access.Error);
            var result = await service.DiscardAsync(id, actor, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
        })
        .RequireAuthorization(GoodsReceiptPermissions.Edit)
        .WithName("DiscardGoodsReceipt")
        .WithSummary("Discard a draft goods receipt");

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

public sealed record PostGoodsReceiptRequest(string? AcceptOverReason);
