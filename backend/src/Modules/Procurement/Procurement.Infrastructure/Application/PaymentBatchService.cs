using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Persistence;
using Construction.Platform.Contracts;
using Construction.Procurement.Contracts;
using Construction.Procurement.Contracts.Events;
using Construction.Procurement.Core.Application.Ports;
using Construction.Procurement.Core.Domain.Payments;
using Construction.Procurement.Core.Domain.SupplierInvoices;
using Construction.Procurement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Construction.Procurement.Infrastructure.Application;

/// <summary>
/// PRC-411 payment batches. Every command writes the batch and its events in one transaction. The
/// allocations themselves are applied to the posted invoices inside that same transaction, with the
/// invoice rows locked, so two requests cannot pay the same balance twice.
/// </summary>
internal sealed class PaymentBatchService(
    ProcurementDbContext db,
    IProcurementPlatformGateway platform,
    ITenantContext tenantContext,
    IClock clock) : IPaymentBatchService
{
    private const int MaximumPayments = 500;

    public async Task<Result<PaymentBatchDetails>> CreateAsync(
        Guid actorId,
        CreatePaymentBatchRequest request,
        CancellationToken cancellationToken = default)
    {
        if (actorId == Guid.Empty || request is null || request.ProjectId == Guid.Empty)
        {
            return Result.Failure<PaymentBatchDetails>(Error.Validation(
                "procurement.payment_batch_input_invalid", "A valid actor, project and body are required."));
        }

        if (request.Currency is not { Length: 3 } || !request.Currency.All(char.IsAsciiLetter))
        {
            return Result.Failure<PaymentBatchDetails>(Error.Validation(
                "procurement.payment_batch_currency_invalid", "Currency must be a three-letter ISO code."));
        }

        if (request.Payments is null || request.Payments.Count is < 1 or > MaximumPayments)
        {
            return Result.Failure<PaymentBatchDetails>(Error.Validation(
                "procurement.payment_batch_payments_invalid",
                $"A batch must contain between 1 and {MaximumPayments} payments."));
        }

        if (!tenantContext.HasTenant)
        {
            return Result.Failure<PaymentBatchDetails>(Error.Forbidden(
                "platform.tenant_context_required", "An active tenant is required."));
        }

        var batchId = Guid.CreateVersion7();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken)
            .ConfigureAwait(false);

        try
        {
            var builtPayments = new List<PaymentInput>(request.Payments.Count);
            foreach (var paymentRequest in request.Payments)
            {
                var built = await BuildPaymentAsync(request, paymentRequest, cancellationToken).ConfigureAwait(false);
                if (built.IsFailure)
                {
                    await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
                    return Result.Failure<PaymentBatchDetails>(built.Error);
                }

                builtPayments.Add(built.Value);
            }

            var number = await platform.AllocateDocumentNumberAsync(
                db.Database.GetDbConnection(),
                transaction.GetDbTransaction(),
                ProcurementApprovalRecordTypes.PaymentBatchSeries,
                ProcurementApprovalRecordTypes.PaymentBatch,
                batchId,
                cancellationToken).ConfigureAwait(false);

            var batch = PaymentBatch.Create(
                batchId, tenantContext.Current, number, request.ProjectId, request.Currency, actorId, clock.UtcNow);
            foreach (var payment in builtPayments)
            {
                batch.AddPayment(payment, actorId, clock.UtcNow);
            }

            db.PaymentBatches.Add(batch);
            await PublishEventsAsync(batch, actorId, cancellationToken).ConfigureAwait(false);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            var details = ToDetails(batch);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return Result.Success(details);
        }
        catch (DomainRuleViolation exception)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<PaymentBatchDetails>(Error.Validation(exception.Code, exception.Message));
        }
    }

    public async Task<Result<PaymentBatchDetails>> GetAsync(
        Guid batchId,
        CancellationToken cancellationToken = default)
    {
        if (batchId == Guid.Empty)
        {
            return Result.Failure<PaymentBatchDetails>(Error.Validation(
                "procurement.payment_batch_id_invalid", "The payment batch id is invalid."));
        }

        if (!tenantContext.HasTenant)
        {
            return Result.Failure<PaymentBatchDetails>(Error.Forbidden(
                "platform.tenant_context_required", "An active tenant is required."));
        }

        var batch = await Query().AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == batchId, cancellationToken)
            .ConfigureAwait(false);

        return batch is null ? Result.Failure<PaymentBatchDetails>(NotFound()) : Result.Success(ToDetails(batch));
    }

    public async Task<Result<PaymentBatchDetails>> SubmitAsync(
        Guid actorId,
        Guid batchId,
        CancellationToken cancellationToken = default)
    {
        if (actorId == Guid.Empty || batchId == Guid.Empty || !tenantContext.HasTenant)
        {
            return Result.Failure<PaymentBatchDetails>(Error.Validation(
                "procurement.payment_batch_identity_invalid", "A valid actor and batch are required."));
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken)
            .ConfigureAwait(false);

        try
        {
            var batch = await Query().SingleOrDefaultAsync(candidate => candidate.Id == batchId, cancellationToken)
                .ConfigureAwait(false);
            if (batch is null)
            {
                await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
                return Result.Failure<PaymentBatchDetails>(NotFound());
            }

            var approval = await platform.RequestDocumentApprovalAsync(
                db.Database.GetDbConnection(),
                transaction.GetDbTransaction(),
                ProcurementApprovalRecordTypes.PaymentBatch,
                actorId,
                batch.Id,
                batch.ProjectId,
                batch.TotalAmount,
                batch.Currency,
                cancellationToken).ConfigureAwait(false);

            if (approval.IsFailure)
            {
                await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
                return Result.Failure<PaymentBatchDetails>(approval.Error);
            }

            batch.SubmitForApproval(approval.Value, actorId, clock.UtcNow);
            await PublishEventsAsync(batch, actorId, cancellationToken).ConfigureAwait(false);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            var details = ToDetails(batch);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return Result.Success(details);
        }
        catch (DomainRuleViolation exception)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<PaymentBatchDetails>(Error.Validation(exception.Code, exception.Message));
        }
    }

    public Task<Result<PaymentBatchDetails>> ReleaseAsync(
        Guid actorId, Guid batchId, CancellationToken cancellationToken = default) =>
        MutateAsync(
            actorId,
            batchId,
            batch =>
            {
                batch.Release(actorId, clock.UtcNow);
                return Task.CompletedTask;
            },
            cancellationToken);

    public Task<Result<PaymentBatchDetails>> FailAsync(
        Guid actorId, Guid batchId, Guid paymentId, RecordPaymentFailureRequest request,
        CancellationToken cancellationToken = default) =>
        MutateAsync(
            actorId,
            batchId,
            batch =>
            {
                batch.RecordFailure(paymentId, request?.Reason ?? string.Empty, actorId, clock.UtcNow);
                return Task.CompletedTask;
            },
            cancellationToken);

    public Task<Result<PaymentBatchDetails>> CancelAsync(
        Guid actorId, Guid batchId, CancelPaymentBatchRequest request,
        CancellationToken cancellationToken = default) =>
        MutateAsync(
            actorId,
            batchId,
            batch =>
            {
                batch.Cancel(request?.Reason ?? string.Empty, actorId, clock.UtcNow);
                return Task.CompletedTask;
            },
            cancellationToken);

    public async Task<Result<PaymentBatchDetails>> ExecuteAsync(
        Guid actorId,
        Guid batchId,
        Guid paymentId,
        RecordPaymentExecutionRequest request,
        CancellationToken cancellationToken = default)
    {
        return await MutateAsync(
            actorId,
            batchId,
            async batch =>
            {
                var payment = batch.FindPayment(paymentId);
                await LockInvoicesAsync(payment, cancellationToken).ConfigureAwait(false);
                var invoices = await LoadInvoicesAsync(payment, cancellationToken).ConfigureAwait(false);

                foreach (var allocation in payment.Allocations)
                {
                    var invoice = invoices[allocation.InvoiceId];
                    PaymentAllocator.Apply(invoice, allocation.CashAmount, actorId, clock.UtcNow);
                }

                batch.RecordExecution(
                    paymentId,
                    request?.ExecutedDate ?? default,
                    request?.BankReference,
                    actorId,
                    clock.UtcNow);
            },
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<PaymentBatchDetails>> ReverseAsync(
        Guid actorId,
        Guid batchId,
        Guid paymentId,
        ReversePaymentRequest request,
        CancellationToken cancellationToken = default)
    {
        return await MutateAsync(
            actorId,
            batchId,
            async batch =>
            {
                var payment = batch.FindPayment(paymentId);
                await LockInvoicesAsync(payment, cancellationToken).ConfigureAwait(false);
                var invoices = await LoadInvoicesAsync(payment, cancellationToken).ConfigureAwait(false);

                foreach (var allocation in payment.Allocations)
                {
                    PaymentAllocator.Reverse(
                        invoices[allocation.InvoiceId], allocation.CashAmount, actorId, clock.UtcNow);
                }

                batch.ReverseExecution(paymentId, request?.Reason ?? string.Empty, actorId, clock.UtcNow);
            },
            cancellationToken).ConfigureAwait(false);
    }

    public async Task ApplyApprovalOutcomeAsync(
        Guid batchId,
        Guid approvalInstanceId,
        bool approved,
        Guid actorId,
        string? comment,
        CancellationToken cancellationToken = default)
    {
        if (db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException(
                "The payment-batch approval outcome needs the consumer's open transaction.");
        }

        var batch = await Query().SingleOrDefaultAsync(candidate => candidate.Id == batchId, cancellationToken)
            .ConfigureAwait(false)
            ?? throw new InvalidOperationException(
                $"Approval '{approvalInstanceId}' refers to missing payment batch '{batchId}'.");

        batch.ApplyApprovalOutcome(approvalInstanceId, approved, actorId, comment, clock.UtcNow);
        await PublishEventsAsync(batch, actorId, cancellationToken).ConfigureAwait(false);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task<Result<PaymentBatchDetails>> MutateAsync(
        Guid actorId,
        Guid batchId,
        Func<PaymentBatch, Task> change,
        CancellationToken cancellationToken)
    {
        if (actorId == Guid.Empty || batchId == Guid.Empty)
        {
            return Result.Failure<PaymentBatchDetails>(Error.Validation(
                "procurement.payment_batch_identity_invalid", "A valid actor and batch are required."));
        }

        if (!tenantContext.HasTenant)
        {
            return Result.Failure<PaymentBatchDetails>(Error.Forbidden(
                "platform.tenant_context_required", "An active tenant is required."));
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken)
            .ConfigureAwait(false);

        try
        {
            var batch = await Query().SingleOrDefaultAsync(candidate => candidate.Id == batchId, cancellationToken)
                .ConfigureAwait(false);
            if (batch is null)
            {
                await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
                return Result.Failure<PaymentBatchDetails>(NotFound());
            }

            await change(batch).ConfigureAwait(false);
            await PublishEventsAsync(batch, actorId, cancellationToken).ConfigureAwait(false);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            var details = ToDetails(batch);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return Result.Success(details);
        }
        catch (DomainRuleViolation exception)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<PaymentBatchDetails>(Error.Validation(exception.Code, exception.Message));
        }
        catch (DbUpdateConcurrencyException)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Result.Failure<PaymentBatchDetails>(Error.PreconditionFailed(
                "concurrency.precondition_failed", "The payment batch has changed."));
        }
    }

    private async Task<Result<PaymentInput>> BuildPaymentAsync(
        CreatePaymentBatchRequest request,
        CreatePaymentRequest paymentRequest,
        CancellationToken cancellationToken)
    {
        if (paymentRequest is null || paymentRequest.SupplierId == Guid.Empty ||
            paymentRequest.Allocations is null || paymentRequest.Allocations.Count == 0)
        {
            return Result.Failure<PaymentInput>(Error.Validation(
                "procurement.payment_input_invalid", "Every payment needs a supplier and at least one allocation."));
        }

        if (!Enum.TryParse<PaymentMethod>(ToPascalCase(paymentRequest.Method), out var method))
        {
            return Result.Failure<PaymentInput>(Error.Validation(
                "procurement.payment_method_invalid",
                "Method must be bank_transfer, cheque, cash or other."));
        }

        var invoiceIds = paymentRequest.Allocations.Select(allocation => allocation.InvoiceId).Distinct().ToArray();
        var invoices = await db.SupplierInvoices
            .Include(invoice => invoice.Lines)
            .Where(invoice => invoiceIds.Contains(invoice.Id))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        if (invoices.Count != invoiceIds.Length)
        {
            return Result.Failure<PaymentInput>(Error.Validation(
                "procurement.payment_invoice_not_found", "One or more supplier invoices were not found."));
        }

        var workPackages = await WorkPackagesOfAsync(invoices, cancellationToken).ConfigureAwait(false);
        var allocations = new List<PaymentAllocationInput>(invoices.Count);

        foreach (var requested in paymentRequest.Allocations)
        {
            var invoice = invoices.Single(candidate => candidate.Id == requested.InvoiceId);
            if (invoice.SupplierId != paymentRequest.SupplierId || invoice.ProjectId != request.ProjectId)
            {
                return Result.Failure<PaymentInput>(Error.Validation(
                    "procurement.payment_invoice_mismatch",
                    "Every invoice must belong to the payment's supplier and the batch's project."));
            }

            if (!string.Equals(invoice.Currency, request.Currency, StringComparison.OrdinalIgnoreCase))
            {
                return Result.Failure<PaymentInput>(Error.Validation(
                    "procurement.payment_currency_mismatch",
                    "The invoice currency must match the batch currency."));
            }

            var allocation = PaymentAllocator.Allocate(invoice, requested.CashAmount);
            allocations.Add(allocation with { WorkPackageId = workPackages.GetValueOrDefault(invoice.Id) });
        }

        return Result.Success(new PaymentInput(
            paymentRequest.SupplierId,
            request.ProjectId,
            paymentRequest.ScheduledDate,
            method,
            allocations));
    }

    /// <summary>
    /// The work package of an invoice allocation is known only when every matched purchase-order line
    /// belongs to the same one. A mixed invoice is paid as unallocated cost instead of a guess.
    /// </summary>
    private async Task<Dictionary<Guid, Guid?>> WorkPackagesOfAsync(
        List<SupplierInvoice> invoices,
        CancellationToken cancellationToken)
    {
        var lineIds = invoices.SelectMany(invoice => invoice.Lines)
            .Select(line => line.PurchaseOrderLineId)
            .Distinct()
            .ToArray();

        var lineWorkPackages = await db.PurchaseOrderLines
            .AsNoTracking()
            .Where(line => lineIds.Contains(line.Id))
            .Select(line => new { line.Id, line.WorkPackageId })
            .ToDictionaryAsync(line => line.Id, line => line.WorkPackageId, cancellationToken)
            .ConfigureAwait(false);

        var result = new Dictionary<Guid, Guid?>(invoices.Count);
        foreach (var invoice in invoices)
        {
            var workPackages = invoice.Lines
                .Select(line => lineWorkPackages.GetValueOrDefault(line.PurchaseOrderLineId))
                .Where(id => id != Guid.Empty)
                .Distinct()
                .ToArray();
            result[invoice.Id] = workPackages.Length == 1 ? workPackages[0] : null;
        }

        return result;
    }

    private async Task LockInvoicesAsync(Payment payment, CancellationToken cancellationToken)
    {
        foreach (var invoiceId in payment.Allocations.Select(allocation => allocation.InvoiceId))
        {
            await db.Database
                .SqlQuery<Guid>($"SELECT id AS \"Value\" FROM procurement.supplier_invoices WHERE id = {invoiceId} FOR UPDATE")
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
        }
    }

    private async Task<Dictionary<Guid, SupplierInvoice>> LoadInvoicesAsync(
        Payment payment,
        CancellationToken cancellationToken)
    {
        var ids = payment.Allocations.Select(allocation => allocation.InvoiceId).ToArray();
        return await db.SupplierInvoices
            .Include(invoice => invoice.Lines)
            .Where(invoice => ids.Contains(invoice.Id))
            .ToDictionaryAsync(invoice => invoice.Id, cancellationToken)
            .ConfigureAwait(false);
    }

    private async Task PublishEventsAsync(PaymentBatch batch, Guid actorId, CancellationToken cancellationToken)
    {
        var outbox = new EfOutboxWriter(db, tenantContext, clock);
        foreach (var integrationEvent in batch.DrainIntegrationEvents())
        {
            switch (integrationEvent)
            {
                case PaymentScheduledV1 scheduled:
                    outbox.Publish(scheduled, batch.ProjectId, actorId);
                    break;
                case PaymentExecutedV1 executed:
                    outbox.Publish(executed, batch.ProjectId, actorId);
                    break;
                default:
                    throw new InvalidOperationException(
                        $"Payment batch '{batch.Id}' produced an unknown event '{integrationEvent.GetType().Name}'.");
            }
        }

        await Task.CompletedTask.ConfigureAwait(false);
    }

    private IQueryable<PaymentBatch> Query() => db.PaymentBatches
        .Include(batch => batch.Payments)
        .ThenInclude(payment => payment.Allocations);

    private static PaymentBatchDetails ToDetails(PaymentBatch batch) => new(
        batch.Id,
        batch.BatchNumber,
        batch.ProjectId,
        batch.Currency,
        ToSnakeCase(batch.Status.ToString()),
        batch.TotalAmount,
        batch.ApprovalInstanceId,
        batch.SubmittedAt,
        batch.ApprovedAt,
        batch.ReleasedAt,
        batch.CancelReason,
        batch.RowVersion,
        batch.Payments
            .OrderBy(payment => payment.Id)
            .Select(payment => new PaymentDetails(
                payment.Id,
                payment.PaymentNumber,
                payment.SupplierId,
                payment.ProjectId,
                payment.ScheduledDate,
                payment.Amount,
                payment.Currency,
                ToSnakeCase(payment.Method.ToString()),
                ToSnakeCase(payment.Status.ToString()),
                payment.BankReference,
                payment.ExecutedDate,
                payment.FailureReason,
                payment.ReversalReason,
                payment.Allocations
                    .OrderBy(allocation => allocation.InvoiceId)
                    .Select(allocation => new PaymentAllocationDetails(
                        allocation.InvoiceId,
                        allocation.CashAmount,
                        allocation.PaidExVatAmount,
                        allocation.SettledFraction,
                        allocation.WorkPackageId))
                    .ToArray()))
            .ToArray());

    private static Error NotFound() => Error.NotFound(
        "procurement.payment_batch_not_found", "The payment batch was not found.");

    private static string ToPascalCase(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var parts = value.Trim().Split('_', StringSplitOptions.RemoveEmptyEntries);
        return string.Concat(parts.Select(part =>
            char.ToUpperInvariant(part[0]) + part[1..].ToLowerInvariant()));
    }

    private static string ToSnakeCase(string value)
    {
        var chars = new List<char>(value.Length + 4);
        foreach (var character in value)
        {
            if (char.IsUpper(character) && chars.Count > 0)
            {
                chars.Add('_');
            }

            chars.Add(char.ToLowerInvariant(character));
        }

        return new string(chars.ToArray());
    }
}
