using Construction.Contracts.Contracts;
using Construction.Contracts.Contracts.Dtos;
using Construction.Contracts.Core.Application;
using Construction.Web.ETag;
using Construction.Web.Idempotency;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace Construction.Contracts.Api;

public static class VariationEndpoints
{
    public static IEndpointRouteBuilder MapVariationEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/v1/contracts/{contractId:guid}/variations", async (
                HttpContext httpContext,
                IVariationService service,
                IAuthorizationService authorizationService,
                Guid contractId,
                [FromQuery(Name = "filter[status]")] string? status,
                CancellationToken ct) =>
            {
                if (!ContractsApiIfMatch.TryGetActor(httpContext.User, out var actorId))
                    return Results.Forbid();

                var includeAmounts = await ContractsApiIfMatch.CanViewAmountsAsync(httpContext, authorizationService).ConfigureAwait(false);
                var result = await service.ListAsync(actorId, contractId, status, includeAmounts, ct).ConfigureAwait(false);
                return result.IsSuccess ? Results.Ok(result.Value) : ContractsApiIfMatch.FromError(result.Error);
            })
            .WithTags("Variations")
            .RequireAuthorization(ContractsPermissions.VariationView)
            .WithName("ListContractVariations")
            .WithSummary("List variation orders for a contract with pending exposure and approved total");

        endpoints.MapPost("/api/v1/contracts/{contractId:guid}/variations", async (
                HttpContext httpContext,
                IVariationService service,
                IAuthorizationService authorizationService,
                Guid contractId,
                CreateVariationOrderRequest request,
                CancellationToken ct) =>
            {
                if (!ContractsApiIfMatch.TryGetActor(httpContext.User, out var actorId))
                    return Results.Forbid();

                var includeAmounts = await ContractsApiIfMatch.CanViewAmountsAsync(httpContext, authorizationService).ConfigureAwait(false);
                var result = await service.CreateAsync(actorId, contractId, request, includeAmounts, ct).ConfigureAwait(false);
                return result.IsSuccess
                    ? ContractsApiIfMatch.CreatedWithETag(httpContext, $"/api/v1/variations/{result.Value.Id}", result.Value, result.Value.RowVersion)
                    : ContractsApiIfMatch.FromError(result.Error);
            })
            .WithTags("Variations")
            .RequireAuthorization(ContractsPermissions.VariationManage)
            .WithMetadata(IdempotencyMetadata.Optional)
            .WithName("CreateContractVariation")
            .WithSummary("Register a draft variation order on a contract");

        var group = endpoints.MapGroup("/api/v1/variations")
            .WithTags("Variations");

        group.MapGet("", async (
                HttpContext httpContext,
                IVariationService service,
                IAuthorizationService authorizationService,
                [FromQuery] Guid? projectId,
                [FromQuery(Name = "filter[status]")] string? status,
                CancellationToken ct) =>
            {
                if (!ContractsApiIfMatch.TryGetActor(httpContext.User, out var actorId))
                    return Results.Forbid();

                var includeAmounts = await ContractsApiIfMatch.CanViewAmountsAsync(httpContext, authorizationService).ConfigureAwait(false);
                var result = await service.ListAllAsync(actorId, projectId, status, includeAmounts, ct).ConfigureAwait(false);
                return result.IsSuccess ? Results.Ok(result.Value) : ContractsApiIfMatch.FromError(result.Error);
            })
            .RequireAuthorization(ContractsPermissions.VariationView)
            .WithName("ListVariations")
            .WithSummary("List variation orders across accessible contracts");

        group.MapGet("/{id:guid}", async (
                HttpContext httpContext,
                IVariationService service,
                IAuthorizationService authorizationService,
                Guid id,
                CancellationToken ct) =>
            {
                if (!ContractsApiIfMatch.TryGetActor(httpContext.User, out var actorId))
                    return Results.Forbid();

                var includeAmounts = await ContractsApiIfMatch.CanViewAmountsAsync(httpContext, authorizationService).ConfigureAwait(false);
                var result = await service.GetAsync(actorId, id, includeAmounts, ct).ConfigureAwait(false);
                return result.IsSuccess
                    ? ContractsApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion)
                    : ContractsApiIfMatch.FromError(result.Error);
            })
            .RequireAuthorization(ContractsPermissions.VariationView)
            .WithName("GetVariation")
            .WithSummary("Get a single variation order by ID");

        group.MapPatch("/{id:guid}", async (
                HttpContext httpContext,
                IVariationService service,
                IAuthorizationService authorizationService,
                Guid id,
                UpdateVariationOrderRequest request,
                CancellationToken ct) =>
            {
                if (!ContractsApiIfMatch.TryGetActor(httpContext.User, out var actorId))
                    return Results.Forbid();

                if (!TryParseExpectedVersion(httpContext, out var expectedVersion, out var error))
                    return error!;

                var includeAmounts = await ContractsApiIfMatch.CanViewAmountsAsync(httpContext, authorizationService).ConfigureAwait(false);
                var result = await service.UpdateAsync(actorId, id, request, expectedVersion, includeAmounts, ct).ConfigureAwait(false);
                return result.IsSuccess
                    ? ContractsApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion)
                    : ContractsApiIfMatch.FromError(result.Error);
            })
            .RequireAuthorization(ContractsPermissions.VariationManage)
            .WithName("UpdateVariation")
            .WithSummary("Update a draft variation order");

        group.MapPost("/{id:guid}/submit", async (
                HttpContext httpContext,
                IVariationService service,
                IAuthorizationService authorizationService,
                Guid id,
                CancellationToken ct) =>
            {
                if (!ContractsApiIfMatch.TryGetActor(httpContext.User, out var actorId))
                    return Results.Forbid();

                if (!TryParseExpectedVersion(httpContext, out var expectedVersion, out var error))
                    return error!;

                var includeAmounts = await ContractsApiIfMatch.CanViewAmountsAsync(httpContext, authorizationService).ConfigureAwait(false);
                var result = await service.SubmitAsync(actorId, id, expectedVersion, includeAmounts, ct).ConfigureAwait(false);
                return result.IsSuccess
                    ? ContractsApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion)
                    : ContractsApiIfMatch.FromError(result.Error);
            })
            .RequireAuthorization(ContractsPermissions.VariationManage)
            .WithName("SubmitVariation")
            .WithSummary("Submit a draft variation order for approval");

        group.MapPost("/{id:guid}/approve", async (
                HttpContext httpContext,
                IVariationService service,
                IAuthorizationService authorizationService,
                Guid id,
                ApproveVariationOrderRequest request,
                CancellationToken ct) =>
            {
                if (!ContractsApiIfMatch.TryGetActor(httpContext.User, out var actorId))
                    return Results.Forbid();

                if (!TryParseExpectedVersion(httpContext, out var expectedVersion, out var error))
                    return error!;

                var includeAmounts = await ContractsApiIfMatch.CanViewAmountsAsync(httpContext, authorizationService).ConfigureAwait(false);
                var result = await service.ApproveAsync(actorId, id, request, expectedVersion, includeAmounts, ct).ConfigureAwait(false);
                return result.IsSuccess
                    ? ContractsApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion)
                    : ContractsApiIfMatch.FromError(result.Error);
            })
            .RequireAuthorization(ContractsPermissions.VariationApprove)
            .WithName("ApproveVariation")
            .WithSummary("Approve a submitted variation order and publish contracts.variation.approved.v1");

        group.MapPost("/{id:guid}/reject", async (
                HttpContext httpContext,
                IVariationService service,
                IAuthorizationService authorizationService,
                Guid id,
                RejectVariationOrderRequest request,
                CancellationToken ct) =>
            {
                if (!ContractsApiIfMatch.TryGetActor(httpContext.User, out var actorId))
                    return Results.Forbid();

                if (!TryParseExpectedVersion(httpContext, out var expectedVersion, out var error))
                    return error!;

                var includeAmounts = await ContractsApiIfMatch.CanViewAmountsAsync(httpContext, authorizationService).ConfigureAwait(false);
                var result = await service.RejectAsync(actorId, id, request, expectedVersion, includeAmounts, ct).ConfigureAwait(false);
                return result.IsSuccess
                    ? ContractsApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion)
                    : ContractsApiIfMatch.FromError(result.Error);
            })
            .RequireAuthorization(ContractsPermissions.VariationApprove)
            .WithName("RejectVariation")
            .WithSummary("Reject a submitted variation order with a mandatory reason");

        return endpoints;
    }

    private static bool TryParseExpectedVersion(HttpContext httpContext, out uint expectedVersion, out IResult? error)
    {
        expectedVersion = 0;
        if (!httpContext.Request.Headers.TryGetValue("If-Match", out var headerValues))
        {
            error = ContractsApiIfMatch.FromError(Construction.Kernel.Error.PreconditionRequired(
                "contracts.if_match_required",
                "If-Match header is required for this mutation."));
            return false;
        }

        var condition = ETagHelper.ParseIfMatch(headerValues);
        if (condition.IsMissing || condition.IsMalformed || condition.IsWildcard)
        {
            error = ContractsApiIfMatch.FromError(Construction.Kernel.Error.BadRequest(
                "contracts.if_match_invalid",
                condition.MalformedReason ?? "If-Match header is malformed."));
            return false;
        }

        var raw = headerValues.ToString().Trim().Trim('"');
        if (raw.StartsWith("W/", StringComparison.OrdinalIgnoreCase))
            raw = raw[2..].Trim().Trim('"');

        if (!uint.TryParse(raw, out expectedVersion))
        {
            error = ContractsApiIfMatch.FromError(Construction.Kernel.Error.BadRequest(
                "contracts.if_match_invalid",
                "If-Match header must contain a valid row version."));
            return false;
        }

        error = null;
        return true;
    }
}
