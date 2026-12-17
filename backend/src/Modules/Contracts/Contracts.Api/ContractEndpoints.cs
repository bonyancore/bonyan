using Construction.Contracts.Contracts;
using Construction.Contracts.Contracts.Dtos;
using Construction.Contracts.Core.Application;
using Construction.Web.Idempotency;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Construction.Contracts.Api;

public static class ContractEndpoints
{
    public static RouteGroupBuilder MapContractEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/contracts")
            .WithTags("Client Contracts");

        group.MapGet("", async (
                HttpContext httpContext,
                IContractService service,
                IAuthorizationService authorizationService,
                Guid? projectId,
                string? status,
                CancellationToken ct) =>
            {
                if (!ContractsApiIfMatch.TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var includeAmounts = await ContractsApiIfMatch
                    .CanViewAmountsAsync(httpContext, authorizationService)
                    .ConfigureAwait(false);

                var result = await service.ListAsync(actorId, projectId, status, includeAmounts, ct).ConfigureAwait(false);
                return result.IsSuccess ? Results.Ok(result.Value) : ContractsApiIfMatch.FromError(result.Error);
            })
            .RequireAuthorization(ContractsPermissions.ContractView)
            .WithName("ListContracts")
            .WithSummary("List client contracts visible to the caller");

        group.MapGet("/{id:guid}", async (
                HttpContext httpContext,
                IContractService service,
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

                var result = await service.GetAsync(actorId, id, includeAmounts, ct).ConfigureAwait(false);
                return result.IsSuccess
                    ? ContractsApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion)
                    : ContractsApiIfMatch.FromError(result.Error);
            })
            .RequireAuthorization(ContractsPermissions.ContractView)
            .WithName("GetContract")
            .WithSummary("Get a client contract with versions");

        group.MapGet("/{id:guid}/versions", async (
                HttpContext httpContext,
                IContractService service,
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

                var result = await service.ListVersionsAsync(actorId, id, includeAmounts, ct).ConfigureAwait(false);
                return result.IsSuccess ? Results.Ok(result.Value) : ContractsApiIfMatch.FromError(result.Error);
            })
            .RequireAuthorization(ContractsPermissions.ContractView)
            .WithName("ListContractVersions")
            .WithSummary("List versions of a client contract");

        group.MapPost("", async (
                HttpContext httpContext,
                IContractService service,
                IAuthorizationService authorizationService,
                CreateContractRequest request,
                CancellationToken ct) =>
            {
                if (!ContractsApiIfMatch.TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var includeAmounts = await ContractsApiIfMatch
                    .CanViewAmountsAsync(httpContext, authorizationService)
                    .ConfigureAwait(false);

                var result = await service.CreateAsync(actorId, request, includeAmounts, ct).ConfigureAwait(false);
                return result.IsSuccess
                    ? ContractsApiIfMatch.CreatedWithETag(
                        httpContext,
                        $"/api/v1/contracts/{result.Value.Id}",
                        result.Value,
                        result.Value.RowVersion)
                    : ContractsApiIfMatch.FromError(result.Error);
            })
            .RequireAuthorization(ContractsPermissions.ContractCreate)
            .WithMetadata(IdempotencyMetadata.Optional)
            .WithName("CreateContract")
            .WithSummary("Create a draft client contract");

        group.MapPatch("/{id:guid}", async (
                HttpContext httpContext,
                IContractService service,
                IAuthorizationService authorizationService,
                Guid id,
                UpdateContractHeaderRequest request,
                CancellationToken ct) =>
            {
                if (!ContractsApiIfMatch.TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var includeAmounts = await ContractsApiIfMatch
                    .CanViewAmountsAsync(httpContext, authorizationService)
                    .ConfigureAwait(false);

                var current = await service.GetAsync(actorId, id, includeAmounts, ct).ConfigureAwait(false);
                if (current.IsFailure)
                {
                    return ContractsApiIfMatch.FromError(current.Error);
                }

                if (ContractsApiIfMatch.ValidateIfMatch(httpContext, current.Value.RowVersion) is { } mismatch)
                {
                    return mismatch;
                }

                var result = await service.UpdateHeaderAsync(id, actorId, request, includeAmounts, ct).ConfigureAwait(false);
                return result.IsSuccess
                    ? ContractsApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion)
                    : ContractsApiIfMatch.FromError(result.Error);
            })
            .RequireAuthorization(ContractsPermissions.ContractUpdate)
            .WithName("UpdateContractHeader")
            .WithSummary("Update draft client contract header");

        group.MapPut("/{id:guid}/versions/{versionId:guid}", async (
                HttpContext httpContext,
                IContractService service,
                IAuthorizationService authorizationService,
                Guid id,
                Guid versionId,
                UpdateContractVersionRequest request,
                CancellationToken ct) =>
            {
                if (!ContractsApiIfMatch.TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var includeAmounts = await ContractsApiIfMatch
                    .CanViewAmountsAsync(httpContext, authorizationService)
                    .ConfigureAwait(false);

                var versionsResult = await service.ListVersionsAsync(actorId, id, includeAmounts, ct).ConfigureAwait(false);
                if (versionsResult.IsFailure)
                {
                    return ContractsApiIfMatch.FromError(versionsResult.Error);
                }

                var targetVersion = versionsResult.Value.FirstOrDefault(v => v.Id == versionId);
                if (targetVersion is not null
                    && ContractsApiIfMatch.ValidateIfMatch(httpContext, targetVersion.RowVersion) is { } mismatch)
                {
                    return mismatch;
                }

                var result = await service.UpdateVersionAsync(id, versionId, actorId, request, includeAmounts, ct)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? ContractsApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion)
                    : ContractsApiIfMatch.FromError(result.Error);
            })
            .RequireAuthorization(ContractsPermissions.ContractUpdate)
            .WithName("UpdateContractVersion")
            .WithSummary("Update draft commercial terms version");

        group.MapPost("/{id:guid}/sign", async (
                HttpContext httpContext,
                IContractService service,
                IAuthorizationService authorizationService,
                Guid id,
                SignContractRequest? request,
                CancellationToken ct) =>
            {
                if (!ContractsApiIfMatch.TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var includeAmounts = await ContractsApiIfMatch
                    .CanViewAmountsAsync(httpContext, authorizationService)
                    .ConfigureAwait(false);

                var current = await service.GetAsync(actorId, id, includeAmounts, ct).ConfigureAwait(false);
                if (current.IsFailure)
                {
                    return ContractsApiIfMatch.FromError(current.Error);
                }

                if (ContractsApiIfMatch.ValidateIfMatch(httpContext, current.Value.RowVersion) is { } mismatch)
                {
                    return mismatch;
                }

                var result = await service.SignAsync(id, actorId, request, includeAmounts, ct).ConfigureAwait(false);
                return result.IsSuccess
                    ? ContractsApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion)
                    : ContractsApiIfMatch.FromError(result.Error);
            })
            .RequireAuthorization(ContractsPermissions.ContractSign)
            .WithMetadata(IdempotencyMetadata.Optional)
            .WithName("SignContract")
            .WithSummary("Sign a draft client contract");

        group.MapPost("/{id:guid}/versions", async (
                HttpContext httpContext,
                IContractService service,
                IAuthorizationService authorizationService,
                Guid id,
                StartAmendmentRequest? request,
                CancellationToken ct) =>
            {
                if (!ContractsApiIfMatch.TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var includeAmounts = await ContractsApiIfMatch
                    .CanViewAmountsAsync(httpContext, authorizationService)
                    .ConfigureAwait(false);

                var result = await service.StartAmendmentAsync(id, actorId, request, includeAmounts, ct)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? ContractsApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion)
                    : ContractsApiIfMatch.FromError(result.Error);
            })
            .RequireAuthorization(ContractsPermissions.ContractAmend)
            .WithMetadata(IdempotencyMetadata.Optional)
            .WithName("StartContractAmendment")
            .WithSummary("Create a draft amendment version on a signed/active contract");

        group.MapPost("/{id:guid}/versions/{versionId:guid}/sign", async (
                HttpContext httpContext,
                IContractService service,
                IAuthorizationService authorizationService,
                Guid id,
                Guid versionId,
                SignContractRequest? request,
                CancellationToken ct) =>
            {
                if (!ContractsApiIfMatch.TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var includeAmounts = await ContractsApiIfMatch
                    .CanViewAmountsAsync(httpContext, authorizationService)
                    .ConfigureAwait(false);

                var current = await service.GetAsync(actorId, id, includeAmounts, ct).ConfigureAwait(false);
                if (current.IsFailure)
                {
                    return ContractsApiIfMatch.FromError(current.Error);
                }

                if (ContractsApiIfMatch.ValidateIfMatch(httpContext, current.Value.RowVersion) is { } mismatch)
                {
                    return mismatch;
                }

                var result = await service.SignAmendmentAsync(id, versionId, actorId, request, includeAmounts, ct)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? ContractsApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion)
                    : ContractsApiIfMatch.FromError(result.Error);
            })
            .RequireAuthorization(ContractsPermissions.ContractAmend)
            .WithMetadata(IdempotencyMetadata.Optional)
            .WithName("SignContractAmendment")
            .WithSummary("Sign a draft contract amendment version and promote it to current");

        group.MapPost("/{id:guid}/start", async (
                HttpContext httpContext,
                IContractService service,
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

                var result = await service.StartAsync(id, actorId, includeAmounts, ct).ConfigureAwait(false);
                return result.IsSuccess
                    ? ContractsApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion)
                    : ContractsApiIfMatch.FromError(result.Error);
            })
            .RequireAuthorization(ContractsPermissions.ContractUpdate)
            .WithMetadata(IdempotencyMetadata.Optional)
            .WithName("StartContract")
            .WithSummary("Start a signed contract (signed -> active)");

        group.MapPost("/{id:guid}/resume", async (
                HttpContext httpContext,
                IContractService service,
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

                var result = await service.ResumeAsync(id, actorId, includeAmounts, ct).ConfigureAwait(false);
                return result.IsSuccess
                    ? ContractsApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion)
                    : ContractsApiIfMatch.FromError(result.Error);
            })
            .RequireAuthorization(ContractsPermissions.ContractUpdate)
            .WithMetadata(IdempotencyMetadata.Optional)
            .WithName("ResumeContract")
            .WithSummary("Resume a suspended contract (suspended -> active)");

        group.MapPost("/{id:guid}/suspend", async (
                HttpContext httpContext,
                IContractService service,
                IAuthorizationService authorizationService,
                Guid id,
                ContractActionRequest? request,
                CancellationToken ct) =>
            {
                if (!ContractsApiIfMatch.TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var includeAmounts = await ContractsApiIfMatch
                    .CanViewAmountsAsync(httpContext, authorizationService)
                    .ConfigureAwait(false);

                var result = await service.SuspendAsync(id, actorId, request, includeAmounts, ct).ConfigureAwait(false);
                return result.IsSuccess
                    ? ContractsApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion)
                    : ContractsApiIfMatch.FromError(result.Error);
            })
            .RequireAuthorization(ContractsPermissions.ContractUpdate)
            .WithMetadata(IdempotencyMetadata.Optional)
            .WithName("SuspendContract")
            .WithSummary("Suspend an active contract");

        group.MapPost("/{id:guid}/complete", async (
                HttpContext httpContext,
                IContractService service,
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

                var result = await service.CompleteAsync(id, actorId, includeAmounts, ct).ConfigureAwait(false);
                return result.IsSuccess
                    ? ContractsApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion)
                    : ContractsApiIfMatch.FromError(result.Error);
            })
            .RequireAuthorization(ContractsPermissions.ContractUpdate)
            .WithMetadata(IdempotencyMetadata.Optional)
            .WithName("CompleteContract")
            .WithSummary("Mark an active contract completed");

        group.MapPost("/{id:guid}/terminate", async (
                HttpContext httpContext,
                IContractService service,
                IAuthorizationService authorizationService,
                Guid id,
                ContractActionRequest request,
                CancellationToken ct) =>
            {
                if (!ContractsApiIfMatch.TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var includeAmounts = await ContractsApiIfMatch
                    .CanViewAmountsAsync(httpContext, authorizationService)
                    .ConfigureAwait(false);

                var result = await service.TerminateAsync(id, actorId, request, includeAmounts, ct)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? ContractsApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion)
                    : ContractsApiIfMatch.FromError(result.Error);
            })
            .RequireAuthorization(ContractsPermissions.ContractTerminate)
            .WithMetadata(IdempotencyMetadata.Optional)
            .WithName("TerminateContract")
            .WithSummary("Terminate a contract");

        group.MapPost("/{id:guid}/close", async (
                HttpContext httpContext,
                IContractService service,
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

                var result = await service.CloseAsync(id, actorId, includeAmounts, ct).ConfigureAwait(false);
                return result.IsSuccess
                    ? ContractsApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion)
                    : ContractsApiIfMatch.FromError(result.Error);
            })
            .RequireAuthorization(ContractsPermissions.ContractUpdate)
            .WithMetadata(IdempotencyMetadata.Optional)
            .WithName("CloseContract")
            .WithSummary("Close a completed or terminated contract");

        return group;
    }
}
