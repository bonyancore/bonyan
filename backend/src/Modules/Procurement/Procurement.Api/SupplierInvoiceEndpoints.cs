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

        group.MapPatch("/{id:guid}", (HttpContext context, IProjectContext projects,
            ISupplierInvoiceService service, Guid id, UpdateSupplierInvoiceRequest request, CancellationToken ct) =>
            MutateAsync(context, projects, service, id, SupplierInvoicePermissions.Create,
                actor => service.UpdateAsync(id, actor, request, ct), ct))
            .RequireAuthorization(SupplierInvoicePermissions.Create)
            .WithName("UpdateSupplierInvoice")
            .WithSummary("Edit a draft or match-exception invoice before re-running its match");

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

        group.MapPost("/{id:guid}/hold", (HttpContext context, IProjectContext projects,
            ISupplierInvoiceService service, Guid id, SupplierInvoiceReasonRequest request, CancellationToken ct) =>
            MutateAsync(context, projects, service, id, SupplierInvoicePermissions.Hold,
                actor => service.PlaceOnHoldAsync(id, actor, request, ct), ct))
            .RequireAuthorization(SupplierInvoicePermissions.Hold)
            .WithName("HoldSupplierInvoice")
            .WithSummary("Put a matched or exceptional invoice on hold with a reason");

        group.MapPost("/{id:guid}/release-hold", (HttpContext context, IProjectContext projects,
            ISupplierInvoiceService service, Guid id, CancellationToken ct) =>
            MutateAsync(context, projects, service, id, SupplierInvoicePermissions.Hold,
                actor => service.ReleaseHoldAsync(id, actor, ct), ct))
            .RequireAuthorization(SupplierInvoicePermissions.Hold)
            .WithName("ReleaseSupplierInvoiceHold")
            .WithSummary("Release a hold and restore the invoice's match outcome");

        group.MapPost("/{id:guid}/reject", (HttpContext context, IProjectContext projects,
            ISupplierInvoiceService service, Guid id, SupplierInvoiceReasonRequest request, CancellationToken ct) =>
            MutateAsync(context, projects, service, id, SupplierInvoicePermissions.Reject,
                actor => service.RejectAsync(id, actor, request, ct), ct))
            .RequireAuthorization(SupplierInvoicePermissions.Reject)
            .WithName("RejectSupplierInvoice")
            .WithSummary("Reject an unapproved invoice with a reason");

        group.MapPost("/{id:guid}/cancel", (HttpContext context, IProjectContext projects,
            ISupplierInvoiceService service, Guid id, SupplierInvoiceReasonRequest request, CancellationToken ct) =>
            MutateAsync(context, projects, service, id, SupplierInvoicePermissions.Reject,
                actor => service.CancelAsync(id, actor, request, ct), ct))
            .RequireAuthorization(SupplierInvoicePermissions.Reject)
            .WithName("CancelSupplierInvoice")
            .WithSummary("Cancel an invoice before it has a payment allocation");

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

        group.MapPost("/{id:guid}/accept-variance", async (HttpContext context, IProjectContext projects,
            ISupplierInvoiceService service, Guid id, AcceptSupplierInvoiceVarianceRequest request, CancellationToken ct) =>
            await MutateAsync(context, projects, service, id, SupplierInvoicePermissions.AcceptVariance,
                actor => service.AcceptVarianceAsync(id, actor, request, ct), ct).ConfigureAwait(false))
            .RequireAuthorization(SupplierInvoicePermissions.AcceptVariance)
            .WithName("AcceptSupplierInvoiceVariance")
            .WithSummary("Accept three-way match variances with a review note");

        group.MapPost("/{id:guid}/resolve-dispute", async (HttpContext context, IProjectContext projects,
            ISupplierInvoiceService service, Guid id, ResolveSupplierInvoiceDisputeRequest request, CancellationToken ct) =>
            await MutateAsync(context, projects, service, id, SupplierInvoicePermissions.ResolveDispute,
                actor => service.ResolveDisputeAsync(id, actor, request, ct), ct).ConfigureAwait(false))
            .RequireAuthorization(SupplierInvoicePermissions.ResolveDispute)
            .WithName("ResolveSupplierInvoiceDispute")
            .WithSummary("Resolve a disputed supplier invoice with a resolution note");

        group.MapPost("/{id:guid}/credit-notes", async (HttpContext context, IProjectContext projects,
            ISupplierInvoiceService service, Guid id, CreateSupplierInvoiceAdjustmentRequest request, CancellationToken ct) =>
            await CreateAdjustmentAsync(context, projects, service, id, SupplierInvoicePermissions.Create,
                actor => service.CreateCreditNoteAsync(actor, id, request, ct), ct).ConfigureAwait(false))
            .RequireAuthorization(SupplierInvoicePermissions.Create)
            .WithName("CreateSupplierInvoiceCreditNote")
            .WithSummary("Create a credit note against an original supplier invoice");

        group.MapPost("/{id:guid}/debit-notes", async (HttpContext context, IProjectContext projects,
            ISupplierInvoiceService service, Guid id, CreateSupplierInvoiceAdjustmentRequest request, CancellationToken ct) =>
            await CreateAdjustmentAsync(context, projects, service, id, SupplierInvoicePermissions.Create,
                actor => service.CreateDebitNoteAsync(actor, id, request, ct), ct).ConfigureAwait(false))
            .RequireAuthorization(SupplierInvoicePermissions.Create)
            .WithName("CreateSupplierInvoiceDebitNote")
            .WithSummary("Create a debit note against an original supplier invoice");

        return endpoints;
    }

    private static async Task<IResult> CreateAdjustmentAsync(HttpContext context, IProjectContext projects,
        ISupplierInvoiceService service, Guid id, string permission,
        Func<Guid, Task<Construction.Kernel.Result<SupplierInvoiceDetails>>> command, CancellationToken ct)
    {
        if (!TryGetActor(context.User, out var actor)) return Results.Forbid();
        var existing = await service.GetAsync(id, ct).ConfigureAwait(false);
        if (existing.IsFailure) return FromError(existing.Error);
        var access = await projects.EnsureAccessAsync(existing.Value.ProjectId, true, permission, ct).ConfigureAwait(false);
        if (access.IsFailure) return FromError(access.Error);
        var result = await command(actor).ConfigureAwait(false);
        return result.IsSuccess
            ? Results.Created($"/api/v1/procurement/supplier-invoices/{result.Value.Id}", result.Value)
            : FromError(result.Error);
    }

    private static IResult FromError(Construction.Kernel.Error error)
    {
        var (statusCode, problem) = error.ToProblemDetails();
        return Results.Json(problem, statusCode: statusCode, contentType: "application/problem+json");
    }

    private static async Task<IResult> MutateAsync(HttpContext context, IProjectContext projects,
        ISupplierInvoiceService service, Guid id, string permission,
        Func<Guid, Task<Construction.Kernel.Result<SupplierInvoiceDetails>>> command, CancellationToken ct)
    {
        if (!TryGetActor(context.User, out var actor)) return Results.Forbid();
        var existing = await service.GetAsync(id, ct).ConfigureAwait(false);
        if (existing.IsFailure) return FromError(existing.Error);
        var access = await projects.EnsureAccessAsync(existing.Value.ProjectId, true, permission, ct).ConfigureAwait(false);
        if (access.IsFailure) return FromError(access.Error);
        var result = await command(actor).ConfigureAwait(false);
        return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
    }

    private static bool TryGetActor(ClaimsPrincipal user, out Guid actorId)
    {
        var claim = user.FindFirst(ClaimTypes.NameIdentifier) ?? user.FindFirst("sub");
        return Guid.TryParse(claim?.Value, out actorId) && actorId != Guid.Empty;
    }
}
