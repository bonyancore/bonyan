using Construction.Modules;
using Construction.Procurement.Contracts;
using Construction.Procurement.Core.Application.Ports;
using Construction.Web.Errors;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Construction.Procurement.Api;

public static class SupplierEndpoints
{
    public static IEndpointRouteBuilder MapSupplierEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/procurement/suppliers")
            .WithTags("Procurement Suppliers")
            .WithMetadata(new ModuleCodeEndpointMetadata("procurement"));

        group.MapGet("", async (
                string? status,
                string? q,
                ISupplierProfileService service,
                CancellationToken cancellationToken) =>
            {
                var result = await service.ListAsync(status, q, cancellationToken).ConfigureAwait(false);
                return result.IsSuccess
                    ? Results.Ok(result.Value)
                    : FromError(result.Error);
            })
            .RequireAuthorization(SupplierPermissions.View)
            .WithName("ListProcurementSuppliers")
            .WithSummary("List supplier profiles")
            .WithDescription("Filters the tenant's supplier profiles by status and party name or number.");

        group.MapGet("/{partyId:guid}/profile", async (
                Guid partyId,
                ISupplierProfileService service,
                CancellationToken cancellationToken) =>
            {
                var result = await service.GetAsync(partyId, cancellationToken).ConfigureAwait(false);
                return result.IsSuccess
                    ? Results.Ok(result.Value)
                    : FromError(result.Error);
            })
            .RequireAuthorization(SupplierPermissions.View)
            .WithName("GetSupplierProfile")
            .WithSummary("Read a supplier profile");

        group.MapPatch("/{partyId:guid}/profile", async (
                Guid partyId,
                UpdateSupplierProfile? request,
                ISupplierProfileService service,
                CancellationToken cancellationToken) =>
            {
                var result = await service.UpdateAsync(partyId, request, cancellationToken).ConfigureAwait(false);
                return result.IsSuccess
                    ? Results.Ok(result.Value)
                    : FromError(result.Error);
            })
            .RequireAuthorization(SupplierPermissions.Manage)
            .WithName("UpdateSupplierProfile")
            .WithSummary("Update Procurement-owned supplier profile fields");

        group.MapPost("/{partyId:guid}/status", async (
                HttpContext http,
                IAuthorizationService authorization,
                Guid partyId,
                ChangeSupplierStatus? request,
                ISupplierProfileService service,
                CancellationToken cancellationToken) =>
            {
                var status = request?.Status?.Trim().ToLowerInvariant();
                if (status == "on_hold")
                {
                    var mayOverride = await authorization.AuthorizeAsync(
                        http.User, SupplierPermissions.OverrideStatus).ConfigureAwait(false);
                    if (!mayOverride.Succeeded)
                    {
                        return Results.Forbid();
                    }
                }

                var result = await service.ChangeStatusAsync(partyId, request, cancellationToken)
                    .ConfigureAwait(false);
                return result.IsSuccess
                    ? Results.Ok(result.Value)
                    : FromError(result.Error);
            })
            .RequireAuthorization(SupplierPermissions.Manage)
            .WithName("ChangeSupplierStatus")
            .WithSummary("Approve, hold, block, or unblock a supplier")
            .WithDescription("Approval is stored in Procurement. Hold, block, and unblock are executed by Core; Procurement updates its supplier projection and reconciles it from Core events.");

        return endpoints;
    }

    private static IResult FromError(Construction.Kernel.Error error)
    {
        var (statusCode, problem) = error.ToProblemDetails();
        return Results.Json(problem, statusCode: statusCode, contentType: "application/problem+json");
    }
}
