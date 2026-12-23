using Construction.Contracts.Contracts;
using Construction.Contracts.Contracts.Dtos;
using Construction.Contracts.Core.Application;
using Construction.Web.Idempotency;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Construction.Contracts.Api;

public static class MeasurementEndpoints
{
    public static IEndpointRouteBuilder MapMeasurementEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var contractGroup = endpoints.MapGroup("/api/v1/contracts/{contractId:guid}/measurement-sheets")
            .WithTags("Measurement Sheets");

        contractGroup.MapGet("", async (
                HttpContext httpContext,
                IMeasurementService service,
                Guid contractId,
                CancellationToken ct) =>
            {
                if (!ContractsApiIfMatch.TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var result = await service.ListByContractAsync(actorId, contractId, ct).ConfigureAwait(false);
                return result.IsSuccess ? Results.Ok(result.Value) : ContractsApiIfMatch.FromError(result.Error);
            })
            .RequireAuthorization(ContractsPermissions.MeasurementView)
            .WithName("ListMeasurementSheets")
            .WithSummary("List measurement sheets for a contract");

        contractGroup.MapPost("", async (
                HttpContext httpContext,
                IMeasurementService service,
                Guid contractId,
                CreateMeasurementSheetRequest request,
                CancellationToken ct) =>
            {
                if (!ContractsApiIfMatch.TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var result = await service.CreateAsync(contractId, actorId, request, ct).ConfigureAwait(false);
                return result.IsSuccess
                    ? ContractsApiIfMatch.CreatedWithETag(
                        httpContext,
                        $"/api/v1/measurement-sheets/{result.Value.Id}/lines",
                        result.Value,
                        result.Value.RowVersion)
                    : ContractsApiIfMatch.FromError(result.Error);
            })
            .RequireAuthorization(ContractsPermissions.MeasurementEdit)
            .WithMetadata(IdempotencyMetadata.Optional)
            .WithName("CreateMeasurementSheet")
            .WithSummary("Create a measurement sheet for a contract period");

        var sheetGroup = endpoints.MapGroup("/api/v1/measurement-sheets/{sheetId:guid}")
            .WithTags("Measurement Sheets");

        sheetGroup.MapGet("/lines", async (
                HttpContext httpContext,
                IMeasurementService service,
                Guid sheetId,
                bool? overBoqOnly,
                CancellationToken ct) =>
            {
                if (!ContractsApiIfMatch.TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var result = await service.GetLinesAsync(actorId, sheetId, overBoqOnly ?? false, ct).ConfigureAwait(false);
                return result.IsSuccess ? Results.Ok(result.Value) : ContractsApiIfMatch.FromError(result.Error);
            })
            .RequireAuthorization(ContractsPermissions.MeasurementView)
            .WithName("ListMeasurementSheetLines")
            .WithSummary("List measurement lines for a measurement sheet");

        sheetGroup.MapPatch("/lines/{lineId:guid}", async (
                HttpContext httpContext,
                IMeasurementService service,
                IAuthorizationService authorizationService,
                Guid sheetId,
                Guid lineId,
                UpdateMeasurementLineRequest request,
                CancellationToken ct) =>
            {
                if (!ContractsApiIfMatch.TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var existingLines = await service.GetLinesAsync(actorId, sheetId, false, ct).ConfigureAwait(false);
                if (existingLines.IsFailure)
                {
                    return ContractsApiIfMatch.FromError(existingLines.Error);
                }

                var existing = existingLines.Value.FirstOrDefault(l => l.Id == lineId);
                if (existing is not null)
                {
                    var matchErr = ContractsApiIfMatch.ValidateIfMatch(httpContext, existing.RowVersion);
                    if (matchErr is not null)
                    {
                        return matchErr;
                    }
                }

                var canCorrect = (await authorizationService
                    .AuthorizeAsync(httpContext.User, ContractsPermissions.MeasurementCorrect)
                    .ConfigureAwait(false)).Succeeded;

                var result = await service.UpdateLineAsync(sheetId, lineId, actorId, request, canCorrect, ct)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? ContractsApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion)
                    : ContractsApiIfMatch.FromError(result.Error);
            })
            .RequireAuthorization(ContractsPermissions.MeasurementEdit)
            .WithName("UpdateMeasurementSheetLine")
            .WithSummary("Update current quantity or negative correction on a measurement sheet line");

        sheetGroup.MapPost("/apply-suggestions", async (
                HttpContext httpContext,
                IMeasurementService service,
                Guid sheetId,
                ApplySuggestionsRequest? request,
                CancellationToken ct) =>
            {
                if (!ContractsApiIfMatch.TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var result = await service.ApplySuggestionsAsync(sheetId, actorId, request, ct).ConfigureAwait(false);
                return result.IsSuccess ? Results.Ok(result.Value) : ContractsApiIfMatch.FromError(result.Error);
            })
            .RequireAuthorization(ContractsPermissions.MeasurementEdit)
            .WithMetadata(IdempotencyMetadata.Optional)
            .WithName("ApplyMeasurementSuggestions")
            .WithSummary("Copy suggested verified quantities into unedited measurement lines");

        sheetGroup.MapPost("/lines/{lineId:guid}/verify", async (
                HttpContext httpContext,
                IMeasurementService service,
                Guid sheetId,
                Guid lineId,
                CancellationToken ct) =>
            {
                if (!ContractsApiIfMatch.TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var result = await service.VerifyLineAsync(sheetId, lineId, actorId, ct).ConfigureAwait(false);
                return result.IsSuccess
                    ? ContractsApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion)
                    : ContractsApiIfMatch.FromError(result.Error);
            })
            .RequireAuthorization(ContractsPermissions.MeasurementVerify)
            .WithMetadata(IdempotencyMetadata.Optional)
            .WithName("VerifyMeasurementSheetLine")
            .WithSummary("Site-verify a single measurement sheet line against verified executed-quantity facts");

        sheetGroup.MapPost("/verify", async (
                HttpContext httpContext,
                IMeasurementService service,
                Guid sheetId,
                VerifyMeasurementSheetRequest? request,
                CancellationToken ct) =>
            {
                if (!ContractsApiIfMatch.TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var result = await service.VerifyAsync(sheetId, actorId, request, ct).ConfigureAwait(false);
                return result.IsSuccess
                    ? ContractsApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion)
                    : ContractsApiIfMatch.FromError(result.Error);
            })
            .RequireAuthorization(ContractsPermissions.MeasurementVerify)
            .WithMetadata(IdempotencyMetadata.Optional)
            .WithName("VerifyMeasurementSheet")
            .WithSummary("Verify a draft measurement sheet");

        sheetGroup.MapPost("/reopen", async (
                HttpContext httpContext,
                IMeasurementService service,
                Guid sheetId,
                CancellationToken ct) =>
            {
                if (!ContractsApiIfMatch.TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var result = await service.ReopenAsync(sheetId, actorId, ct).ConfigureAwait(false);
                return result.IsSuccess
                    ? ContractsApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion)
                    : ContractsApiIfMatch.FromError(result.Error);
            })
            .RequireAuthorization(ContractsPermissions.MeasurementEdit)
            .WithMetadata(IdempotencyMetadata.Optional)
            .WithName("ReopenMeasurementSheet")
            .WithSummary("Reopen a verified measurement sheet back to draft");

        sheetGroup.MapGet("/revisions", async (
                HttpContext httpContext,
                IMeasurementService service,
                Guid sheetId,
                CancellationToken ct) =>
            {
                if (!ContractsApiIfMatch.TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var result = await service.GetRevisionsAsync(actorId, sheetId, ct).ConfigureAwait(false);
                return result.IsSuccess ? Results.Ok(result.Value) : ContractsApiIfMatch.FromError(result.Error);
            })
            .RequireAuthorization(ContractsPermissions.MeasurementView)
            .WithName("ListMeasurementSheetRevisions")
            .WithSummary("List revision history for a measurement sheet");

        return endpoints;
    }
}
