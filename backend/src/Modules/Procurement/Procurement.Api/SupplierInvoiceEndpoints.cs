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

public static class SupplierInvoiceEndpoints
{
    public static IEndpointRouteBuilder MapSupplierInvoiceEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/procurement/supplier-invoices")
            .WithTags("Procurement Supplier Invoices")
            .WithMetadata(new ModuleCodeEndpointMetadata("procurement"));

        group.MapPost("", async (HttpContext context, IProjectContext projects, ISupplierInvoiceService service,
            CreateSupplierInvoiceRequest request, CancellationToken ct) =>
        {
            if (!TryGetActor(context.User, out var actor)) return Results.Forbid();
            var access = await projects.EnsureAccessAsync(request.ProjectId, true, SupplierInvoicePermissions.Create, ct).ConfigureAwait(false);
            if (access.IsFailure) return FromError(access.Error);
            var result = await service.CreateAsync(actor, request, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Created($"/api/v1/procurement/supplier-invoices/{result.Value.Id}", result.Value) : FromError(result.Error);
        })
        .RequireAuthorization(SupplierInvoicePermissions.Create)
        .WithName("CreateSupplierInvoice")
        .WithSummary("Register a supplier invoice draft against an issued purchase order");

        group.MapGet("", async (IProjectContext projects, ISupplierInvoiceService service,
            Guid projectId, Guid? purchaseOrderId, string? status, int? page, int? pageSize, CancellationToken ct) =>
        {
            var access = await projects.EnsureAccessAsync(projectId, false, SupplierInvoicePermissions.View, ct).ConfigureAwait(false);
            if (access.IsFailure) return FromError(access.Error);
            var result = await service.ListAsync(projectId, purchaseOrderId, status, page ?? 1, pageSize ?? 50, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
        })
        .RequireAuthorization(SupplierInvoicePermissions.View)
        .WithName("ListSupplierInvoices")
        .WithSummary("List supplier invoices for a project");

        group.MapGet("/{id:guid}", async (IProjectContext projects, ISupplierInvoiceService service, Guid id, CancellationToken ct) =>
        {
            var result = await service.GetAsync(id, ct).ConfigureAwait(false);
            if (result.IsFailure) return FromError(result.Error);
            var access = await projects.EnsureAccessAsync(result.Value.ProjectId, false, SupplierInvoicePermissions.View, ct).ConfigureAwait(false);
            return access.IsSuccess ? Results.Ok(result.Value) : FromError(access.Error);
        })
        .RequireAuthorization(SupplierInvoicePermissions.View)
        .WithName("GetSupplierInvoice")
        .WithSummary("Read invoice lines and their three-way match results");

        group.MapGet("/{id:guid}/match-result", async (IProjectContext projects,
            ISupplierInvoiceService service, Guid id, CancellationToken ct) =>
        {
            var existing = await service.GetAsync(id, ct).ConfigureAwait(false);
            if (existing.IsFailure) return FromError(existing.Error);
            var access = await projects.EnsureAccessAsync(existing.Value.ProjectId, false, SupplierInvoicePermissions.View, ct).ConfigureAwait(false);
            return access.IsSuccess ? Results.Ok(existing.Value.Lines) : FromError(access.Error);
        })
        .RequireAuthorization(SupplierInvoicePermissions.View)
        .WithName("GetSupplierInvoiceMatchResult")
        .WithSummary("Read line-by-line three-way match results");

        group.MapPost("/{id:guid}/rematch", async (HttpContext context, IProjectContext projects,
            ISupplierInvoiceService service, Guid id, CancellationToken ct) =>
        {
            if (!TryGetActor(context.User, out var actor)) return Results.Forbid();
            var existing = await service.GetAsync(id, ct).ConfigureAwait(false);
            if (existing.IsFailure) return FromError(existing.Error);
            var access = await projects.EnsureAccessAsync(existing.Value.ProjectId, true, SupplierInvoicePermissions.Match, ct).ConfigureAwait(false);
            if (access.IsFailure) return FromError(access.Error);
            var result = await service.MatchAsync(id, actor, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
        })
        .RequireAuthorization(SupplierInvoicePermissions.Match)
        .WithName("RematchSupplierInvoice")
        .WithSummary("Re-run PO, receipt and invoice quantity and price matching");

        group.MapPost("/{id:guid}/disputes", async (HttpContext context, IProjectContext projects,
            ISupplierInvoiceService service, Guid id, DisputeSupplierInvoiceRequest request, CancellationToken ct) =>
        {
            if (!TryGetActor(context.User, out var actor)) return Results.Forbid();
            var existing = await service.GetAsync(id, ct).ConfigureAwait(false);
            if (existing.IsFailure) return FromError(existing.Error);
            var access = await projects.EnsureAccessAsync(existing.Value.ProjectId, true, SupplierInvoicePermissions.Dispute, ct).ConfigureAwait(false);
            if (access.IsFailure) return FromError(access.Error);
            var result = await service.DisputeAsync(id, actor, request, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
        })
        .RequireAuthorization(SupplierInvoicePermissions.Dispute)
        .WithName("DisputeSupplierInvoice")
        .WithSummary("Place a supplier invoice in dispute with a reason");

        group.MapPost("/{id:guid}/approve-for-payment", async (HttpContext context, IProjectContext projects,
            ISupplierInvoiceService service, Guid id, CancellationToken ct) =>
        {
            if (!TryGetActor(context.User, out var actor)) return Results.Forbid();
            var existing = await service.GetAsync(id, ct).ConfigureAwait(false);
            if (existing.IsFailure) return FromError(existing.Error);
            var access = await projects.EnsureAccessAsync(existing.Value.ProjectId, true, SupplierInvoicePermissions.Approve, ct).ConfigureAwait(false);
            if (access.IsFailure) return FromError(access.Error);
            var result = await service.SubmitAsync(id, actor, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
        })
        .RequireAuthorization(SupplierInvoicePermissions.Approve)
        .WithName("ApproveSupplierInvoiceForPayment")
        .WithSummary("Submit a matched invoice to the Platform approval engine");

        group.MapPost("/{id:guid}/post", async (HttpContext context, IProjectContext projects,
            ISupplierInvoiceService service, Guid id, CancellationToken ct) =>
        {
            if (!TryGetActor(context.User, out var actor)) return Results.Forbid();
            var existing = await service.GetAsync(id, ct).ConfigureAwait(false);
            if (existing.IsFailure) return FromError(existing.Error);
            var access = await projects.EnsureAccessAsync(existing.Value.ProjectId, true, SupplierInvoicePermissions.Post, ct).ConfigureAwait(false);
            if (access.IsFailure) return FromError(access.Error);
            var result = await service.PostAsync(id, actor, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
        })
        .RequireAuthorization(SupplierInvoicePermissions.Post)
        .WithName("PostSupplierInvoice")
        .WithSummary("Post an approved invoice to the Procurement ledger");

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
