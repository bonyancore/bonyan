using Construction.Kernel;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;
using Construction.Procurement.Contracts.Events;

namespace Construction.Procurement.Core.Domain.Payments;

public enum PaymentBatchStatus
{
    Draft,
    PendingApproval,
    Approved,
    Released,
    PartlyExecuted,
    Executed,
    Cancelled
}

public enum PaymentStatus
{
    Scheduled,
    Released,
    Executed,
    Failed,
    Cancelled,
    Reversed
}

public enum PaymentMethod
{
    BankTransfer,
    Cheque,
    Cash,
    Other
}

/// <summary>
/// A batch of supplier payments (Notion 06 §3, PRC-411). The batch is approved as one amount, released
/// as one act, and its payments are executed one by one. Every allocation reserves part of an approved
/// supplier invoice's net payable; execution records that reserved allocation against the invoice.
/// </summary>
public sealed class PaymentBatch : ITenantScopedEntity, IAuditableEntity, IConcurrencyVersioned
{
    private PaymentBatch() { }
    private readonly List<object> _pendingIntegrationEvents = [];

    public Guid Id { get; private set; }
    public TenantId TenantId { get; set; }
    public string BatchNumber { get; private set; } = string.Empty;
    public Guid ProjectId { get; private set; }
    public string Currency { get; private set; } = string.Empty;
    public PaymentBatchStatus Status { get; private set; }
    public decimal TotalAmount { get; private set; }
    public Guid? ApprovalInstanceId { get; private set; }
    public Guid? SubmittedBy { get; private set; }
    public DateTimeOffset? SubmittedAt { get; private set; }
    public Guid? ApprovedBy { get; private set; }
    public DateTimeOffset? ApprovedAt { get; private set; }
    public DateTimeOffset? ReleasedAt { get; private set; }
    public Guid? ReleasedBy { get; private set; }
    public string? CancelReason { get; private set; }
    public DateTime CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }
    public uint RowVersion { get; set; }

    public List<Payment> Payments { get; private set; } = [];
    public IReadOnlyList<object> PendingIntegrationEvents => _pendingIntegrationEvents;

    public static PaymentBatch Create(
        Guid id,
        TenantId tenantId,
        string batchNumber,
        Guid projectId,
        string currency,
        Guid actorId,
        DateTimeOffset now)
    {
        if (id == Guid.Empty || tenantId.Value == Guid.Empty || projectId == Guid.Empty || actorId == Guid.Empty)
            throw Error("payment_batch_identity_invalid", "Batch identity, tenant, project and actor are required.");
        if (string.IsNullOrWhiteSpace(batchNumber))
            throw Error("payment_batch_number_required", "A payment batch number is required.");
        if (currency is not { Length: 3 } || !currency.All(char.IsAsciiLetter))
            throw Error("payment_batch_currency_invalid", "Currency must be a three-letter ISO code.");

        return new PaymentBatch
        {
            Id = id,
            TenantId = tenantId,
            BatchNumber = batchNumber.Trim(),
            ProjectId = projectId,
            Currency = currency.ToUpperInvariant(),
            Status = PaymentBatchStatus.Draft,
            CreatedAt = now.UtcDateTime,
            CreatedBy = actorId,
            UpdatedAt = now.UtcDateTime,
            UpdatedBy = actorId
        };
    }

    /// <summary>
    /// Adds one scheduled payment and its allocations. The payment amount must equal the sum of its
    /// allocations, because every riyal of a payment must land on an invoice.
    /// </summary>
    public void AddPayment(PaymentInput input, Guid actorId, DateTimeOffset now)
    {
        EnsureEditable();
        ArgumentNullException.ThrowIfNull(input);

        var payment = Payment.Create(Guid.CreateVersion7(), Id, TenantId, input, Currency, actorId, now);
        Payments.Add(payment);
        RecalculateTotal();
        Touch(actorId, now);
    }

    public void RemovePayment(Guid paymentId, Guid actorId, DateTimeOffset now)
    {
        EnsureEditable();
        var payment = Payments.SingleOrDefault(candidate => candidate.Id == paymentId)
            ?? throw Error("payment_not_found", "The payment is not part of this batch.");
        Payments.Remove(payment);
        RecalculateTotal();
        Touch(actorId, now);
    }

    public void SubmitForApproval(Guid approvalInstanceId, Guid actorId, DateTimeOffset now)
    {
        if (Status != PaymentBatchStatus.Draft)
            throw Error("payment_batch_not_submittable", "Only a draft batch can be submitted.");
        if (Payments.Count == 0 || TotalAmount <= 0m)
            throw Error("payment_batch_empty", "A payment batch needs at least one payment with a positive amount.");
        if (approvalInstanceId == Guid.Empty || actorId == Guid.Empty)
            throw Error("approval_request_invalid", "An approval identity and submitter are required.");

        ApprovalInstanceId = approvalInstanceId;
        SubmittedBy = actorId;
        SubmittedAt = now;
        Status = PaymentBatchStatus.PendingApproval;
        Touch(actorId, now);
    }

    public void ApplyApprovalOutcome(Guid approvalInstanceId, bool approved, Guid actorId, string? comment, DateTimeOffset now)
    {
        if (Status != PaymentBatchStatus.PendingApproval || ApprovalInstanceId != approvalInstanceId)
            return;
        if (actorId == Guid.Empty || actorId == SubmittedBy || Payments.Any(payment => payment.CreatedBy == actorId))
            throw Error("payment_batch_separation_of_duties", "A submitter or payment creator cannot approve the batch.");
        if (!approved && string.IsNullOrWhiteSpace(comment))
            throw Error("payment_batch_rejection_reason_required", "A rejection reason is required.");

        Status = approved ? PaymentBatchStatus.Approved : PaymentBatchStatus.Draft;
        ApprovedBy = approved ? actorId : null;
        ApprovedAt = approved ? now : null;
        CancelReason = approved ? null : comment!.Trim();
        ApprovalInstanceId = null;
        SubmittedBy = null;
        SubmittedAt = null;
        if (approved)
        {
            var sequence = 0;
            foreach (var payment in Payments.OrderBy(payment => payment.Id))
            {
                sequence++;
                payment.Approve($"{BatchNumber}-{sequence:00}", actorId, now);
                _pendingIntegrationEvents.Add(new PaymentScheduledV1(
                    Id,
                    payment.Id,
                    payment.PaymentNumber!,
                    payment.SupplierId,
                    ProjectId,
                    payment.ScheduledDate,
                    payment.Amount,
                    Currency,
                    payment.Allocations
                        .OrderBy(allocation => allocation.InvoiceId)
                        .Select(allocation => new PaymentScheduledAllocationV1(allocation.InvoiceId, allocation.CashAmount))
                        .ToArray()));
            }
        }
        Touch(actorId, now);
    }

    /// <summary>Marks the approved batch as handed to the bank.</summary>
    public void Release(Guid actorId, DateTimeOffset now)
    {
        if (Status != PaymentBatchStatus.Approved)
            throw Error("payment_batch_not_approved", "Only an approved batch can be released.");
        if (actorId == Guid.Empty)
            throw Error("payment_batch_actor_invalid", "A releasing actor is required.");

        foreach (var payment in Payments.OrderBy(payment => payment.Id))
        {
            payment.Release(actorId, now);
        }

        Status = PaymentBatchStatus.Released;
        ReleasedAt = now;
        ReleasedBy = actorId;
        Touch(actorId, now);
    }

    public void RecordExecution(
        Guid paymentId,
        DateOnly executedDate,
        string? bankReference,
        Guid actorId,
        DateTimeOffset now)
    {
        if (Status is not (PaymentBatchStatus.Released or PaymentBatchStatus.PartlyExecuted))
            throw Error("payment_batch_not_released", "Only a released batch can record an execution.");
        var payment = FindPayment(paymentId);
        payment.RecordExecution(executedDate, bankReference, actorId, now);
        _pendingIntegrationEvents.Add(payment.CreateExecutedEvent(reversal: false));
        RefreshExecutionStatus(actorId, now);
    }

    public void RecordFailure(Guid paymentId, string reason, Guid actorId, DateTimeOffset now)
    {
        if (Status is not (PaymentBatchStatus.Released or PaymentBatchStatus.PartlyExecuted))
            throw Error("payment_batch_not_released", "Only a released batch can record a failure.");
        if (string.IsNullOrWhiteSpace(reason))
            throw Error("payment_failure_reason_required", "A failure reason is required.");
        FindPayment(paymentId).RecordFailure(reason.Trim(), actorId, now);
        RefreshExecutionStatus(actorId, now);
    }

    /// <summary>
    /// Reverses a recorded execution. The batch and the payment keep their history; the event carries
    /// negative amounts so the ledger reverses the paid measure instead of editing it.
    /// </summary>
    public void ReverseExecution(Guid paymentId, string reason, Guid actorId, DateTimeOffset now)
    {
        if (Status is PaymentBatchStatus.Cancelled)
            throw Error("payment_batch_cancelled", "A cancelled batch cannot record a reversal.");
        if (string.IsNullOrWhiteSpace(reason))
            throw Error("payment_reversal_reason_required", "A reversal reason is required.");
        var payment = FindPayment(paymentId);
        payment.ReverseExecution(reason.Trim(), actorId, now);
        _pendingIntegrationEvents.Add(payment.CreateExecutedEvent(reversal: true));
        RefreshExecutionStatus(actorId, now);
    }

    public void Cancel(string reason, Guid actorId, DateTimeOffset now)
    {
        if (Status is PaymentBatchStatus.Cancelled or PaymentBatchStatus.Executed)
            throw Error("payment_batch_not_cancellable", "The batch is already cancelled or fully executed.");
        if (string.IsNullOrWhiteSpace(reason))
            throw Error("payment_batch_cancel_reason_required", "A cancellation reason is required.");
        if (Payments.Any(payment => payment.Status == PaymentStatus.Executed))
            throw Error("payment_batch_has_executions", "A batch with an executed payment cannot be cancelled.");

        foreach (var payment in Payments.Where(payment => payment.Status is PaymentStatus.Scheduled or PaymentStatus.Released))
        {
            payment.Cancel(actorId, now);
        }

        Status = PaymentBatchStatus.Cancelled;
        CancelReason = reason.Trim();
        ApprovalInstanceId = null;
        Touch(actorId, now);
    }

    public IReadOnlyList<object> DrainIntegrationEvents()
    {
        var events = _pendingIntegrationEvents.ToArray();
        _pendingIntegrationEvents.Clear();
        return events;
    }

    public Payment FindPayment(Guid paymentId) =>
        Payments.SingleOrDefault(payment => payment.Id == paymentId)
        ?? throw Error("payment_not_found", "The payment is not part of this batch.");

    private void RefreshExecutionStatus(Guid actorId, DateTimeOffset now)
    {
        Status = Payments.All(payment => payment.Status is PaymentStatus.Executed or PaymentStatus.Reversed)
            ? PaymentBatchStatus.Executed
            : PaymentBatchStatus.PartlyExecuted;
        Touch(actorId, now);
    }

    private void RecalculateTotal() =>
        TotalAmount = Round(Payments.Sum(payment => payment.Amount));

    private void EnsureEditable()
    {
        if (Status != PaymentBatchStatus.Draft)
            throw Error("payment_batch_not_editable", "Only a draft batch can be changed.");
    }

    private void Touch(Guid actorId, DateTimeOffset now)
    {
        UpdatedAt = now.UtcDateTime;
        UpdatedBy = actorId;
    }

    private static decimal Round(decimal amount) => Math.Round(amount, 4, MidpointRounding.AwayFromZero);
    private static DomainRuleViolation Error(string code, string message) => new($"procurement.{code}", message);
}

/// <summary>One scheduled payment inside a batch.</summary>
public sealed class Payment : ITenantScopedEntity
{
    private Payment() { }

    public Guid Id { get; private set; }
    public Guid PaymentBatchId { get; private set; }
    public TenantId TenantId { get; set; }
    public string? PaymentNumber { get; private set; }
    public Guid? BankAccountId { get; private set; }
    public string? BankNameSnapshot { get; private set; }
    public string? AccountNameSnapshot { get; private set; }
    public string? MaskedIbanSnapshot { get; private set; }
    public Guid SupplierId { get; private set; }
    public Guid ProjectId { get; private set; }
    public DateOnly ScheduledDate { get; private set; }
    public decimal Amount { get; private set; }
    public string Currency { get; private set; } = string.Empty;
    public PaymentMethod Method { get; private set; }
    public string? BankReference { get; private set; }
    public PaymentStatus Status { get; private set; }
    public DateOnly? ExecutedDate { get; private set; }
    public DateTimeOffset? ExecutedAt { get; private set; }
    public Guid? ExecutedBy { get; private set; }
    public string? FailureReason { get; private set; }
    public string? ReversalReason { get; private set; }
    public DateTime CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }
    public List<PaymentAllocation> Allocations { get; private set; } = [];

    internal static Payment Create(
        Guid id,
        Guid batchId,
        TenantId tenantId,
        PaymentInput input,
        string batchCurrency,
        Guid actorId,
        DateTimeOffset now)
    {
        if (input.SupplierId == Guid.Empty || input.ProjectId == Guid.Empty)
            throw Error("payment_identity_invalid", "A payment needs a supplier and a project.");
        if (!Enum.IsDefined(input.Method))
            throw Error("payment_method_invalid", "Payment method must be bank_transfer, cheque, cash or other.");
        if (input.Method == PaymentMethod.BankTransfer &&
            (input.BankAccountId is null || string.IsNullOrWhiteSpace(input.BankNameSnapshot) ||
             string.IsNullOrWhiteSpace(input.AccountNameSnapshot) || string.IsNullOrWhiteSpace(input.MaskedIbanSnapshot)))
            throw Error("payment_bank_account_required", "A bank transfer needs a verified bank-account snapshot.");
        if (input.ScheduledDate == default)
            throw Error("payment_date_required", "A scheduled date is required.");
        if (input.ScheduledDate < DateOnly.FromDateTime(now.UtcDateTime))
            throw Error("payment_date_in_past", "A scheduled payment date cannot be before today.");
        if (input.Allocations is null || input.Allocations.Count == 0)
            throw Error("payment_allocation_required", "A payment needs at least one invoice allocation.");

        var payment = new Payment
        {
            Id = id,
            PaymentBatchId = batchId,
            TenantId = tenantId,
            SupplierId = input.SupplierId,
            ProjectId = input.ProjectId,
            ScheduledDate = input.ScheduledDate,
            Method = input.Method,
            BankAccountId = input.BankAccountId,
            BankNameSnapshot = input.BankNameSnapshot,
            AccountNameSnapshot = input.AccountNameSnapshot,
            MaskedIbanSnapshot = input.MaskedIbanSnapshot,
            Status = PaymentStatus.Scheduled,
            Currency = batchCurrency,
            CreatedAt = now.UtcDateTime,
            CreatedBy = actorId,
            UpdatedAt = now.UtcDateTime,
            UpdatedBy = actorId
        };

        foreach (var allocation in input.Allocations)
        {
            if (allocation.InvoiceId == Guid.Empty || allocation.CashAmount <= 0m)
                throw Error("payment_allocation_invalid", "Every allocation needs an invoice and a positive cash amount.");
            if (payment.Allocations.Any(existing => existing.InvoiceId == allocation.InvoiceId))
                throw Error("payment_allocation_duplicate", "An invoice can appear only once in a payment.");
            payment.Allocations.Add(new PaymentAllocation(
                Guid.CreateVersion7(),
                id,
                tenantId,
                allocation.InvoiceId,
                allocation.CashAmount,
                allocation.PaidExVatAmount,
                allocation.SettledFraction,
                allocation.WorkPackageId));
        }

        payment.Amount = Round(payment.Allocations.Sum(allocation => allocation.CashAmount));
        if (payment.Amount <= 0m)
            throw Error("payment_amount_invalid", "A payment must have a positive amount.");
        return payment;
    }

    internal void Approve(string paymentNumber, Guid actorId, DateTimeOffset now)
    {
        if (Status != PaymentStatus.Scheduled || string.IsNullOrWhiteSpace(paymentNumber))
            throw Error("payment_not_approvable", "A scheduled payment needs a number before it is approved.");
        PaymentNumber = paymentNumber;
        Touch(actorId, now);
    }

    internal void Release(Guid actorId, DateTimeOffset now)
    {
        if (Status != PaymentStatus.Scheduled || string.IsNullOrWhiteSpace(PaymentNumber))
            throw Error("payment_not_releasable", "Only an approved scheduled payment can be released.");
        Status = PaymentStatus.Released;
        Touch(actorId, now);
    }

    internal void RecordExecution(DateOnly executedDate, string? bankReference, Guid actorId, DateTimeOffset now)
    {
        if (Status != PaymentStatus.Released)
            throw Error("payment_not_executable", "Only a released payment can be executed.");
        if (executedDate == default || actorId == Guid.Empty)
            throw Error("payment_execution_invalid", "An execution date and actor are required.");
        if ((Method is PaymentMethod.BankTransfer or PaymentMethod.Cheque) &&
            string.IsNullOrWhiteSpace(bankReference))
            throw Error("payment_bank_reference_required", "A bank reference is required for transfers and cheques.");
        ExecutedDate = executedDate;
        ExecutedAt = now;
        ExecutedBy = actorId;
        BankReference = string.IsNullOrWhiteSpace(bankReference) ? null : bankReference.Trim();
        Status = PaymentStatus.Executed;
        Touch(actorId, now);
    }

    internal void RecordFailure(string reason, Guid actorId, DateTimeOffset now)
    {
        if (Status != PaymentStatus.Released)
            throw Error("payment_not_failable", "Only a released payment can be marked failed.");
        FailureReason = reason;
        Status = PaymentStatus.Failed;
        Touch(actorId, now);
    }

    internal void ReverseExecution(string reason, Guid actorId, DateTimeOffset now)
    {
        if (Status != PaymentStatus.Executed)
            throw Error("payment_not_reversible", "Only an executed payment can be reversed.");
        ReversalReason = reason;
        Status = PaymentStatus.Reversed;
        Touch(actorId, now);
    }

    internal void Cancel(Guid actorId, DateTimeOffset now)
    {
        Status = PaymentStatus.Cancelled;
        Touch(actorId, now);
    }

    internal PaymentExecutedV1 CreateExecutedEvent(bool reversal)
    {
        var sign = reversal ? -1m : 1m;
        return new PaymentExecutedV1(
            Id,
            PaymentNumber ?? throw new InvalidOperationException("An executed payment needs its number."),
            ExecutedDate ?? throw new InvalidOperationException("An executed payment needs its execution date."),
            BankReference,
            Round(Amount * sign),
            Currency,
            Allocations
                .OrderBy(allocation => allocation.InvoiceId)
                .Select(allocation => new PaymentExecutedAllocationV1(
                    allocation.InvoiceId,
                    ProjectId,
                    allocation.WorkPackageId,
                    Round(allocation.CashAmount * sign),
                    allocation.SettledFraction,
                    Round(allocation.PaidExVatAmount * sign)))
                .ToArray(),
            reversal);
    }

    private void Touch(Guid actorId, DateTimeOffset now)
    {
        UpdatedAt = now.UtcDateTime;
        UpdatedBy = actorId;
    }

    private static decimal Round(decimal amount) => Math.Round(amount, 4, MidpointRounding.AwayFromZero);
    private static DomainRuleViolation Error(string code, string message) => new($"procurement.{code}", message);
}

/// <summary>How much of one payment settles one supplier invoice.</summary>
public sealed class PaymentAllocation : ITenantScopedEntity
{
    private PaymentAllocation() { }

    internal PaymentAllocation(
        Guid id,
        Guid paymentId,
        TenantId tenantId,
        Guid invoiceId,
        decimal cashAmount,
        decimal paidExVatAmount,
        decimal settledFraction,
        Guid? workPackageId)
    {
        Id = id;
        PaymentId = paymentId;
        TenantId = tenantId;
        InvoiceId = invoiceId;
        CashAmount = cashAmount;
        PaidExVatAmount = paidExVatAmount;
        SettledFraction = settledFraction;
        WorkPackageId = workPackageId;
    }

    public Guid Id { get; private set; }
    public Guid PaymentId { get; private set; }
    public TenantId TenantId { get; set; }
    public Guid InvoiceId { get; private set; }
    public decimal CashAmount { get; private set; }
    public decimal PaidExVatAmount { get; private set; }
    public decimal SettledFraction { get; private set; }
    public Guid? WorkPackageId { get; private set; }
}

public sealed record PaymentInput(
    Guid SupplierId,
    Guid ProjectId,
    DateOnly ScheduledDate,
    PaymentMethod Method,
    IReadOnlyList<PaymentAllocationInput> Allocations,
    Guid? BankAccountId = null,
    string? BankNameSnapshot = null,
    string? AccountNameSnapshot = null,
    string? MaskedIbanSnapshot = null);

public sealed record PaymentAllocationInput(
    Guid InvoiceId,
    decimal CashAmount,
    decimal PaidExVatAmount,
    decimal SettledFraction,
    Guid? WorkPackageId = null);

public sealed record PaymentBatchInput(
    Guid ProjectId,
    string Currency,
    IReadOnlyList<PaymentInput> Payments);
