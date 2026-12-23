using Construction.Contracts.Contracts;
using Construction.Contracts.Contracts.Dtos;
using Construction.Contracts.Core.Application;
using Construction.Web.Idempotency;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace Construction.Contracts.Api;

public static class GuaranteeEndpoints
{
    public static IEndpointRouteBuilder MapGuaranteeEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/guarantees")
            .WithTags("Guarantees");

        group.MapGet("", async (
                HttpContext httpContext,
                IGuaranteeService service,
                IAuthorizationService authorizationService,
                [FromQuery(Name = "filter[contractId]")] Guid? contractId,
                [FromQuery(Name = "filter[status]")] string? status,
                [FromQuery(Name = "filter[guaranteeType]")] string? guaranteeType,
                [FromQuery(Name = "filter[expiryDate][lte]")] DateOnly? expiryDateLte,
                CancellationToken ct) =>
            {
                if (!ContractsApiIfMatch.TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var includeAmounts = await ContractsApiIfMatch
                    .CanViewAmountsAsync(httpContext, authorizationService)
                    .ConfigureAwait(false);

                var result = await service.ListAsync(
                        actorId,
                        contractId,
                        status,
                        guaranteeType,
                        expiryDateLte,
                        includeAmounts,
                        ct)
                    .ConfigureAwait(false);

                return result.IsSuccess ? Results.Ok(result.Value) : ContractsApiIfMatch.FromError(result.Error);
            })
            .RequireAuthorization(ContractsPermissions.GuaranteeView)
            .WithName("ListGuarantees")
            .WithSummary("List contract guarantees filtered by contract, status, type, or expiry date");

        group.MapGet("/{id:guid}", async (
                HttpContext httpContext,
                IGuaranteeService service,
                IAuthorizationService authorizationService,
                Guid id,
                CancellationToken ct) =>
            {
                if (!ContractsApiIfMatch.TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var includeAmounts = await ContractsApiIfMatch
                    .CanViewAmountsAsync(httpContext, authorizationService)
                    .ConfigureAwait(false);

                var result = await service.GetAsync(id, actorId, includeAmounts, ct).ConfigureAwait(false);
                return result.IsSuccess
                    ? ContractsApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion)
                    : ContractsApiIfMatch.FromError(result.Error);
            })
            .RequireAuthorization(ContractsPermissions.GuaranteeView)
            .WithName("GetGuarantee")
            .WithSummary("Read a bank guarantee letter by id");

        group.MapPost("", async (
                HttpContext httpContext,
                IGuaranteeService service,
                IAuthorizationService authorizationService,
                CreateGuaranteeRequest request,
                CancellationToken ct) =>
            {
                if (!ContractsApiIfMatch.TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var includeAmounts = await ContractsApiIfMatch
                    .CanViewAmountsAsync(httpContext, authorizationService)
                    .ConfigureAwait(false);

                var result = await service.CreateAsync(actorId, request, includeAmounts, ct)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? ContractsApiIfMatch.CreatedWithETag(
                        httpContext,
                        $"/api/v1/guarantees/{result.Value.Id}",
                        result.Value,
                        result.Value.RowVersion)
                    : ContractsApiIfMatch.FromError(result.Error);
            })
            .RequireAuthorization(ContractsPermissions.GuaranteeManage)
            .WithMetadata(IdempotencyMetadata.Optional)
            .WithName("CreateGuarantee")
            .WithSummary("Register a bank guarantee letter on a contract");

        group.MapPatch("/{id:guid}", async (
                HttpContext httpContext,
                IGuaranteeService service,
                IAuthorizationService authorizationService,
                Guid id,
                UpdateGuaranteeRequest request,
                CancellationToken ct) =>
            {
                if (!ContractsApiIfMatch.TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var currentRowVersion = await service.GetRowVersionAsync(id, ct).ConfigureAwait(false);
                if (currentRowVersion is null)
                {
                    return ContractsApiIfMatch.FromError(Construction.Kernel.Error.NotFound(
                        ContractsErrorCodes.GuaranteeNotFound,
                        ContractsErrorCodes.English(ContractsErrorCodes.GuaranteeNotFound)));
                }

                var matchErr = ContractsApiIfMatch.ValidateIfMatch(httpContext, currentRowVersion.Value);
                if (matchErr is not null)
                {
                    return matchErr;
                }

                var includeAmounts = await ContractsApiIfMatch
                    .CanViewAmountsAsync(httpContext, authorizationService)
                    .ConfigureAwait(false);

                var result = await service.UpdateAsync(id, actorId, currentRowVersion.Value, request, includeAmounts, ct)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? ContractsApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion)
                    : ContractsApiIfMatch.FromError(result.Error);
            })
            .RequireAuthorization(ContractsPermissions.GuaranteeManage)
            .WithName("UpdateGuarantee")
            .WithSummary("Edit an active or expiring guarantee with If-Match");

        group.MapPost("/{id:guid}/renew", async (
                HttpContext httpContext,
                IGuaranteeService service,
                IAuthorizationService authorizationService,
                Guid id,
                RenewGuaranteeRequest request,
                CancellationToken ct) =>
            {
                if (!ContractsApiIfMatch.TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var includeAmounts = await ContractsApiIfMatch
                    .CanViewAmountsAsync(httpContext, authorizationService)
                    .ConfigureAwait(false);

                var result = await service.RenewAsync(id, actorId, request, includeAmounts, ct)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? ContractsApiIfMatch.CreatedWithETag(
                        httpContext,
                        $"/api/v1/guarantees/{result.Value.Id}",
                        result.Value,
                        result.Value.RowVersion)
                    : ContractsApiIfMatch.FromError(result.Error);
            })
            .RequireAuthorization(ContractsPermissions.GuaranteeManage)
            .WithName("RenewGuarantee")
            .WithSummary("Renew an active or expiring guarantee, creating a new linked active guarantee");

        group.MapPost("/{id:guid}/release", async (
                HttpContext httpContext,
                IGuaranteeService service,
                IAuthorizationService authorizationService,
                Guid id,
                ReleaseGuaranteeRequest request,
                CancellationToken ct) =>
            {
                if (!ContractsApiIfMatch.TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var includeAmounts = await ContractsApiIfMatch
                    .CanViewAmountsAsync(httpContext, authorizationService)
                    .ConfigureAwait(false);

                var result = await service.ReleaseAsync(id, actorId, request, includeAmounts, ct)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? ContractsApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion)
                    : ContractsApiIfMatch.FromError(result.Error);
            })
            .RequireAuthorization(ContractsPermissions.GuaranteeManage)
            .WithName("ReleaseGuarantee")
            .WithSummary("Release a guarantee with client release letter (requires a different user from creator)");

        group.MapPost("/{id:guid}/call", async (
                HttpContext httpContext,
                IGuaranteeService service,
                IAuthorizationService authorizationService,
                Guid id,
                CallGuaranteeRequest request,
                CancellationToken ct) =>
            {
                if (!ContractsApiIfMatch.TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var includeAmounts = await ContractsApiIfMatch
                    .CanViewAmountsAsync(httpContext, authorizationService)
                    .ConfigureAwait(false);

                var result = await service.CallAsync(id, actorId, request, includeAmounts, ct)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? ContractsApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion)
                    : ContractsApiIfMatch.FromError(result.Error);
            })
            .RequireAuthorization(ContractsPermissions.GuaranteeManage)
            .WithName("CallGuarantee")
            .WithSummary("Record a bank notice call on an active guarantee");

        return endpoints;
    }
}
