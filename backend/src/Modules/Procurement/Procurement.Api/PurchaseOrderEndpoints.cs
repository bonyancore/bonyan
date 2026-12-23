using System.Security.Claims;
using Construction.Kernel;
using Construction.Modules;
using Construction.Platform.Contracts.Identity;
using Construction.Procurement.Contracts;
using Construction.Procurement.Core.Application.Ports;
using Construction.Web.Errors;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Construction.Procurement.Api;

/// <summary>PRC-408 purchase-order endpoints: draft, submit, issue, amend, cancel and read.</summary>
public static class PurchaseOrderEndpoints
{
    public static IEndpointRouteBuilder MapPurchaseOrderEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/procurement/purchase-orders")
            .WithTags("Procurement Purchase Orders")
            .WithMetadata(new ModuleCodeEndpointMetadata("procurement"));

        group.MapGet("", async (IProjectContext projects, IPurchaseOrderService service,
            Guid projectId, Guid? supplierId, string? status, int? page, int? pageSize,
            CancellationToken cancellationToken) =>
        {
            var access = await projects.EnsureAccessAsync(projectId, isWrite: false,
                PurchaseOrderPermissions.View, cancellationToken).ConfigureAwait(false);
            if (access.IsFailure) return FromError(access.Error);
            var result = await service.ListAsync(projectId, supplierId, status, page ?? 1,
                pageSize ?? 50, cancellationToken).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
        })
        .RequireAuthorization(PurchaseOrderPermissions.View)
        .WithName("ListPurchaseOrders")
        .WithSummary("List purchase orders for a project");

        group.MapPost("", async (
                HttpContext httpContext,
                IProjectContext projects,
                IPurchaseOrderService service,
                CreatePurchaseOrderRequest request,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var access = await projects
                    .EnsureAccessAsync(request.ProjectId, isWrite: true, PurchaseOrderPermissions.Create, cancellationToken)
                    .ConfigureAwait(false);
                if (access.IsFailure)
                {
                    return FromError(access.Error);
                }

                var result = await service.CreateAsync(actorId, request, cancellationToken).ConfigureAwait(false);
                return result.IsSuccess
                    ? Results.Created($"/api/v1/procurement/purchase-orders/{result.Value.Id}", result.Value)
                    : FromError(result.Error);
            })
            .RequireAuthorization(PurchaseOrderPermissions.Create)
            .WithName("CreatePurchaseOrder")
            .WithSummary("Create a numbered purchase-order draft")
            .WithDescription("Allocates the next PO number and stores version 1 as a draft. Requires procurement.purchase_order.create.");

        group.MapGet("/{id:guid}", async (
                HttpContext httpContext,
                IProjectContext projects,
                IPurchaseOrderService service,
                Guid id,
                CancellationToken cancellationToken) =>
            {
                var result = await service.GetAsync(id, cancellationToken).ConfigureAwait(false);
                if (result.IsFailure)
                {
                    return FromError(result.Error);
                }

                var access = await projects
                    .EnsureAccessAsync(result.Value.ProjectId, isWrite: false, PurchaseOrderPermissions.View, cancellationToken)
                    .ConfigureAwait(false);
                return access.IsFailure ? FromError(access.Error) : Results.Ok(result.Value);
            })
            .RequireAuthorization(PurchaseOrderPermissions.View)
            .WithName("GetPurchaseOrder")
            .WithSummary("Read a purchase order and its versions");

        group.MapPut("/{id:guid}/draft", async (
                HttpContext httpContext,
                IProjectContext projects,
                IPurchaseOrderService service,
                Guid id,
                PurchaseOrderVersionRequest request,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                return await RunAsync(
                    httpContext, projects, service, id, PurchaseOrderPermissions.Create,
                    _ => service.ReplaceDraftAsync(actorId, id, ExpectedVersion(httpContext), request, cancellationToken),
                    cancellationToken)
                    .ConfigureAwait(false);
            })
            .RequireAuthorization(PurchaseOrderPermissions.Create)
            .WithName("ReplacePurchaseOrderDraft")
            .WithSummary("Replace the editable draft version")
            .WithDescription("Send If-Match with the current row version to guard against lost updates.");

        group.MapPost("/{id:guid}/submit", async (
                HttpContext httpContext,
                IProjectContext projects,
                IPurchaseOrderService service,
                Guid id,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                return await RunAsync(
                    httpContext, projects, service, id, PurchaseOrderPermissions.Create,
                    _ => service.SubmitAsync(actorId, id, cancellationToken),
                    cancellationToken).ConfigureAwait(false);
            })
            .RequireAuthorization(PurchaseOrderPermissions.Create)
            .WithName("SubmitPurchaseOrder")
            .WithSummary("Submit the draft to Platform approvals")
            .WithDescription("Creates a procurement.purchase_order approval instance in the same transaction.");

        group.MapPost("/{id:guid}/issue", async (
                HttpContext httpContext,
                IProjectContext projects,
                IPurchaseOrderService service,
                Guid id,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                return await RunAsync(
                    httpContext, projects, service, id, PurchaseOrderPermissions.Issue,
                    _ => service.IssueAsync(actorId, id, cancellationToken),
                    cancellationToken).ConfigureAwait(false);
            })
            .RequireAuthorization(PurchaseOrderPermissions.Issue)
            .WithName("IssuePurchaseOrder")
            .WithSummary("Issue an approved purchase order")
            .WithDescription("Refuses a blocked supplier or a closed period, then publishes procurement.purchase_order.issued.v1 through the outbox.");

        group.MapPost("/{id:guid}/amendments", async (
                HttpContext httpContext,
                IProjectContext projects,
                IPurchaseOrderService service,
                Guid id,
                CreatePurchaseOrderAmendmentRequest request,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                return await RunAsync(
                    httpContext, projects, service, id, PurchaseOrderPermissions.Amend,
                    _ => service.CreateAmendmentAsync(actorId, id, ExpectedVersion(httpContext), request, cancellationToken),
                    cancellationToken)
                    .ConfigureAwait(false);
            })
            .RequireAuthorization(PurchaseOrderPermissions.Amend)
            .WithName("CreatePurchaseOrderAmendment")
            .WithSummary("Open one amendment version on an issued purchase order");

        group.MapPut("/{id:guid}/amendments/current", async (
                HttpContext httpContext,
                IProjectContext projects,
                IPurchaseOrderService service,
                Guid id,
                PurchaseOrderVersionRequest request,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                return await RunAsync(
                    httpContext, projects, service, id, PurchaseOrderPermissions.Amend,
                    _ => service.ReplaceAmendmentAsync(actorId, id, ExpectedVersion(httpContext), request, cancellationToken),
                    cancellationToken)
                    .ConfigureAwait(false);
            })
            .RequireAuthorization(PurchaseOrderPermissions.Amend)
            .WithName("ReplacePurchaseOrderAmendment")
            .WithSummary("Replace the open amendment version");

        group.MapPost("/{id:guid}/cancel", async (
                HttpContext httpContext,
                IProjectContext projects,
                IPurchaseOrderService service,
                Guid id,
                CancelPurchaseOrderRequest request,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                return await RunAsync(
                    httpContext, projects, service, id, PurchaseOrderPermissions.Cancel,
                    _ => service.CancelAsync(actorId, id, ExpectedVersion(httpContext), request, cancellationToken),
                    cancellationToken)
                    .ConfigureAwait(false);
            })
            .RequireAuthorization(PurchaseOrderPermissions.Cancel)
            .WithName("CancelPurchaseOrder")
            .WithSummary("Cancel a purchase order and release its commitment")
            .WithDescription("An issued order publishes procurement.purchase_order.cancelled.v1 through the outbox.");

        group.MapPost("/{id:guid}/acknowledge", async (
                HttpContext httpContext,
                IProjectContext projects,
                IPurchaseOrderService service,
                Guid id,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                return await RunAsync(
                    httpContext, projects, service, id, PurchaseOrderPermissions.Issue,
                    _ => service.AcknowledgeAsync(actorId, id, cancellationToken),
                    cancellationToken).ConfigureAwait(false);
            })
            .RequireAuthorization(PurchaseOrderPermissions.Issue)
            .WithName("AcknowledgePurchaseOrder")
            .WithSummary("Record the supplier's confirmation of an issued purchase order");

        group.MapPost("/{id:guid}/short-close", async (
                HttpContext httpContext,
                IProjectContext projects,
                IPurchaseOrderService service,
                Guid id,
                ShortClosePurchaseOrderRequest request,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                return await RunAsync(
                    httpContext, projects, service, id, PurchaseOrderPermissions.Amend,
                    _ => service.ShortCloseAsync(actorId, id, ExpectedVersion(httpContext), request, cancellationToken),
                    cancellationToken).ConfigureAwait(false);
            })
            .RequireAuthorization(PurchaseOrderPermissions.Amend)
            .WithName("ShortClosePurchaseOrder")
            .WithSummary("Short-close a purchase order with a reason")
            .WithDescription("Closes the order without further receipts; requires a non-empty reason.");

        group.MapGet("/{id:guid}/pdf", async (
                IProjectContext projects,
                IPurchaseOrderService service,
                IPurchaseOrderPdfRenderer renderer,
                Guid id,
                string? lang,
                string? language,
                CancellationToken cancellationToken) =>
            {
                var existing = await service.GetAsync(id, cancellationToken).ConfigureAwait(false);
                if (existing.IsFailure)
                {
                    return FromError(existing.Error);
                }

                var access = await projects
                    .EnsureAccessAsync(existing.Value.ProjectId, isWrite: false, PurchaseOrderPermissions.View, cancellationToken)
                    .ConfigureAwait(false);
                if (access.IsFailure)
                {
                    return FromError(access.Error);
                }

                var pdf = renderer.Render(existing.Value, language ?? lang);
                return Results.File(pdf.Content, "application/pdf", pdf.FileName);
            })
            .RequireAuthorization(PurchaseOrderPermissions.View)
            .WithName("PurchaseOrderPdf")
            .WithSummary("Download a bilingual purchase-order PDF (ar/en)")
            .WithDescription("Renders the current PO version as a PDF. Use lang=ar for Arabic or lang=en for English.");

        return endpoints;
    }

    private static async Task<IResult> RunAsync(
        HttpContext httpContext,
        IProjectContext projects,
        IPurchaseOrderService service,
        Guid purchaseOrderId,
        string permission,
        Func<Guid, Task<Result<PurchaseOrderDetails>>> command,
        CancellationToken cancellationToken)
    {
        var existing = await ReadProjectIdAsync(projects, service, purchaseOrderId, permission, cancellationToken)
            .ConfigureAwait(false);
        if (existing.IsFailure)
        {
            return FromError(existing.Error);
        }

        var result = await command(existing.Value).ConfigureAwait(false);
        return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
    }

    private static async Task<Result<Guid>> ReadProjectIdAsync(
        IProjectContext projects,
        IPurchaseOrderService service,
        Guid purchaseOrderId,
        string permission,
        CancellationToken cancellationToken)
    {
        var existing = await service.GetAsync(purchaseOrderId, cancellationToken).ConfigureAwait(false);
        if (existing.IsFailure)
        {
            return Result.Failure<Guid>(existing.Error);
        }

        var access = await projects
            .EnsureAccessAsync(existing.Value.ProjectId, isWrite: true, permission, cancellationToken)
            .ConfigureAwait(false);

        return access.IsFailure ? Result.Failure<Guid>(access.Error) : Result.Success(existing.Value.ProjectId);
    }

    private static uint? ExpectedVersion(HttpContext httpContext)
    {
        var header = httpContext.Request.Headers.IfMatch.ToString().Trim('"', 'W', '/');
        return uint.TryParse(header, out var version) && version > 0 ? version : null;
    }

    private static IResult FromError(Error error)
    {
        var (statusCode, problem) = error.ToProblemDetails();
        return Results.Json(problem, statusCode: statusCode, contentType: "application/problem+json");
    }

    private static bool TryGetActor(ClaimsPrincipal principal, out Guid actorId)
    {
        var claim = principal.FindFirst(ClaimTypes.NameIdentifier) ?? principal.FindFirst("sub");
        return Guid.TryParse(claim?.Value, out actorId) && actorId != Guid.Empty;
    }
}
