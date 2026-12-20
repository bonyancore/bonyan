using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Core.Contracts.Queries;
using Construction.Persistence;
using Construction.Platform.Contracts;
using Construction.Procurement.Contracts;
using Construction.Procurement.Contracts.Events;
using Construction.Procurement.Core.Application.Ports;
using Construction.Procurement.Core.Domain.Payments;
using Construction.Procurement.Core.Domain.PurchaseOrders;
using Construction.Procurement.Core.Domain.SupplierInvoices;
using Construction.Cost.Contracts.Periods;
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
    IPartyDirectory parties,
    ICostPeriodGuard periods,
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

        if (request.Payments.Any(payment => payment is null || payment.Allocations is null ||
            payment.Allocations.Count == 0 || payment.Allocations.Any(allocation =>
                allocation is null || allocation.InvoiceId == Guid.Empty || allocation.CashAmount <= 0m)))
        {
            return Result.Failure<PaymentBatchDetails>(Error.Validation(
                "procurement.payment_allocation_invalid",
                "Every payment needs at least one invoice allocation with a positive amount."));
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
            var invoiceIds = request.Payments
                .SelectMany(payment => payment.Allocations)
                .Select(allocation => allocation.InvoiceId)
                .Distinct()
                .Order()
                .ToArray();
            await LockInvoiceIdsAsync(invoiceIds, cancellationToken).ConfigureAwait(false);
            var existing = await GetOpenAllocationsAsync(invoiceIds, cancellationToken).ConfigureAwait(false);
            var scheduledAmounts = existing.ScheduledCash;
            var priorExVatAmounts = existing.AllAllocatedExVat;

            var builtPayments = new List<PaymentInput>(request.Payments.Count);
            foreach (var paymentRequest in request.Payments)
            {
                var built = await BuildPaymentAsync(
                    request, paymentRequest, scheduledAmounts, priorExVatAmounts, cancellationToken).ConfigureAwait(false);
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
            var invoicePurchaseOrders = await GetInvoicePurchaseOrdersAsync(batch, cancellationToken).ConfigureAwait(false);
            var details = ToDetails(batch, invoicePurchaseOrders);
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

        if (batch is null) return Result.Failure<PaymentBatchDetails>(NotFound());
        var invoicePurchaseOrders = await GetInvoicePurchaseOrdersAsync(batch, cancellationToken).ConfigureAwait(false);
        return Result.Success(ToDetails(batch, invoicePurchaseOrders));
    }

    public async Task<Result<PaymentBatchBankFile>> ExportBankFileAsync(
        Guid batchId,
        CancellationToken cancellationToken = default)
    {
        if (batchId == Guid.Empty)
            return Result.Failure<PaymentBatchBankFile>(Error.Validation(
                "procurement.payment_batch_id_invalid", "The payment batch id is invalid."));
        if (!tenantContext.HasTenant)
            return Result.Failure<PaymentBatchBankFile>(Error.Forbidden(
                "platform.tenant_context_required", "An active tenant is required."));

        var batch = await Query().AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == batchId, cancellationToken)
            .ConfigureAwait(false);
        if (batch is null)
            return Result.Failure<PaymentBatchBankFile>(NotFound());
        if (batch.Status is not (PaymentBatchStatus.Approved or PaymentBatchStatus.Released or PaymentBatchStatus.PartlyExecuted))
            return Result.Failure<PaymentBatchBankFile>(Error.Conflict(
                "procurement.payment_batch_not_exportable", "Approve the payment batch before exporting its bank file."));

        var bankTransfers = batch.Payments
            .Where(payment => payment.Method == PaymentMethod.BankTransfer &&
                payment.Status is PaymentStatus.Scheduled or PaymentStatus.Released)
            .OrderBy(payment => payment.PaymentNumber, StringComparer.Ordinal)
            .ToArray();
        if (bankTransfers.Length == 0)
            return Result.Failure<PaymentBatchBankFile>(Error.Conflict(
                "procurement.payment_batch_no_bank_transfers", "The batch has no pending bank-transfer payments to export."));

        var rows = new List<string>(bankTransfers.Length + 1)
        {
            "PaymentNumber,BeneficiaryName,BankName,IBAN,Amount,Currency,PaymentDate,Reference"
        };
        foreach (var payment in bankTransfers)
        {
            var account = await parties.GetPrimaryBankAccountAsync(
                payment.SupplierId, payment.Currency, cancellationToken).ConfigureAwait(false);
            if (account is null || string.IsNullOrWhiteSpace(account.Iban) ||
                payment.BankAccountId != account.Id ||
                !string.Equals(payment.BankNameSnapshot, account.BankName, StringComparison.Ordinal) ||
                !string.Equals(payment.AccountNameSnapshot, account.AccountName, StringComparison.Ordinal))
                return Result.Failure<PaymentBatchBankFile>(Error.Conflict(
                    "procurement.payment_bank_account_changed",
                    "The verified primary bank account changed after approval. Review it and create a new batch before export."));

            rows.Add(string.Join(',', new[]
            {
                Csv(payment.PaymentNumber ?? string.Empty),
                Csv(payment.AccountNameSnapshot ?? string.Empty),
                Csv(payment.BankNameSnapshot ?? string.Empty),
                Csv(account.Iban),
                payment.Amount.ToString("0.0000", System.Globalization.CultureInfo.InvariantCulture),
                Csv(payment.Currency),
                payment.ScheduledDate.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
                Csv(payment.PaymentNumber ?? string.Empty)
            }));
        }

        return Result.Success(new PaymentBatchBankFile(
            $"{batch.BatchNumber}-bank-file.csv", string.Join("\r\n", rows) + "\r\n"));
    }

    public async Task<Result<PaymentBatchListPage>> ListAsync(
        Guid projectId, string? status, Guid? supplierId, Guid? purchaseOrderId, DateOnly? scheduledFrom, DateOnly? scheduledTo,
        int page, int pageSize, CancellationToken cancellationToken = default)
    {
        if (!tenantContext.HasTenant)
            return Result.Failure<PaymentBatchListPage>(Error.Forbidden("platform.tenant_context_required", "An active tenant is required."));
        if (projectId == Guid.Empty || page < 1 || pageSize is < 1 or > 200 ||
            (scheduledFrom.HasValue && scheduledTo.HasValue && scheduledFrom > scheduledTo))
            return Result.Failure<PaymentBatchListPage>(Error.Validation("procurement.payment_batch_list_filter_invalid", "Project, schedule range and pagination values are invalid."));

        PaymentBatchStatus? parsedStatus = null;
        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!Enum.TryParse(status, true, out PaymentBatchStatus parsed) || !Enum.IsDefined(parsed))
                return Result.Failure<PaymentBatchListPage>(Error.Validation("procurement.payment_batch_status_invalid", "The payment batch status filter is invalid."));
            parsedStatus = parsed;
        }

        var invoiceIds = Array.Empty<Guid>();
        if (purchaseOrderId.HasValue)
        {
            invoiceIds = await db.SupplierInvoices.AsNoTracking()
                .Where(invoice => invoice.ProjectId == projectId && invoice.PurchaseOrderId == purchaseOrderId.Value)
                .Select(invoice => invoice.Id)
                .ToArrayAsync(cancellationToken).ConfigureAwait(false);
        }

        var query = db.PaymentBatches.AsNoTracking().Where(batch => batch.ProjectId == projectId);
        if (parsedStatus.HasValue) query = query.Where(batch => batch.Status == parsedStatus.Value);
        if (supplierId.HasValue) query = query.Where(batch => batch.Payments.Any(payment => payment.SupplierId == supplierId.Value));
        if (purchaseOrderId.HasValue) query = query.Where(batch => batch.Payments.Any(payment => payment.Allocations.Any(allocation => invoiceIds.Contains(allocation.InvoiceId))));
        if (scheduledFrom.HasValue) query = query.Where(batch => batch.Payments.Any(payment => payment.ScheduledDate >= scheduledFrom.Value));
        if (scheduledTo.HasValue) query = query.Where(batch => batch.Payments.Any(payment => payment.ScheduledDate <= scheduledTo.Value));

        var totalCount = await query.CountAsync(cancellationToken).ConfigureAwait(false);
        var batchIds = await query.OrderByDescending(batch => batch.CreatedAt).ThenByDescending(batch => batch.Id)
            .Skip((page - 1) * pageSize).Take(pageSize).Select(batch => batch.Id)
            .ToArrayAsync(cancellationToken).ConfigureAwait(false);
        var batches = batchIds.Length == 0 ? [] : await Query().AsNoTracking()
            .Where(batch => batchIds.Contains(batch.Id)).ToListAsync(cancellationToken).ConfigureAwait(false);
        var byId = batches.ToDictionary(batch => batch.Id);
        var allInvoiceIds = batches.SelectMany(b => b.Payments).SelectMany(p => p.Allocations).Select(a => a.InvoiceId).Distinct().ToArray();
        var invoicePurchaseOrders = allInvoiceIds.Length == 0
            ? new Dictionary<Guid, Guid>()
            : await db.SupplierInvoices.AsNoTracking()
                .Where(invoice => allInvoiceIds.Contains(invoice.Id))
                .ToDictionaryAsync(invoice => invoice.Id, invoice => invoice.PurchaseOrderId, cancellationToken)
                .ConfigureAwait(false);
        return Result.Success(new PaymentBatchListPage(
            batchIds.Select(id => ToDetails(byId[id], invoicePurchaseOrders)).ToArray(), page, pageSize, totalCount));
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
            var invoicePurchaseOrders = await GetInvoicePurchaseOrdersAsync(batch, cancellationToken).ConfigureAwait(false);
            var details = ToDetails(batch, invoicePurchaseOrders);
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
                var executedDate = request?.ExecutedDate ?? default;
                if (executedDate == default ||
                    !await periods.IsOpenAsync(payment.ProjectId, executedDate, cancellationToken).ConfigureAwait(false))
                {
                    throw new DomainRuleViolation(
                        "procurement.payment_execution_period_closed",
                        "The execution date is invalid or belongs to a closed accounting period.");
                }

                await LockInvoicesAsync(payment, cancellationToken).ConfigureAwait(false);
                var invoices = await LoadInvoicesAsync(payment, cancellationToken).ConfigureAwait(false);

                foreach (var allocation in payment.Allocations)
                {
                    var invoice = invoices[allocation.InvoiceId];
                    PaymentAllocator.Apply(invoice, allocation.CashAmount, actorId, clock.UtcNow);
                    var order = await db.PurchaseOrders.Include(item => item.Versions).ThenInclude(item => item.Lines)
                        .SingleOrDefaultAsync(item => item.Id == invoice.PurchaseOrderId, cancellationToken).ConfigureAwait(false);
                    if (order is not null)
                    {
                        var now = clock.UtcNow;
                        await new PurchaseOrderBalanceUpdater(db)
                            .ApplyPaymentAsync(order, invoice, allocation.CashAmount, now, cancellationToken).ConfigureAwait(false);
                        var allSettled = await AllPayableInvoicesSettledAsync(order.Id, invoice, cancellationToken).ConfigureAwait(false);
                        order.ApplyInvoiceSettlement(allSettled, actorId, now);
                    }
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
                    var invoice = invoices[allocation.InvoiceId];
                    PaymentAllocator.Reverse(invoice, allocation.CashAmount, actorId, clock.UtcNow);
                    var order = await db.PurchaseOrders.Include(item => item.Versions).ThenInclude(item => item.Lines)
                        .SingleOrDefaultAsync(item => item.Id == invoice.PurchaseOrderId, cancellationToken).ConfigureAwait(false);
                    if (order is not null)
                    {
                        var now = clock.UtcNow;
                        await new PurchaseOrderBalanceUpdater(db)
                            .ApplyPaymentAsync(order, invoice, -allocation.CashAmount, now, cancellationToken).ConfigureAwait(false);
                        var allSettled = await AllPayableInvoicesSettledAsync(order.Id, invoice, cancellationToken).ConfigureAwait(false);
                        order.ApplyInvoiceSettlement(allSettled, actorId, now);
                    }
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
            var invoicePurchaseOrders = await GetInvoicePurchaseOrdersAsync(batch, cancellationToken).ConfigureAwait(false);
            var details = ToDetails(batch, invoicePurchaseOrders);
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
        Dictionary<Guid, decimal> scheduledAmounts,
        Dictionary<Guid, decimal> priorExVatAmounts,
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

        var supplierIds = invoices.Select(invoice => invoice.SupplierId).Distinct().ToArray();
        var suppliers = await db.SupplierProfiles
            .Where(supplier => supplierIds.Contains(supplier.PartyId))
            .ToDictionaryAsync(supplier => supplier.PartyId, cancellationToken)
            .ConfigureAwait(false);
        if (suppliers.Count != supplierIds.Length)
        {
            return Result.Failure<PaymentInput>(Error.Failure(
                "procurement.supplier_profile_unavailable",
                "A supplier status projection is missing; payment eligibility cannot be verified."));
        }
        if (suppliers.Values.Any(supplier => supplier.Status == Construction.Procurement.Core.Domain.Suppliers.SupplierProfileStatus.Blocked))
        {
            return Result.Failure<PaymentInput>(Error.Conflict(
                "procurement.payment_supplier_blocked", "A blocked supplier cannot be paid."));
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

            var scheduled = scheduledAmounts.GetValueOrDefault(invoice.Id);
            var allocation = PaymentAllocator.Allocate(
                invoice,
                requested.CashAmount,
                scheduled,
                priorExVatAmounts.GetValueOrDefault(invoice.Id));
            scheduledAmounts[invoice.Id] = scheduled + allocation.CashAmount;
            priorExVatAmounts[invoice.Id] =
                priorExVatAmounts.GetValueOrDefault(invoice.Id) + allocation.PaidExVatAmount;
            allocations.Add(allocation with { WorkPackageId = workPackages.GetValueOrDefault(invoice.Id) });
        }

        Guid? bankAccountId = null;
        string? bankName = null;
        string? accountName = null;
        string? maskedIban = null;
        if (method == PaymentMethod.BankTransfer)
        {
            var account = await parties.GetPrimaryBankAccountAsync(
                paymentRequest.SupplierId, request.Currency, cancellationToken).ConfigureAwait(false);
            if (account is null || string.IsNullOrWhiteSpace(account.Iban) ||
                !string.Equals(account.Currency, request.Currency, StringComparison.OrdinalIgnoreCase))
                return Result.Failure<PaymentInput>(Error.Conflict(
                    "procurement.payment_bank_account_unverified",
                    "A verified primary bank account in the batch currency is required for a bank transfer."));
            bankAccountId = account.Id;
            bankName = account.BankName;
            accountName = account.AccountName;
            maskedIban = MaskIban(account.Iban);
        }

        return Result.Success(new PaymentInput(
            paymentRequest.SupplierId,
            request.ProjectId,
            paymentRequest.ScheduledDate,
            method,
            allocations,
            bankAccountId,
            bankName,
            accountName,
            maskedIban));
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

    private async Task<bool> AllPayableInvoicesSettledAsync(Guid purchaseOrderId, SupplierInvoice changedInvoice, CancellationToken cancellationToken)
    {
        var rows = await db.SupplierInvoices
            .Where(invoice => invoice.PurchaseOrderId == purchaseOrderId &&
                (invoice.Status == SupplierInvoiceStatus.Approved || invoice.Status == SupplierInvoiceStatus.Posted))
            .Select(invoice => new { invoice.Id, invoice.TotalAmount, invoice.AmountPaid })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var balances = rows.ToDictionary(
            invoice => invoice.Id,
            invoice => (invoice.TotalAmount, invoice.AmountPaid));

        // Overlay tracked invoices: earlier allocations in this same transaction are not saved yet.
        foreach (var local in db.SupplierInvoices.Local)
        {
            if (local.PurchaseOrderId != purchaseOrderId)
                continue;
            if (local.Status is SupplierInvoiceStatus.Approved or SupplierInvoiceStatus.Posted)
                balances[local.Id] = (local.TotalAmount, local.AmountPaid);
            else
                balances.Remove(local.Id);
        }

        if (changedInvoice.Status is SupplierInvoiceStatus.Approved or SupplierInvoiceStatus.Posted)
            balances[changedInvoice.Id] = (changedInvoice.TotalAmount, changedInvoice.AmountPaid);
        else
            balances.Remove(changedInvoice.Id);

        return PurchaseOrder.AreAllInvoicesSettled(balances.Values);
    }

    private async Task LockInvoicesAsync(Payment payment, CancellationToken cancellationToken)
    {
        var tenantId = tenantContext.Current.Value;
        foreach (var invoiceId in payment.Allocations.Select(allocation => allocation.InvoiceId).Distinct().Order())
        {
            await db.Database
                .SqlQuery<Guid>($"SELECT id AS \"Value\" FROM procurement.supplier_invoices WHERE tenant_id = {tenantId} AND id = {invoiceId} FOR UPDATE")
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
        }
    }

    private async Task LockInvoiceIdsAsync(IReadOnlyCollection<Guid> invoiceIds, CancellationToken cancellationToken)
    {
        var tenantId = tenantContext.Current.Value;
        foreach (var invoiceId in invoiceIds.Order())
        {
            await db.Database
                .SqlQuery<Guid>($"SELECT id AS \"Value\" FROM procurement.supplier_invoices WHERE tenant_id = {tenantId} AND id = {invoiceId} FOR UPDATE")
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
        }
    }

    private async Task<(Dictionary<Guid, decimal> ScheduledCash, Dictionary<Guid, decimal> AllAllocatedExVat)>
        GetOpenAllocationsAsync(IReadOnlyCollection<Guid> invoiceIds, CancellationToken cancellationToken)
    {
        var rows = await (
                from allocation in db.PaymentAllocations
                join payment in db.Payments
                    on new { allocation.TenantId, allocation.PaymentId }
                    equals new { payment.TenantId, PaymentId = payment.Id }
                where invoiceIds.Contains(allocation.InvoiceId) &&
                      (payment.Status == PaymentStatus.Scheduled ||
                       payment.Status == PaymentStatus.Released ||
                       payment.Status == PaymentStatus.Executed)
                select new
                {
                    allocation.InvoiceId,
                    allocation.CashAmount,
                    allocation.PaidExVatAmount,
                    payment.Status
                })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var scheduled = rows
            .Where(row => row.Status is PaymentStatus.Scheduled or PaymentStatus.Released)
            .GroupBy(row => row.InvoiceId)
            .ToDictionary(group => group.Key, group => group.Sum(row => row.CashAmount));
        var exVat = rows
            .GroupBy(row => row.InvoiceId)
            .ToDictionary(group => group.Key, group => group.Sum(row => row.PaidExVatAmount));
        return (scheduled, exVat);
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

    private async Task<IReadOnlyDictionary<Guid, Guid>> GetInvoicePurchaseOrdersAsync(PaymentBatch batch, CancellationToken cancellationToken)
    {
        var invoiceIds = batch.Payments.SelectMany(payment => payment.Allocations).Select(allocation => allocation.InvoiceId).Distinct().ToArray();
        if (invoiceIds.Length == 0) return new Dictionary<Guid, Guid>();
        return await db.SupplierInvoices.AsNoTracking()
            .Where(invoice => invoiceIds.Contains(invoice.Id))
            .ToDictionaryAsync(invoice => invoice.Id, invoice => invoice.PurchaseOrderId, cancellationToken)
            .ConfigureAwait(false);
    }

    private static PaymentBatchDetails ToDetails(PaymentBatch batch, IReadOnlyDictionary<Guid, Guid> invoicePurchaseOrders) => new(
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
                payment.BankAccountId,
                payment.BankNameSnapshot,
                payment.AccountNameSnapshot,
                payment.MaskedIbanSnapshot,
                payment.BankReference,
                payment.ExecutedDate,
                payment.FailureReason,
                payment.ReversalReason,
                payment.Allocations
                    .OrderBy(allocation => allocation.InvoiceId)
                    .Select(allocation => new PaymentAllocationDetails(
                        allocation.InvoiceId,
                        invoicePurchaseOrders.TryGetValue(allocation.InvoiceId, out var poId) ? poId : null,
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

    private static string MaskIban(string iban)
    {
        var normalized = new string(iban.Where(char.IsLetterOrDigit).ToArray());
        if (normalized.Length <= 4)
            return new string('*', normalized.Length);
        return new string('*', Math.Min(16, normalized.Length - 4)) + normalized[^4..];
    }

    private static string Csv(string value)
    {
        var safe = value.Length > 0 && value[0] is '=' or '+' or '-' or '@' ? "'" + value : value;
        return '"' + safe.Replace("\"", "\"\"", StringComparison.Ordinal) + '"';
    }
}
