using Construction.Contracts.Contracts;
using Construction.Contracts.Contracts.Dtos;
using Construction.Contracts.Core.Application;
using Construction.Web.Idempotency;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Construction.Contracts.Api;

public static class RetentionEndpoints
{
    public static IEndpointRouteBuilder MapRetentionEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/v1/contracts/{id:guid}/retention", async (
                HttpContext httpContext,
                IRetentionService service,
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

                var result = await service.GetSummaryAsync(id, actorId, includeAmounts, ct).ConfigureAwait(false);
                return result.IsSuccess ? Results.Ok(result.Value) : ContractsApiIfMatch.FromError(result.Error);
            })
            .RequireAuthorization(ContractsPermissions.RetentionView)
            .WithTags("Retention")
            .WithName("GetContractRetention")
            .WithSummary("Get contract retention schedule, ledger balances, and release gate states");

        endpoints.MapGet("/api/v1/contracts/{id:guid}/retention/ledger", async (
                HttpContext httpContext,
                IRetentionService service,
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

                var result = await service.GetLedgerAsync(id, actorId, includeAmounts, ct).ConfigureAwait(false);
                return result.IsSuccess ? Results.Ok(result.Value) : ContractsApiIfMatch.FromError(result.Error);
            })
            .RequireAuthorization(ContractsPermissions.RetentionView)
            .WithTags("Retention")
            .WithName("GetContractRetentionLedger")
            .WithSummary("List retention ledger entries for a contract");

        endpoints.MapPost("/api/v1/contracts/{id:guid}/retention-releases", async (
                HttpContext httpContext,
                IRetentionService service,
                IAuthorizationService authorizationService,
                Guid id,
                RequestRetentionReleaseRequest request,
                CancellationToken ct) =>
            {
                if (!ContractsApiIfMatch.TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var includeAmounts = await ContractsApiIfMatch
                    .CanViewAmountsAsync(httpContext, authorizationService)
                    .ConfigureAwait(false);

                var result = await service.RequestReleaseAsync(id, actorId, request, includeAmounts, ct)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? ContractsApiIfMatch.CreatedWithETag(
                        httpContext,
                        $"/api/v1/retention-releases/{result.Value.Id}",
                        result.Value,
                        result.Value.RowVersion)
                    : ContractsApiIfMatch.FromError(result.Error);
            })
            .RequireAuthorization(ContractsPermissions.RetentionRequestRelease)
            .WithMetadata(IdempotencyMetadata.Optional)
            .WithTags("Retention")
            .WithName("RequestRetentionRelease")
            .WithSummary("Request a staged retention release");

        var releases = endpoints.MapGroup("/api/v1/retention-releases")
            .WithTags("Retention");

        releases.MapPost("/{id:guid}/approve", async (
                HttpContext httpContext,
                IRetentionService service,
                IAuthorizationService authorizationService,
                Guid id,
                ApproveRetentionReleaseRequest? request,
                CancellationToken ct) =>
            {
                if (!ContractsApiIfMatch.TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var includeAmounts = await ContractsApiIfMatch
                    .CanViewAmountsAsync(httpContext, authorizationService)
                    .ConfigureAwait(false);

                var result = await service.ApproveAsync(
                        id,
                        actorId,
                        request ?? new ApproveRetentionReleaseRequest(),
                        includeAmounts,
                        ct)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? ContractsApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion)
                    : ContractsApiIfMatch.FromError(result.Error);
            })
            .RequireAuthorization(ContractsPermissions.RetentionApproveRelease)
            .WithName("ApproveRetentionRelease")
            .WithSummary("Approve a retention release request");

        releases.MapPost("/{id:guid}/reject", async (
                HttpContext httpContext,
                IRetentionService service,
                IAuthorizationService authorizationService,
                Guid id,
                RetentionDecisionReasonRequest request,
                CancellationToken ct) =>
            {
                if (!ContractsApiIfMatch.TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var includeAmounts = await ContractsApiIfMatch
                    .CanViewAmountsAsync(httpContext, authorizationService)
                    .ConfigureAwait(false);

                var result = await service.RejectAsync(id, actorId, request, includeAmounts, ct)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? ContractsApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion)
                    : ContractsApiIfMatch.FromError(result.Error);
            })
            .RequireAuthorization(ContractsPermissions.RetentionApproveRelease)
            .WithName("RejectRetentionRelease")
            .WithSummary("Reject a retention release request");

        releases.MapPost("/{id:guid}/cancel", async (
                HttpContext httpContext,
                IRetentionService service,
                IAuthorizationService authorizationService,
                Guid id,
                RetentionDecisionReasonRequest request,
                CancellationToken ct) =>
            {
                if (!ContractsApiIfMatch.TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var includeAmounts = await ContractsApiIfMatch
                    .CanViewAmountsAsync(httpContext, authorizationService)
                    .ConfigureAwait(false);

                var result = await service.CancelAsync(id, actorId, request, includeAmounts, ct)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? ContractsApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion)
                    : ContractsApiIfMatch.FromError(result.Error);
            })
            .RequireAuthorization(ContractsPermissions.RetentionApproveRelease)
            .WithName("CancelRetentionRelease")
            .WithSummary("Cancel a retention release request");

        return endpoints;
    }
}
