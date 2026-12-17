using System.Security.Claims;
using Construction.Kernel;
using Construction.Modules;
using Construction.Platform.Contracts.Identity;
using Construction.Procurement.Contracts;
using Construction.Procurement.Core.Application.Ports;
using Construction.Web.Errors;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Construction.Procurement.Api;

/// <summary>PRC-411 payment-batch endpoints: build, submit, release, execute, reverse and cancel.</summary>
public static class PaymentBatchEndpoints
{
    public static IEndpointRouteBuilder MapPaymentBatchEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/procurement/payment-batches")
            .WithTags("Procurement Payment Batches")
            .WithMetadata(new ModuleCodeEndpointMetadata("procurement"));

        group.MapGet("", async (IProjectContext projects, IPaymentBatchService service,
            Guid projectId, string? status, Guid? supplierId, Guid? purchaseOrderId, DateOnly? scheduledFrom,
            DateOnly? scheduledTo, int? page, int? pageSize, CancellationToken cancellationToken) =>
        {
            var access = await projects.EnsureAccessAsync(projectId, isWrite: false,
                PaymentBatchPermissions.View, cancellationToken).ConfigureAwait(false);
            if (access.IsFailure) return FromError(access.Error);
            var result = await service.ListAsync(projectId, status, supplierId, purchaseOrderId, scheduledFrom, scheduledTo,
                page ?? 1, pageSize ?? 50, cancellationToken).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
        })
        .RequireAuthorization(PaymentBatchPermissions.View)
        .WithName("ListPaymentBatches")
        .WithSummary("List project payment batches with optional schedule filters");

        group.MapPost("", async (
                HttpContext httpContext,
                IProjectContext projects,
                IPaymentBatchService service,
                CreatePaymentBatchRequest request,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                var access = await projects
                    .EnsureAccessAsync(request.ProjectId, isWrite: true, PaymentBatchPermissions.Create, cancellationToken)
                    .ConfigureAwait(false);
                if (access.IsFailure)
                {
                    return FromError(access.Error);
                }

                var result = await service.CreateAsync(actorId, request, cancellationToken).ConfigureAwait(false);
                return result.IsSuccess
                    ? Results.Created($"/api/v1/procurement/payment-batches/{result.Value.Id}", result.Value)
                    : FromError(result.Error);
            })
            .RequireAuthorization(PaymentBatchPermissions.Create)
            .WithName("CreatePaymentBatch")
            .WithSummary("Build a numbered payment batch from posted supplier invoices")
            .WithDescription("Allocates the PAY number and checks every invoice's unpaid balance before it stores the batch.");

        group.MapGet("/{id:guid}", async (
                IProjectContext projects,
                IPaymentBatchService service,
                Guid id,
                CancellationToken cancellationToken) =>
            {
                var result = await service.GetAsync(id, cancellationToken).ConfigureAwait(false);
                if (result.IsFailure)
                {
                    return FromError(result.Error);
                }

                var access = await projects
                    .EnsureAccessAsync(result.Value.ProjectId, isWrite: false, PaymentBatchPermissions.View, cancellationToken)
                    .ConfigureAwait(false);
                return access.IsFailure ? FromError(access.Error) : Results.Ok(result.Value);
            })
            .RequireAuthorization(PaymentBatchPermissions.View)
            .WithName("GetPaymentBatch")
            .WithSummary("Read a payment batch, its payments and their allocations");

        group.MapPost("/{id:guid}/submit", async (
                HttpContext httpContext,
                IProjectContext projects,
                IPaymentBatchService service,
                Guid id,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                return await RunAsync(
                    projects, service, id, PaymentBatchPermissions.Create,
                    batch => service.SubmitAsync(actorId, batch, cancellationToken),
                    cancellationToken).ConfigureAwait(false);
            })
            .RequireAuthorization(PaymentBatchPermissions.Create)
            .WithName("SubmitPaymentBatch")
            .WithSummary("Submit the batch to Platform approvals")
            .WithDescription("Creates a procurement.payment_batch approval instance in the same transaction.");

        group.MapPost("/{id:guid}/release", async (
                HttpContext httpContext,
                IProjectContext projects,
                IPaymentBatchService service,
                Guid id,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                return await RunAsync(
                    projects, service, id, PaymentBatchPermissions.Release,
                    batch => service.ReleaseAsync(actorId, batch, cancellationToken),
                    cancellationToken).ConfigureAwait(false);
            })
            .RequireAuthorization(PaymentBatchPermissions.Release)
            .WithName("ReleasePaymentBatch")
            .WithSummary("Release an approved batch to the bank")
            .WithDescription("The scheduled event is published when the Platform approval is accepted.");

        group.MapPost("/{id:guid}/payments/{paymentId:guid}/execute", async (
                HttpContext httpContext,
                IProjectContext projects,
                IPaymentBatchService service,
                Guid id,
                Guid paymentId,
                RecordPaymentExecutionRequest request,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                return await RunAsync(
                    projects, service, id, PaymentBatchPermissions.Execute,
                    batch => service.ExecuteAsync(actorId, batch, paymentId, request, cancellationToken),
                    cancellationToken).ConfigureAwait(false);
            })
            .RequireAuthorization(PaymentBatchPermissions.Execute)
            .WithName("ExecutePayment")
            .WithSummary("Record that one payment left the bank")
            .WithDescription("Reduces the paid invoice balances and publishes procurement.payment.executed.v1.");

        group.MapPost("/{id:guid}/payments/{paymentId:guid}/fail", async (
                HttpContext httpContext,
                IProjectContext projects,
                IPaymentBatchService service,
                Guid id,
                Guid paymentId,
                RecordPaymentFailureRequest request,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                return await RunAsync(
                    projects, service, id, PaymentBatchPermissions.Execute,
                    batch => service.FailAsync(actorId, batch, paymentId, request, cancellationToken),
                    cancellationToken).ConfigureAwait(false);
            })
            .RequireAuthorization(PaymentBatchPermissions.Execute)
            .WithName("FailPayment")
            .WithSummary("Record that one payment failed at the bank");

        group.MapPost("/{id:guid}/payments/{paymentId:guid}/reverse", async (
                HttpContext httpContext,
                IProjectContext projects,
                IPaymentBatchService service,
                Guid id,
                Guid paymentId,
                ReversePaymentRequest request,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                return await RunAsync(
                    projects, service, id, PaymentBatchPermissions.Execute,
                    batch => service.ReverseAsync(actorId, batch, paymentId, request, cancellationToken),
                    cancellationToken).ConfigureAwait(false);
            })
            .RequireAuthorization(PaymentBatchPermissions.Execute)
            .WithName("ReversePayment")
            .WithSummary("Reverse an executed payment")
            .WithDescription("Restores the invoice balances and publishes the executed event with negative amounts.");

        group.MapPost("/{id:guid}/cancel", async (
                HttpContext httpContext,
                IProjectContext projects,
                IPaymentBatchService service,
                Guid id,
                CancelPaymentBatchRequest request,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetActor(httpContext.User, out var actorId))
                {
                    return Results.Forbid();
                }

                return await RunAsync(
                    projects, service, id, PaymentBatchPermissions.Cancel,
                    batch => service.CancelAsync(actorId, batch, request, cancellationToken),
                    cancellationToken).ConfigureAwait(false);
            })
            .RequireAuthorization(PaymentBatchPermissions.Cancel)
            .WithName("CancelPaymentBatch")
            .WithSummary("Cancel a batch that has no executed payment");

        group.MapGet("/{id:guid}/bank-file", async (
                IProjectContext projects,
                IPaymentBatchService service,
                Guid id,
                CancellationToken cancellationToken) =>
            {
                var existing = await service.GetAsync(id, cancellationToken).ConfigureAwait(false);
                if (existing.IsFailure) return FromError(existing.Error);
                var access = await projects.EnsureAccessAsync(
                    existing.Value.ProjectId, isWrite: false, PaymentBatchPermissions.Release, cancellationToken)
                    .ConfigureAwait(false);
                if (access.IsFailure) return FromError(access.Error);
                var file = await service.ExportBankFileAsync(id, cancellationToken).ConfigureAwait(false);
                return file.IsSuccess
                    ? Results.File(System.Text.Encoding.UTF8.GetBytes(file.Value.Content), "text/csv", file.Value.FileName)
                    : FromError(file.Error);
            })
            .RequireAuthorization(PaymentBatchPermissions.Release)
            .WithName("ExportPaymentBatchBankFile")
            .WithSummary("Export the approved bank-transfer payments as a CSV file")
            .WithDescription("Manual bank-file export only; no bank connection is made.");

        return endpoints;
    }

    private static async Task<IResult> RunAsync(
        IProjectContext projects,
        IPaymentBatchService service,
        Guid batchId,
        string permission,
        Func<Guid, Task<Result<PaymentBatchDetails>>> command,
        CancellationToken cancellationToken)
    {
        var existing = await service.GetAsync(batchId, cancellationToken).ConfigureAwait(false);
        if (existing.IsFailure)
        {
            return FromError(existing.Error);
        }

        var access = await projects
            .EnsureAccessAsync(existing.Value.ProjectId, isWrite: true, permission, cancellationToken)
            .ConfigureAwait(false);
        if (access.IsFailure)
        {
            return FromError(access.Error);
        }

        var result = await command(batchId).ConfigureAwait(false);
        return result.IsSuccess ? Results.Ok(result.Value) : FromError(result.Error);
    }

    private static IResult FromError(Error error)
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
