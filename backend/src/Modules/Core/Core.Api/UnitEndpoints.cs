using System.Security.Claims;
using Construction.Core.Contracts;
using Construction.Core.Contracts.Dtos;
using Construction.Core.Core.Application.Ports;
using Construction.Modules;
using Construction.Web.Errors;
using Construction.Web.ETag;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Construction.Core.Api;

public static class UnitEndpoints
{
    public static IEndpointRouteBuilder MapUnitEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/core/units")
            .WithTags("Core Units")
            .WithMetadata(new ModuleCodeEndpointMetadata("core"));

        // GET /api/v1/core/units?dimension=&isActive=
        group.MapGet("", async (
                IUnitService service,
                string? dimension,
                bool? isActive,
                CancellationToken cancellationToken) =>
            {
                var result = await service.ListAsync(dimension, isActive, cancellationToken)
                    .ConfigureAwait(false);
                return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.UnitView)
            .WithName("ListUnits")
            .WithSummary("List units of measure")
            .WithDescription("Returns the tenant's unit catalogue, optionally filtered by dimension and active state. Requires core.unit.view.");

        // POST /api/v1/core/units
        group.MapPost("", async (
                HttpContext httpContext,
                IUnitService service,
                CreateUnitRequest request,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var result = await service.CreateAsync(actorId, request, cancellationToken)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? CoreApiIfMatch.CreatedWithETag(
                        httpContext,
                        $"/api/v1/core/units/{result.Value.Id}",
                        result.Value,
                        result.Value.RowVersion)
                    : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.UnitManage)
            .WithName("CreateUnit")
            .WithSummary("Create a unit of measure")
            .WithDescription("Adds a tenant unit. System units are seeded by GLD-201 and cannot be created or edited through the API. Requires core.unit.manage.");

        // POST /api/v1/core/units/convert - calculator
        group.MapPost("/convert", async (
                IUnitService service,
                ConvertRequest request,
                CancellationToken cancellationToken) =>
            {
                var result = await service.ConvertAsync(request, cancellationToken)
                    .ConfigureAwait(false);
                return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.UnitView)
            .WithName("ConvertUnit")
            .WithSummary("Convert a quantity between units")
            .WithDescription("Resolves a conversion following BR-COR-02: direct row, inverse row, shared base factor, then two hops. Requires core.unit.view.");

        // GET /api/v1/core/units/{id}
        group.MapGet("/{id:guid}", async (
                HttpContext httpContext,
                IUnitService service,
                Guid id,
                CancellationToken cancellationToken) =>
            {
                var result = await service.GetAsync(id, cancellationToken).ConfigureAwait(false);
                return result.IsSuccess
                    ? CoreApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion)
                    : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.UnitView)
            .WithName("GetUnit")
            .WithSummary("Get a unit of measure")
            .WithDescription("Retrieves a single unit by ID. Requires core.unit.view.");

        // PATCH /api/v1/core/units/{id}
        group.MapPatch("/{id:guid}", async (
                HttpContext httpContext,
                IUnitService service,
                IIfMatchAccessor ifMatch,
                Guid id,
                UpdateUnitRequest request,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                if (!CoreApiIfMatch.TryValidate(ifMatch, out var expectedRowVersion, out var ifMatchError))
                {
                    return ifMatchError!;
                }

                var result = await service.UpdateAsync(id, actorId, request, expectedRowVersion, cancellationToken)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? CoreApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion)
                    : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.UnitManage)
            .WithIfMatchRequired()
            .WithName("UpdateUnit")
            .WithSummary("Update a unit of measure")
            .WithDescription("Updates names, symbols and sort order. Requires core.unit.manage and If-Match.");

        // POST /api/v1/core/units/{id}/deactivate
        group.MapPost("/{id:guid}/deactivate", async (
                HttpContext httpContext,
                IUnitService service,
                IIfMatchAccessor ifMatch,
                Guid id,
                CancellationToken cancellationToken) =>
            {
                if (!CoreApiIfMatch.TryParseOptional(ifMatch, out var expectedRowVersion, out var ifMatchError))
                {
                    return ifMatchError!;
                }

                var result = await service.DeactivateAsync(id, expectedRowVersion, cancellationToken)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? CoreApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion)
                    : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.UnitManage)
            .WithName("DeactivateUnit")
            .WithSummary("Deactivate a unit of measure")
            .WithDescription("Retires a tenant unit. Fails for system units and for units still used by a work package or cost code. Requires core.unit.manage.");

        // POST /api/v1/core/units/{id}/reactivate
        group.MapPost("/{id:guid}/reactivate", async (
                HttpContext httpContext,
                IUnitService service,
                IIfMatchAccessor ifMatch,
                Guid id,
                CancellationToken cancellationToken) =>
            {
                if (!CoreApiIfMatch.TryParseOptional(ifMatch, out var expectedRowVersion, out var ifMatchError))
                {
                    return ifMatchError!;
                }

                var result = await service.ReactivateAsync(id, expectedRowVersion, cancellationToken)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? CoreApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion)
                    : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.UnitManage)
            .WithName("ReactivateUnit")
            .WithSummary("Reactivate a unit of measure")
            .WithDescription("Brings a retired tenant unit back into use. Requires core.unit.manage.");

        var conversionGroup = endpoints.MapGroup("/api/v1/core/unit-conversions")
            .WithTags("Core Units")
            .WithMetadata(new ModuleCodeEndpointMetadata("core"));

        // GET /api/v1/core/unit-conversions
        conversionGroup.MapGet("", async (
                IUnitService service,
                string? fromUnitCode,
                string? toUnitCode,
                Guid? materialId,
                CancellationToken cancellationToken) =>
            {
                var result = await service.ListConversionsAsync(
                        fromUnitCode, toUnitCode, materialId, cancellationToken)
                    .ConfigureAwait(false);
                return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.UnitView)
            .WithName("ListUnitConversions")
            .WithSummary("List unit conversions")
            .WithDescription("Returns conversion rows, optionally filtered by unit pair or material. Requires core.unit.view.");

        // POST /api/v1/core/unit-conversions
        conversionGroup.MapPost("", async (
                HttpContext httpContext,
                IUnitService service,
                CreateUnitConversionRequest request,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var result = await service.AddConversionAsync(actorId, request, cancellationToken)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? CoreApiIfMatch.CreatedWithETag(
                        httpContext,
                        $"/api/v1/core/unit-conversions/{result.Value.Id}",
                        result.Value,
                        result.Value.RowVersion)
                    : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.UnitManage)
            .WithName("CreateUnitConversion")
            .WithSummary("Add a unit conversion")
            .WithDescription("Adds a pack, density or cross conversion, optionally scoped to one material. Requires core.unit.manage.");

        // PATCH /api/v1/core/unit-conversions/{id}
        conversionGroup.MapPatch("/{id:guid}", async (
                HttpContext httpContext,
                IUnitService service,
                IIfMatchAccessor ifMatch,
                Guid id,
                UpdateUnitConversionRequest request,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                if (!CoreApiIfMatch.TryValidate(ifMatch, out var expectedRowVersion, out var ifMatchError))
                {
                    return ifMatchError!;
                }

                var result = await service.UpdateConversionAsync(
                        id, actorId, request, expectedRowVersion, cancellationToken)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? CoreApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion)
                    : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.UnitManage)
            .WithIfMatchRequired()
            .WithName("UpdateUnitConversion")
            .WithSummary("Update a unit conversion")
            .WithDescription("Updates the conversion factor and note. Requires core.unit.manage and If-Match.");

        // DELETE /api/v1/core/unit-conversions/{id}
        conversionGroup.MapDelete("/{id:guid}", async (
                IUnitService service,
                Guid id,
                CancellationToken cancellationToken) =>
            {
                var result = await service.DeleteConversionAsync(id, cancellationToken)
                    .ConfigureAwait(false);
                return result.IsSuccess ? Results.NoContent() : FromError(result.Error);
            })
            .RequireAuthorization(CorePermissions.UnitManage)
            .WithName("DeleteUnitConversion")
            .WithSummary("Delete a unit conversion")
            .WithDescription("Removes a conversion row. Requires core.unit.manage.");

        return endpoints;
    }

    private static IResult FromError(Construction.Kernel.Error error)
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
