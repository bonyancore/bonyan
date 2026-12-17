using Construction.Contracts.Contracts;
using Construction.Contracts.Contracts.Dtos;
using Construction.Contracts.Core.Application;
using Construction.Web.Idempotency;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Construction.Contracts.Api;

public static class BoqEndpoints
{
    public static RouteGroupBuilder MapBoqEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/contracts/{contractId:guid}")
            .WithTags("Contract BOQ");

        group.MapGet("/boq-items", async (
                HttpContext httpContext,
                IBoqService service,
                IAuthorizationService authorizationService,
                Guid contractId,
                string? view,
                CancellationToken ct) =>
            {
                if (!ContractsApiIfMatch.TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var includeAmounts = await ContractsApiIfMatch
                    .CanViewAmountsAsync(httpContext, authorizationService)
                    .ConfigureAwait(false);

                if (string.Equals(view, "tree", StringComparison.OrdinalIgnoreCase))
                {
                    var treeResult = await service.ListTreeAsync(actorId, contractId, includeAmounts, ct).ConfigureAwait(false);
                    return treeResult.IsSuccess
                        ? Results.Ok(treeResult.Value)
                        : ContractsApiIfMatch.FromError(treeResult.Error);
                }

                var flatResult = await service.ListFlatAsync(actorId, contractId, includeAmounts, ct).ConfigureAwait(false);
                return flatResult.IsSuccess
                    ? Results.Ok(flatResult.Value)
                    : ContractsApiIfMatch.FromError(flatResult.Error);
            })
            .RequireAuthorization(ContractsPermissions.BoqView)
            .WithName("ListContractBoq")
            .WithSummary("List BOQ items for a contract (flat or tree)");

        group.MapGet("/boq-mapping-gaps", async (
                HttpContext httpContext,
                IBoqService service,
                IAuthorizationService authorizationService,
                Guid contractId,
                CancellationToken ct) =>
            {
                if (!ContractsApiIfMatch.TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var includeAmounts = await ContractsApiIfMatch
                    .CanViewAmountsAsync(httpContext, authorizationService)
                    .ConfigureAwait(false);

                var result = await service.GetMappingGapsAsync(actorId, contractId, includeAmounts, ct).ConfigureAwait(false);
                return result.IsSuccess ? Results.Ok(result.Value) : ContractsApiIfMatch.FromError(result.Error);
            })
            .RequireAuthorization(ContractsPermissions.BoqView)
            .WithName("GetContractBoqMappingGaps")
            .WithSummary("List BOQ items missing work-package mappings and project work packages without BOQ");

        group.MapPost("/boq-items", async (
                HttpContext httpContext,
                IBoqService service,
                IAuthorizationService authorizationService,
                Guid contractId,
                CreateBoqItemRequest request,
                CancellationToken ct) =>
            {
                if (!ContractsApiIfMatch.TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var includeAmounts = await ContractsApiIfMatch
                    .CanViewAmountsAsync(httpContext, authorizationService)
                    .ConfigureAwait(false);

                var result = await service.CreateItemAsync(contractId, actorId, request, includeAmounts, ct)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? ContractsApiIfMatch.CreatedWithETag(
                        httpContext,
                        $"/api/v1/contracts/{contractId}/boq-items/{result.Value.Id}",
                        result.Value,
                        result.Value.RowVersion)
                    : ContractsApiIfMatch.FromError(result.Error);
            })
            .RequireAuthorization(ContractsPermissions.BoqManage)
            .WithMetadata(IdempotencyMetadata.Optional)
            .WithName("CreateBoqItem")
            .WithSummary("Create a BOQ group or leaf item on a draft contract");

        group.MapPatch("/boq-items/{itemId:guid}", async (
                HttpContext httpContext,
                IBoqService service,
                IAuthorizationService authorizationService,
                Guid contractId,
                Guid itemId,
                UpdateBoqItemRequest request,
                CancellationToken ct) =>
            {
                if (!ContractsApiIfMatch.TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var includeAmounts = await ContractsApiIfMatch
                    .CanViewAmountsAsync(httpContext, authorizationService)
                    .ConfigureAwait(false);

                var result = await service.UpdateItemAsync(contractId, itemId, actorId, request, includeAmounts, ct)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? ContractsApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion)
                    : ContractsApiIfMatch.FromError(result.Error);
            })
            .RequireAuthorization(ContractsPermissions.BoqManage)
            .WithName("UpdateBoqItem")
            .WithSummary("Update a BOQ item on a draft contract");

        group.MapDelete("/boq-items/{itemId:guid}", async (
                HttpContext httpContext,
                IBoqService service,
                Guid contractId,
                Guid itemId,
                CancellationToken ct) =>
            {
                if (!ContractsApiIfMatch.TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var result = await service.DeleteItemAsync(contractId, itemId, actorId, ct).ConfigureAwait(false);
                return result.IsSuccess ? Results.NoContent() : ContractsApiIfMatch.FromError(result.Error);
            })
            .RequireAuthorization(ContractsPermissions.BoqManage)
            .WithName("DeleteBoqItem")
            .WithSummary("Soft-delete a BOQ item on a draft contract");

        group.MapPost("/boq-imports", async (
                HttpContext httpContext,
                IBoqImportService service,
                Guid contractId,
                IFormFile file,
                CancellationToken ct) =>
            {
                if (!ContractsApiIfMatch.TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                await using var stream = file.OpenReadStream();
                var result = await service
                    .UploadAsync(contractId, actorId, file.FileName, file.ContentType, stream, ct)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? Results.Created($"/api/v1/contracts/{contractId}/boq-imports/{result.Value.Id}/preview", result.Value)
                    : ContractsApiIfMatch.FromError(result.Error);
            })
            .RequireAuthorization(ContractsPermissions.BoqImport)
            .DisableAntiforgery()
            .WithName("UploadBoqImport")
            .WithSummary("Upload an Excel/CSV BOQ file for 3-step import");

        group.MapGet("/boq-imports/{batchId:guid}/preview", async (
                HttpContext httpContext,
                IBoqImportService service,
                IAuthorizationService authorizationService,
                Guid contractId,
                Guid batchId,
                CancellationToken ct) =>
            {
                if (!ContractsApiIfMatch.TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var includeAmounts = await ContractsApiIfMatch
                    .CanViewAmountsAsync(httpContext, authorizationService)
                    .ConfigureAwait(false);

                var result = await service.PreviewAsync(actorId, contractId, batchId, includeAmounts, ct)
                    .ConfigureAwait(false);
                return result.IsSuccess ? Results.Ok(result.Value) : ContractsApiIfMatch.FromError(result.Error);
            })
            .RequireAuthorization(ContractsPermissions.BoqImport)
            .WithName("PreviewBoqImport")
            .WithSummary("Preview parsed BOQ import rows, hierarchy, and validation issues");

        group.MapPost("/boq-imports/{batchId:guid}/commit", async (
                HttpContext httpContext,
                IBoqImportService service,
                IAuthorizationService authorizationService,
                Guid contractId,
                Guid batchId,
                CommitBoqImportRequest? request,
                CancellationToken ct) =>
            {
                if (!ContractsApiIfMatch.TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var includeAmounts = await ContractsApiIfMatch
                    .CanViewAmountsAsync(httpContext, authorizationService)
                    .ConfigureAwait(false);

                var result = await service.CommitAsync(contractId, batchId, actorId, request, includeAmounts, ct)
                    .ConfigureAwait(false);

                return result.IsSuccess ? Results.Ok(result.Value) : ContractsApiIfMatch.FromError(result.Error);
            })
            .RequireAuthorization(ContractsPermissions.BoqImport)
            .WithMetadata(IdempotencyMetadata.Optional)
            .WithName("CommitBoqImport")
            .WithSummary("Commit a validated BOQ import batch into the draft contract");

        return group;
    }
}
