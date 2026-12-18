using System.Security.Claims;
using Construction.Modules;
using Construction.Platform.Contracts.Identity;
using Construction.Procurement.Contracts;
using Construction.Procurement.Core.Application.Ports;
using Construction.Web.Errors;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Construction.Procurement.Api;

public static class PurchaseRequestEndpoints
{
    public static IEndpointRouteBuilder MapPurchaseRequestEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/procurement/purchase-requests")
            .WithTags("Procurement Purchase Requests")
            .WithMetadata(new ModuleCodeEndpointMetadata("procurement"));

        group.MapGet("", async (
                HttpContext httpContext,
                IProjectContext projectContext,
                IAuthorizationService authorization,
                IPurchaseRequestService service,
                Guid projectId,
                string? status,
                string? priority,
                DateOnly? fromDate,
                DateOnly? toDate,
                string? search,
                int? page,
                int? pageSize,
                CancellationToken cancellationToken) =>
            {
                var access = await projectContext
                    .EnsureAccessAsync(projectId, isWrite: false, PurchaseRequestPermissions.View, cancellationToken)
                    .ConfigureAwait(false);
                if (access.IsFailure)
                {
                    return FromError(access.Error);
                }

                var includePrices = (await projectContext
                    .EnsureAccessAsync(projectId, isWrite: false, PurchaseRequestPermissions.ViewPrice, cancellationToken)
                    .ConfigureAwait(false)).IsSuccess
                    && (await authorization.AuthorizeAsync(
                        httpContext.User, PurchaseRequestPermissions.ViewPrice).ConfigureAwait(false)).Succeeded;

                var result = await service.ListAsync(
                    projectId, status, priority, fromDate, toDate, search,
                    page ?? 1, pageSize ?? 50, includePrices, cancellationToken).ConfigureAwait(false);
                return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
            })
            .RequireAuthorization(PurchaseRequestPermissions.View)
            .WithName("ListPurchaseRequests")
            .WithSummary("List purchase requests for a project")
            .WithDescription("Supports status, priority, date, search and pagination filters. Estimated prices returned only with procurement.price.view.");

        group.MapPost("", async (
                HttpContext httpContext,
                IProjectContext projectContext,
                IAuthorizationService authorization,
                IPurchaseRequestService service,
                CreatePurchaseRequest request,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var access = await projectContext
                    .EnsureAccessAsync(request.ProjectId, isWrite: true, PurchaseRequestPermissions.Create, cancellationToken)
                    .ConfigureAwait(false);
                if (access.IsFailure)
                {
                    return FromError(access.Error);
                }

                var result = await service.CreateAsync(actorId, request, cancellationToken)
                    .ConfigureAwait(false);
                if (result.IsFailure)
                {
                    return FromError(result.Error);
                }

                var includePrices = (await projectContext
                    .EnsureAccessAsync(result.Value.ProjectId, isWrite: false, PurchaseRequestPermissions.ViewPrice, cancellationToken)
                    .ConfigureAwait(false)).IsSuccess
                    && (await authorization.AuthorizeAsync(
                        httpContext.User, PurchaseRequestPermissions.ViewPrice).ConfigureAwait(false)).Succeeded;
                var details = includePrices ? result.Value : WithoutPrices(result.Value);
                return Results.Created(
                    $"/api/v1/procurement/purchase-requests/{details.Id}", details);
            })
            .RequireAuthorization(PurchaseRequestPermissions.Create)
            .WithName("CreatePurchaseRequest")
            .WithSummary("Create a manual purchase request draft")
            .WithDescription("Creates a numbered draft request with its item lines. Requires procurement.purchase_request.create.");

        group.MapGet("/{id:guid}", async (
                HttpContext httpContext,
                IProjectContext projectContext,
                IAuthorizationService authorization,
                IPurchaseRequestService service,
                Guid id,
                CancellationToken cancellationToken) =>
            {
                var result = await service.GetAsync(id, includePrices: true, cancellationToken).ConfigureAwait(false);
                if (result.IsFailure)
                {
                    return FromError(result.Error);
                }

                var access = await projectContext
                    .EnsureAccessAsync(result.Value.ProjectId, isWrite: false, PurchaseRequestPermissions.View, cancellationToken)
                    .ConfigureAwait(false);
                if (access.IsFailure)
                {
                    return FromError(access.Error);
                }

                var includePrices = (await projectContext
                    .EnsureAccessAsync(result.Value.ProjectId, isWrite: false, PurchaseRequestPermissions.ViewPrice, cancellationToken)
                    .ConfigureAwait(false)).IsSuccess
                    && (await authorization.AuthorizeAsync(
                        httpContext.User, PurchaseRequestPermissions.ViewPrice).ConfigureAwait(false)).Succeeded;
                var details = includePrices ? result.Value : WithoutPrices(result.Value);
                return Results.Ok(details);
            })
            .RequireAuthorization(PurchaseRequestPermissions.View)
            .WithName("GetPurchaseRequest")
            .WithSummary("Read a purchase request and its item lines")
            .WithDescription("Estimated prices are returned only when the caller has procurement.price.view.");

        group.MapPost("/{id:guid}/submit", async (
                HttpContext httpContext,
                IProjectContext projectContext,
                IAuthorizationService authorization,
                IPurchaseRequestService service,
                Guid id,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var existing = await service.GetAsync(id, includePrices: false, cancellationToken).ConfigureAwait(false);
                if (existing.IsFailure)
                {
                    return FromError(existing.Error);
                }

                var access = await projectContext
                    .EnsureAccessAsync(existing.Value.ProjectId, isWrite: true, PurchaseRequestPermissions.Create, cancellationToken)
                    .ConfigureAwait(false);
                if (access.IsFailure)
                {
                    return FromError(access.Error);
                }

                var includePrices = (await projectContext
                    .EnsureAccessAsync(existing.Value.ProjectId, isWrite: false, PurchaseRequestPermissions.ViewPrice, cancellationToken)
                    .ConfigureAwait(false)).IsSuccess
                    && (await authorization.AuthorizeAsync(
                        httpContext.User, PurchaseRequestPermissions.ViewPrice).ConfigureAwait(false)).Succeeded;
                var result = await service.SubmitAsync(id, actorId, includePrices, cancellationToken)
                    .ConfigureAwait(false);
                return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
            })
            .RequireAuthorization(PurchaseRequestPermissions.Create)
            .WithName("SubmitPurchaseRequest")
            .WithSummary("Submit a draft to the Platform approvals engine")
            .WithDescription("Creates a pending approval instance and changes the request to submitted atomically.");

        group.MapPatch("/{id:guid}", async (
                HttpContext httpContext,
                IProjectContext projectContext,
                IAuthorizationService authorization,
                IPurchaseRequestService service,
                Guid id,
                UpdatePurchaseRequest request,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var existing = await service.GetAsync(id, includePrices: false, cancellationToken).ConfigureAwait(false);
                if (existing.IsFailure)
                {
                    return FromError(existing.Error);
                }

                var access = await projectContext
                    .EnsureAccessAsync(existing.Value.ProjectId, isWrite: true, PurchaseRequestPermissions.Create, cancellationToken)
                    .ConfigureAwait(false);
                if (access.IsFailure)
                {
                    return FromError(access.Error);
                }

                var includePrices = (await projectContext
                    .EnsureAccessAsync(existing.Value.ProjectId, isWrite: false, PurchaseRequestPermissions.ViewPrice, cancellationToken)
                    .ConfigureAwait(false)).IsSuccess
                    && (await authorization.AuthorizeAsync(
                        httpContext.User, PurchaseRequestPermissions.ViewPrice).ConfigureAwait(false)).Succeeded;
                var result = await service.UpdateAsync(id, actorId, request, includePrices, cancellationToken)
                    .ConfigureAwait(false);
                return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
            })
            .RequireAuthorization(PurchaseRequestPermissions.Create)
            .WithName("UpdatePurchaseRequest")
            .WithSummary("Update a draft purchase request")
            .WithDescription("Replaces header fields and lines of a draft request. Requires procurement.purchase_request.create.");

        group.MapPost("/{id:guid}/cancel", async (
                HttpContext httpContext,
                IProjectContext projectContext,
                IAuthorizationService authorization,
                IPurchaseRequestService service,
                Guid id,
                CancelPurchaseRequest request,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var existing = await service.GetAsync(id, includePrices: false, cancellationToken).ConfigureAwait(false);
                if (existing.IsFailure)
                {
                    return FromError(existing.Error);
                }

                var access = await projectContext
                    .EnsureAccessAsync(existing.Value.ProjectId, isWrite: true, PurchaseRequestPermissions.Create, cancellationToken)
                    .ConfigureAwait(false);
                if (access.IsFailure)
                {
                    return FromError(access.Error);
                }

                var includePrices = (await projectContext
                    .EnsureAccessAsync(existing.Value.ProjectId, isWrite: false, PurchaseRequestPermissions.ViewPrice, cancellationToken)
                    .ConfigureAwait(false)).IsSuccess
                    && (await authorization.AuthorizeAsync(httpContext.User, PurchaseRequestPermissions.ViewPrice).ConfigureAwait(false)).Succeeded;
                var result = await service.CancelAsync(id, actorId, request, includePrices, cancellationToken).ConfigureAwait(false);
                return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
            })
            .RequireAuthorization(PurchaseRequestPermissions.Create)
            .WithName("CancelPurchaseRequest")
            .WithSummary("Cancel a draft, submitted or approved purchase request with a reason")
            .WithDescription("Refuses cancellation when any line has an ordered quantity. Stores the required cancellation reason.");

        group.MapPost("/{id:guid}/lines/{lineId:guid}/clear-duplicate", async (
                HttpContext httpContext,
                IProjectContext projectContext,
                IAuthorizationService authorization,
                IPurchaseRequestService service,
                Guid id,
                Guid lineId,
                ClearPurchaseRequestDuplicate request,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var existing = await service.GetAsync(id, includePrices: false, cancellationToken).ConfigureAwait(false);
                if (existing.IsFailure)
                {
                    return FromError(existing.Error);
                }

                var access = await projectContext
                    .EnsureAccessAsync(existing.Value.ProjectId, isWrite: true, PurchaseRequestPermissions.Create, cancellationToken)
                    .ConfigureAwait(false);
                if (access.IsFailure)
                {
                    return FromError(access.Error);
                }

                var includePrices = (await projectContext
                    .EnsureAccessAsync(existing.Value.ProjectId, isWrite: false, PurchaseRequestPermissions.ViewPrice, cancellationToken)
                    .ConfigureAwait(false)).IsSuccess
                    && (await authorization.AuthorizeAsync(httpContext.User, PurchaseRequestPermissions.ViewPrice).ConfigureAwait(false)).Succeeded;
                var result = await service.ClearDuplicateAsync(id, lineId, actorId, request, includePrices, cancellationToken).ConfigureAwait(false);
                return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
            })
            .RequireAuthorization(PurchaseRequestPermissions.Create)
            .WithName("ClearPurchaseRequestDuplicateFlag")
            .WithSummary("Clear a duplicate flag on a purchase request line with a review note")
            .WithDescription("Requires a non-empty review note.");

        return endpoints;
    }

    private static IResult FromError(Construction.Kernel.Error error)
    {
        var (statusCode, problem) = error.ToProblemDetails();
        return Results.Json(problem, statusCode: statusCode, contentType: "application/problem+json");
    }

    private static PurchaseRequestDetails WithoutPrices(PurchaseRequestDetails details) => details with
    {
        EstimatedAmount = null,
        Lines = details.Lines.Select(line => line with { EstimatedUnitPrice = null }).ToArray()
    };

    private static bool TryGetActor(ClaimsPrincipal principal, out Guid actorId)
    {
        var claim = principal.FindFirst(ClaimTypes.NameIdentifier) ?? principal.FindFirst("sub");
        return Guid.TryParse(claim?.Value, out actorId) && actorId != Guid.Empty;
    }
}
