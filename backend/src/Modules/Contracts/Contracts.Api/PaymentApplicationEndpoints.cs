using Construction.Contracts.Contracts;
using Construction.Contracts.Contracts.Dtos;
using Construction.Contracts.Core.Application;
using Construction.Web.Idempotency;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Construction.Contracts.Api;

public static class PaymentApplicationEndpoints
{
    public static IEndpointRouteBuilder MapPaymentApplicationEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var contractApps = endpoints.MapGroup("/api/v1/contracts/{contractId:guid}/payment-applications")
            .WithTags("Payment Applications");

        contractApps.MapGet("", async (
                HttpContext httpContext,
                IPaymentApplicationService service,
                IAuthorizationService authorizationService,
                Guid contractId,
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

                var result = await service.ListAsync(actorId, contractId, null, status, includeAmounts, ct)
                    .ConfigureAwait(false);

                return result.IsSuccess ? Results.Ok(result.Value) : ContractsApiIfMatch.FromError(result.Error);
            })
            .RequireAuthorization(ContractsPermissions.PaymentApplicationView)
            .WithName("ListContractPaymentApplications")
            .WithSummary("List payment applications for a contract");

        contractApps.MapPost("", async (
                HttpContext httpContext,
                IPaymentApplicationService service,
                IAuthorizationService authorizationService,
                Guid contractId,
                CreatePaymentApplicationRequest request,
                CancellationToken ct) =>
            {
                if (!ContractsApiIfMatch.TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var includeAmounts = await ContractsApiIfMatch
                    .CanViewAmountsAsync(httpContext, authorizationService)
                    .ConfigureAwait(false);

                var canSkipSequence = (await authorizationService
                    .AuthorizeAsync(httpContext.User, ContractsPermissions.PaymentApplicationSkipSequence)
                    .ConfigureAwait(false)).Succeeded;

                var result = await service.CreateAsync(contractId, actorId, request, canSkipSequence, includeAmounts, ct)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? ContractsApiIfMatch.CreatedWithETag(
                        httpContext,
                        $"/api/v1/payment-applications/{result.Value.Id}",
                        result.Value,
                        result.Value.RowVersion)
                    : ContractsApiIfMatch.FromError(result.Error);
            })
            .RequireAuthorization(ContractsPermissions.PaymentApplicationCreate)
            .WithMetadata(IdempotencyMetadata.Optional)
            .WithName("CreatePaymentApplication")
            .WithSummary("Create a draft payment application from a verified measurement sheet");

        var rootApps = endpoints.MapGroup("/api/v1/payment-applications")
            .WithTags("Payment Applications");

        rootApps.MapGet("", async (
                HttpContext httpContext,
                IPaymentApplicationService service,
                IAuthorizationService authorizationService,
                Guid? contractId,
                Guid? projectId,
                string? status,
                string? search,
                int page = 1,
                int pageSize = 25,
                CancellationToken ct = default) =>
            {
                if (!ContractsApiIfMatch.TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                if (page < 1 || pageSize is < 1 or > 100)
                {
                    return Results.ValidationProblem(new Dictionary<string, string[]>
                    {
                        ["page"] = ["page must be at least 1."],
                        ["pageSize"] = ["pageSize must be between 1 and 100."]
                    });
                }

                var includeAmounts = await ContractsApiIfMatch
                    .CanViewAmountsAsync(httpContext, authorizationService)
                    .ConfigureAwait(false);

                var result = await service.SearchAsync(
                        actorId, contractId, projectId, status, search, page, pageSize, includeAmounts, ct)
                    .ConfigureAwait(false);

                return result.IsSuccess ? Results.Ok(result.Value) : ContractsApiIfMatch.FromError(result.Error);
            })
            .RequireAuthorization(ContractsPermissions.PaymentApplicationView)
            .WithName("ListPaymentApplications")
            .WithSummary("List payment applications across accessible projects");

        rootApps.MapGet("/{applicationId:guid}", async (
                HttpContext httpContext,
                IPaymentApplicationService service,
                IAuthorizationService authorizationService,
                Guid applicationId,
                string? expand,
                CancellationToken ct) =>
            {
                if (!ContractsApiIfMatch.TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var includeAmounts = await ContractsApiIfMatch
                    .CanViewAmountsAsync(httpContext, authorizationService)
                    .ConfigureAwait(false);

                var includeDetails = string.IsNullOrWhiteSpace(expand)
                    || expand.Contains("lines", StringComparison.OrdinalIgnoreCase)
                    || expand.Contains("deductions", StringComparison.OrdinalIgnoreCase)
                    || expand.Contains("certificate", StringComparison.OrdinalIgnoreCase);

                var result = await service.GetAsync(actorId, applicationId, includeAmounts, includeDetails, ct)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? ContractsApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion)
                    : ContractsApiIfMatch.FromError(result.Error);
            })
            .RequireAuthorization(ContractsPermissions.PaymentApplicationView)
            .WithName("GetPaymentApplication")
            .WithSummary("Get payment application detail");

        rootApps.MapPatch("/{applicationId:guid}", async (
                HttpContext httpContext,
                IPaymentApplicationService service,
                IAuthorizationService authorizationService,
                Guid applicationId,
                UpdatePaymentApplicationHeaderRequest request,
                CancellationToken ct) =>
            {
                if (!ContractsApiIfMatch.TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var existing = await service.GetAsync(actorId, applicationId, false, false, ct).ConfigureAwait(false);
                if (existing.IsFailure)
                {
                    return ContractsApiIfMatch.FromError(existing.Error);
                }

                var matchErr = ContractsApiIfMatch.ValidateIfMatch(httpContext, existing.Value.RowVersion);
                if (matchErr is not null)
                {
                    return matchErr;
                }

                var includeAmounts = await ContractsApiIfMatch
                    .CanViewAmountsAsync(httpContext, authorizationService)
                    .ConfigureAwait(false);

                var result = await service.UpdateHeaderAsync(applicationId, actorId, request, includeAmounts, ct)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? ContractsApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion)
                    : ContractsApiIfMatch.FromError(result.Error);
            })
            .RequireAuthorization(ContractsPermissions.PaymentApplicationUpdate)
            .WithName("UpdatePaymentApplicationHeader")
            .WithSummary("Update draft payment application header fields");

        rootApps.MapPut("/{applicationId:guid}/deductions", async (
                HttpContext httpContext,
                IPaymentApplicationService service,
                IAuthorizationService authorizationService,
                Guid applicationId,
                ReplaceDeductionsRequest request,
                CancellationToken ct) =>
            {
                if (!ContractsApiIfMatch.TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var existing = await service.GetAsync(actorId, applicationId, false, false, ct).ConfigureAwait(false);
                if (existing.IsFailure)
                {
                    return ContractsApiIfMatch.FromError(existing.Error);
                }

                var matchErr = ContractsApiIfMatch.ValidateIfMatch(httpContext, existing.Value.RowVersion);
                if (matchErr is not null)
                {
                    return matchErr;
                }

                var includeAmounts = await ContractsApiIfMatch
                    .CanViewAmountsAsync(httpContext, authorizationService)
                    .ConfigureAwait(false);

                var result = await service.ReplaceDeductionsAsync(applicationId, actorId, request, includeAmounts, ct)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? ContractsApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion)
                    : ContractsApiIfMatch.FromError(result.Error);
            })
            .RequireAuthorization(ContractsPermissions.PaymentApplicationUpdate)
            .WithName("ReplacePaymentApplicationDeductions")
            .WithSummary("Replace deductions and recalculate a draft payment application");

        rootApps.MapPost("/{applicationId:guid}/recalculate", async (
                HttpContext httpContext,
                IPaymentApplicationService service,
                IAuthorizationService authorizationService,
                Guid applicationId,
                CancellationToken ct) =>
            {
                if (!ContractsApiIfMatch.TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var existing = await service.GetAsync(actorId, applicationId, false, false, ct).ConfigureAwait(false);
                if (existing.IsFailure)
                {
                    return ContractsApiIfMatch.FromError(existing.Error);
                }

                var matchErr = ContractsApiIfMatch.ValidateIfMatch(httpContext, existing.Value.RowVersion);
                if (matchErr is not null)
                {
                    return matchErr;
                }

                var includeAmounts = await ContractsApiIfMatch
                    .CanViewAmountsAsync(httpContext, authorizationService)
                    .ConfigureAwait(false);

                var result = await service.RecalculateAsync(applicationId, actorId, includeAmounts, ct)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? ContractsApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion)
                    : ContractsApiIfMatch.FromError(result.Error);
            })
            .RequireAuthorization(ContractsPermissions.PaymentApplicationUpdate)
            .WithMetadata(IdempotencyMetadata.Optional)
            .WithName("RecalculatePaymentApplication")
            .WithSummary("Recalculate a draft payment application from current sheet & terms");

        rootApps.MapGet("/{applicationId:guid}/readiness", async (
                HttpContext httpContext,
                IPaymentApplicationService service,
                Guid applicationId,
                CancellationToken ct) =>
            {
                if (!ContractsApiIfMatch.TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var result = await service.CheckReadinessAsync(actorId, applicationId, ct).ConfigureAwait(false);
                return result.IsSuccess ? Results.Ok(result.Value) : ContractsApiIfMatch.FromError(result.Error);
            })
            .RequireAuthorization(ContractsPermissions.PaymentApplicationView)
            .WithName("CheckPaymentApplicationReadiness")
            .WithSummary("Check whether a payment application is ready for review/submission");

        rootApps.MapPost("/{applicationId:guid}/request-review", async (
                HttpContext httpContext,
                IPaymentApplicationService service,
                IAuthorizationService authorizationService,
                Guid applicationId,
                RequestReviewRequest? request,
                CancellationToken ct) =>
            {
                if (!ContractsApiIfMatch.TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var includeAmounts = await ContractsApiIfMatch
                    .CanViewAmountsAsync(httpContext, authorizationService)
                    .ConfigureAwait(false);

                var result = await service.RequestReviewAsync(applicationId, actorId, request, includeAmounts, ct)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? ContractsApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion)
                    : ContractsApiIfMatch.FromError(result.Error);
            })
            .RequireAuthorization(ContractsPermissions.PaymentApplicationUpdate)
            .WithMetadata(IdempotencyMetadata.Optional)
            .WithName("RequestPaymentApplicationReview")
            .WithSummary("Submit a draft payment application for internal approval review");

        rootApps.MapPost("/{applicationId:guid}/approve-review", async (
                HttpContext httpContext,
                IPaymentApplicationService service,
                IAuthorizationService authorizationService,
                Guid applicationId,
                ReviewDecisionRequest? request,
                CancellationToken ct) =>
            {
                if (!ContractsApiIfMatch.TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var includeAmounts = await ContractsApiIfMatch
                    .CanViewAmountsAsync(httpContext, authorizationService)
                    .ConfigureAwait(false);

                var result = await service.ApproveReviewAsync(applicationId, actorId, request, includeAmounts, ct)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? ContractsApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion)
                    : ContractsApiIfMatch.FromError(result.Error);
            })
            .RequireAuthorization(ContractsPermissions.PaymentApplicationReview)
            .WithMetadata(IdempotencyMetadata.Optional)
            .WithName("ApprovePaymentApplicationReview")
            .WithSummary("Approve internal review of a pending_review payment application");

        rootApps.MapPost("/{applicationId:guid}/reject-review", async (
                HttpContext httpContext,
                IPaymentApplicationService service,
                IAuthorizationService authorizationService,
                Guid applicationId,
                ReviewDecisionRequest? request,
                CancellationToken ct) =>
            {
                if (!ContractsApiIfMatch.TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var includeAmounts = await ContractsApiIfMatch
                    .CanViewAmountsAsync(httpContext, authorizationService)
                    .ConfigureAwait(false);

                var result = await service.RejectReviewAsync(applicationId, actorId, request, includeAmounts, ct)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? ContractsApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion)
                    : ContractsApiIfMatch.FromError(result.Error);
            })
            .RequireAuthorization(ContractsPermissions.PaymentApplicationReview)
            .WithMetadata(IdempotencyMetadata.Optional)
            .WithName("RejectPaymentApplicationReview")
            .WithSummary("Reject internal review of a pending_review payment application back to draft");

        rootApps.MapPost("/{applicationId:guid}/submit", async (
                HttpContext httpContext,
                IPaymentApplicationService service,
                IAuthorizationService authorizationService,
                Guid applicationId,
                SubmitPaymentApplicationRequest request,
                CancellationToken ct) =>
            {
                if (!ContractsApiIfMatch.TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var includeAmounts = await ContractsApiIfMatch
                    .CanViewAmountsAsync(httpContext, authorizationService)
                    .ConfigureAwait(false);

                var result = await service.SubmitAsync(applicationId, actorId, request, includeAmounts, ct)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? ContractsApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion)
                    : ContractsApiIfMatch.FromError(result.Error);
            })
            .RequireAuthorization(ContractsPermissions.PaymentApplicationSubmit)
            .WithMetadata(IdempotencyMetadata.Optional)
            .WithName("SubmitPaymentApplication")
            .WithSummary("Submit a reviewed payment application to the client");

        rootApps.MapPost("/{applicationId:guid}/return", async (
                HttpContext httpContext,
                IPaymentApplicationService service,
                IAuthorizationService authorizationService,
                Guid applicationId,
                ReturnPaymentApplicationRequest request,
                CancellationToken ct) =>
            {
                if (!ContractsApiIfMatch.TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var includeAmounts = await ContractsApiIfMatch
                    .CanViewAmountsAsync(httpContext, authorizationService)
                    .ConfigureAwait(false);

                var result = await service.ReturnAsync(applicationId, actorId, request, includeAmounts, ct)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? ContractsApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion)
                    : ContractsApiIfMatch.FromError(result.Error);
            })
            .RequireAuthorization(ContractsPermissions.PaymentApplicationSubmit)
            .WithMetadata(IdempotencyMetadata.Optional)
            .WithName("ReturnPaymentApplication")
            .WithSummary("Record client return of a submitted payment application");

        rootApps.MapPost("/{applicationId:guid}/revise", async (
                HttpContext httpContext,
                IPaymentApplicationService service,
                IAuthorizationService authorizationService,
                Guid applicationId,
                RevisePaymentApplicationRequest? request,
                CancellationToken ct) =>
            {
                if (!ContractsApiIfMatch.TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var includeAmounts = await ContractsApiIfMatch
                    .CanViewAmountsAsync(httpContext, authorizationService)
                    .ConfigureAwait(false);

                var result = await service.ReviseAsync(applicationId, actorId, request, includeAmounts, ct)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? ContractsApiIfMatch.CreatedWithETag(
                        httpContext,
                        $"/api/v1/payment-applications/{result.Value.Id}",
                        result.Value,
                        result.Value.RowVersion)
                    : ContractsApiIfMatch.FromError(result.Error);
            })
            .RequireAuthorization(ContractsPermissions.PaymentApplicationCreate)
            .WithMetadata(IdempotencyMetadata.Optional)
            .WithName("RevisePaymentApplication")
            .WithSummary("Create a new draft revision of a returned payment application");

        rootApps.MapPost("/{applicationId:guid}/cancel", async (
                HttpContext httpContext,
                IPaymentApplicationService service,
                IAuthorizationService authorizationService,
                Guid applicationId,
                CancelPaymentApplicationRequest? request,
                CancellationToken ct) =>
            {
                if (!ContractsApiIfMatch.TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var includeAmounts = await ContractsApiIfMatch
                    .CanViewAmountsAsync(httpContext, authorizationService)
                    .ConfigureAwait(false);

                var result = await service.CancelAsync(applicationId, actorId, request, includeAmounts, ct)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? ContractsApiIfMatch.OkWithETag(httpContext, result.Value, result.Value.RowVersion)
                    : ContractsApiIfMatch.FromError(result.Error);
            })
            .RequireAuthorization(ContractsPermissions.PaymentApplicationUpdate)
            .WithMetadata(IdempotencyMetadata.Optional)
            .WithName("CancelPaymentApplication")
            .WithSummary("Cancel a draft, pending_review, or reviewed payment application");

        rootApps.MapPost("/{applicationId:guid}/record-certification", async (
                HttpContext httpContext,
                IPaymentApplicationService service,
                IAuthorizationService authorizationService,
                Guid applicationId,
                RecordCertificationRequest request,
                CancellationToken ct) =>
            {
                if (!ContractsApiIfMatch.TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var includeAmounts = await ContractsApiIfMatch
                    .CanViewAmountsAsync(httpContext, authorizationService)
                    .ConfigureAwait(false);

                var result = await service.RecordCertificationAsync(applicationId, actorId, request, includeAmounts, ct)
                    .ConfigureAwait(false);

                return result.IsSuccess
                    ? Results.Created($"/api/v1/certificates/{result.Value.Id}", result.Value)
                    : ContractsApiIfMatch.FromError(result.Error);
            })
            .RequireAuthorization(ContractsPermissions.PaymentApplicationRecordCertification)
            .WithMetadata(IdempotencyMetadata.Optional)
            .WithName("RecordPaymentCertificate")
            .WithSummary("Record client certification and variances for a submitted payment application");

        endpoints.MapGet("/api/v1/certificates/{certificateId:guid}", async (
                HttpContext httpContext,
                IPaymentApplicationService service,
                IAuthorizationService authorizationService,
                Guid certificateId,
                CancellationToken ct) =>
            {
                if (!ContractsApiIfMatch.TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var includeAmounts = await ContractsApiIfMatch
                    .CanViewAmountsAsync(httpContext, authorizationService)
                    .ConfigureAwait(false);

                var result = await service.GetCertificateAsync(actorId, certificateId, includeAmounts, ct)
                    .ConfigureAwait(false);

                return result.IsSuccess ? Results.Ok(result.Value) : ContractsApiIfMatch.FromError(result.Error);
            })
            .WithTags("Payment Applications")
            .RequireAuthorization(ContractsPermissions.PaymentApplicationView)
            .WithName("GetPaymentCertificate")
            .WithSummary("Get a recorded payment certificate and its itemized differences");

        rootApps.MapGet("/{applicationId:guid}/history", async (
                HttpContext httpContext,
                IPaymentApplicationService service,
                Guid applicationId,
                CancellationToken ct) =>
            {
                if (!ContractsApiIfMatch.TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var result = await service.GetHistoryAsync(actorId, applicationId, ct).ConfigureAwait(false);
                return result.IsSuccess ? Results.Ok(result.Value) : ContractsApiIfMatch.FromError(result.Error);
            })
            .RequireAuthorization(ContractsPermissions.PaymentApplicationView)
            .WithName("ListPaymentApplicationHistory")
            .WithSummary("List history for a payment application");

        return endpoints;
    }
}
