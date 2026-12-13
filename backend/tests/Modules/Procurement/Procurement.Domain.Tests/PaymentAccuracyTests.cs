using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Procurement.Core.Domain.Payments;
using Construction.Procurement.Core.Domain.SupplierInvoices;
using Xunit;

namespace Construction.Procurement.Domain.Tests;

public sealed class PaymentAccuracyTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = DateOnly.FromDateTime(Now.UtcDateTime);

    [Fact]
    public void Allocation_StoresSettledFractionToTwelveDecimalPlaces()
    {
        var invoice = CreateApprovedInvoice();

        var allocation = PaymentAllocator.Allocate(invoice, 1m);

        Assert.Equal(0.000909090909m, allocation.SettledFraction);
    }

    [Fact]
    public void FinalAllocation_UsesRemainderSoExVatTotalsExactlyToInvoiceSubtotal()
    {
        var invoice = CreateApprovedInvoice();

        var first = PaymentAllocator.Allocate(invoice, 366.6667m);
        var second = PaymentAllocator.Allocate(
            invoice, 366.6667m, first.CashAmount, first.PaidExVatAmount);
        var third = PaymentAllocator.Allocate(
            invoice,
            366.6666m,
            first.CashAmount + second.CashAmount,
            first.PaidExVatAmount + second.PaidExVatAmount);

        Assert.Equal(invoice.SubtotalAmount,
            first.PaidExVatAmount + second.PaidExVatAmount + third.PaidExVatAmount);
        Assert.Equal(invoice.TotalAmount,
            first.CashAmount + second.CashAmount + third.CashAmount);
    }

    [Fact]
    public void Allocation_RejectsInvoicesThatHaveNotBeenApprovedForPayment()
    {
        var invoice = CreateDraftInvoice();

        var error = Assert.Throws<DomainRuleViolation>(() => PaymentAllocator.Allocate(invoice, 10m));

        Assert.Equal("procurement.payment_invoice_not_approved", error.Code);
    }

    [Fact]
    public void BankTransferExecution_RequiresBankReference()
    {
        var actor = Guid.NewGuid();
        var approver = Guid.NewGuid();
        var batch = CreateBatchWithPayment(actor, PaymentMethod.BankTransfer);
        batch.SubmitForApproval(Guid.NewGuid(), actor, Now);
        batch.ApplyApprovalOutcome(batch.ApprovalInstanceId!.Value, true, approver, null, Now.AddMinutes(1));
        batch.Release(actor, Now.AddMinutes(2));

        var paymentId = Assert.Single(batch.Payments).Id;
        var error = Assert.Throws<DomainRuleViolation>(() =>
            batch.RecordExecution(paymentId, Today, null, actor, Now.AddMinutes(3)));

        Assert.Equal("procurement.payment_bank_reference_required", error.Code);
    }

    [Fact]
    public void PaymentCreator_CannotApproveTheirOwnBatch()
    {
        var creator = Guid.NewGuid();
        var batch = CreateBatchWithPayment(creator, PaymentMethod.Cash);
        var approvalId = Guid.NewGuid();
        batch.SubmitForApproval(approvalId, creator, Now);

        var error = Assert.Throws<DomainRuleViolation>(() =>
            batch.ApplyApprovalOutcome(approvalId, true, creator, null, Now.AddMinutes(1)));

        Assert.Equal("procurement.payment_batch_separation_of_duties", error.Code);
    }

    [Fact]
    public void Approval_PublishesScheduledEventOnceAndReleaseDoesNotDuplicateIt()
    {
        var creator = Guid.NewGuid();
        var batch = CreateBatchWithPayment(creator, PaymentMethod.Cash);
        var approvalId = Guid.NewGuid();
        batch.SubmitForApproval(approvalId, creator, Now);
        batch.ApplyApprovalOutcome(approvalId, true, Guid.NewGuid(), null, Now.AddMinutes(1));

        var scheduled = Assert.IsType<Construction.Procurement.Contracts.Events.PaymentScheduledV1>(
            Assert.Single(batch.PendingIntegrationEvents));
        Assert.Equal(Assert.Single(batch.Payments).PaymentNumber, scheduled.PaymentNumber);

        batch.DrainIntegrationEvents();
        batch.Release(creator, Now.AddMinutes(2));

        Assert.Empty(batch.PendingIntegrationEvents);
        Assert.Equal(PaymentStatus.Released, Assert.Single(batch.Payments).Status);
    }

    [Fact]
    public void ScheduledPayment_CannotBeBeforeToday()
    {
        var batch = PaymentBatch.Create(Guid.NewGuid(), TenantId.New(), "PAY-1",
            Guid.NewGuid(), "EGP", Guid.NewGuid(), Now);
        var payment = new PaymentInput(Guid.NewGuid(), batch.ProjectId, Today.AddDays(-1),
            PaymentMethod.Cash, [new PaymentAllocationInput(Guid.NewGuid(), 10m, 9m, 0.5m)]);

        var error = Assert.Throws<DomainRuleViolation>(() => batch.AddPayment(payment, Guid.NewGuid(), Now));

        Assert.Equal("procurement.payment_date_in_past", error.Code);
    }

    private static PaymentBatch CreateBatchWithPayment(Guid actor, PaymentMethod method)
    {
        var projectId = Guid.NewGuid();
        var batch = PaymentBatch.Create(Guid.NewGuid(), TenantId.New(), "PAY-1",
            projectId, "EGP", actor, Now);
        var bankAccountId = method == PaymentMethod.BankTransfer ? Guid.NewGuid() : (Guid?)null;
        batch.AddPayment(new PaymentInput(
            Guid.NewGuid(),
            projectId,
            Today.AddDays(1),
            method,
            [new PaymentAllocationInput(Guid.NewGuid(), 100m, 86m, 0.5m)],
            bankAccountId,
            bankAccountId.HasValue ? "Bank" : null,
            bankAccountId.HasValue ? "Supplier" : null,
            bankAccountId.HasValue ? "************1234" : null), actor, Now);
        return batch;
    }

    private static SupplierInvoice CreateDraftInvoice() => SupplierInvoice.CreateDraft(
        Guid.NewGuid(),
        TenantId.New(),
        Guid.NewGuid(),
        Guid.NewGuid(),
        Guid.NewGuid(),
        Guid.NewGuid(),
        "SUP-INV-001",
        Today,
        Today.AddDays(30),
        "EGP",
        40m,
        null,
        Guid.NewGuid(),
        Now,
        [new SupplierInvoiceLineInput(Guid.NewGuid(), 1, "Cement", 10m, "BAG", 100m, 14m)]);

    private static SupplierInvoice CreateApprovedInvoice()
    {
        var actor = Guid.NewGuid();
        var approver = Guid.NewGuid();
        var invoice = CreateDraftInvoice();
        var line = Assert.Single(invoice.Lines);
        invoice.Match("PRC_SI-1", Guid.NewGuid(),
            new Dictionary<Guid, ThreeWayMatchResult>
            {
                [line.Id] = new(InvoiceMatchLineResult.Matched, 10m, 0m, 0m, 0m, 1000m)
            }, actor, Now);
        var approvalId = Guid.NewGuid();
        invoice.SubmitForApproval(approvalId, actor, Now.AddMinutes(1));
        invoice.ApplyApprovalOutcome(approvalId, true, approver, null, Now.AddMinutes(2));
        return invoice;
    }
}
