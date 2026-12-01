using System.Security.Claims;
using Construction.Modules;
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

        group.MapPost("", async (
                HttpContext httpContext,
                IAuthorizationService authorization,
                IPurchaseRequestService service,
                CreatePurchaseRequest request,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var result = await service.CreateAsync(actorId, request, cancellationToken)
                    .ConfigureAwait(false);
                if (result.IsFailure)
                {
                    return FromError(result.Error);
                }

                var includePrices = (await authorization.AuthorizeAsync(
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
                IAuthorizationService authorization,
                IPurchaseRequestService service,
                Guid id,
                CancellationToken cancellationToken) =>
            {
                var includePrices = (await authorization.AuthorizeAsync(
                    httpContext.User, PurchaseRequestPermissions.ViewPrice).ConfigureAwait(false)).Succeeded;
                var result = await service.GetAsync(id, includePrices, cancellationToken).ConfigureAwait(false);
                return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
            })
            .RequireAuthorization(PurchaseRequestPermissions.View)
            .WithName("GetPurchaseRequest")
            .WithSummary("Read a purchase request and its item lines")
            .WithDescription("Estimated prices are returned only when the caller has procurement.price.view.");

        group.MapPost("/{id:guid}/submit", async (
                HttpContext httpContext,
                IAuthorizationService authorization,
                IPurchaseRequestService service,
                Guid id,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var includePrices = (await authorization.AuthorizeAsync(
                    httpContext.User, PurchaseRequestPermissions.ViewPrice).ConfigureAwait(false)).Succeeded;
                var result = await service.SubmitAsync(id, actorId, includePrices, cancellationToken)
                    .ConfigureAwait(false);
                return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
            })
            .RequireAuthorization(PurchaseRequestPermissions.Create)
            .WithName("SubmitPurchaseRequest")
            .WithSummary("Submit a draft to the Platform approvals engine")
            .WithDescription("Creates a pending approval instance and changes the request to submitted atomically.");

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
