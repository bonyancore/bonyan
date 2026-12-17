using Construction.Kernel;
using Construction.Procurement.Contracts;

namespace Construction.Procurement.Core.Application.Ports;

/// <summary>
/// The payment-batch workflow of PRC-411: build a batch from posted supplier invoices, submit it for
/// approval, release it, record the execution of each payment and record reversals.
/// </summary>
public interface IPaymentBatchService
{
    Task<Result<PaymentBatchDetails>> CreateAsync(
        Guid actorId,
        CreatePaymentBatchRequest request,
        CancellationToken cancellationToken = default);

    Task<Result<PaymentBatchDetails>> GetAsync(
        Guid batchId,
        CancellationToken cancellationToken = default);

    Task<Result<PaymentBatchBankFile>> ExportBankFileAsync(
        Guid batchId,
        CancellationToken cancellationToken = default);

    Task<Result<PaymentBatchListPage>> ListAsync(
        Guid projectId,
        string? status,
        Guid? supplierId,
        Guid? purchaseOrderId,
        DateOnly? scheduledFrom,
        DateOnly? scheduledTo,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);

    Task<Result<PaymentBatchDetails>> SubmitAsync(
        Guid actorId,
        Guid batchId,
        CancellationToken cancellationToken = default);

    Task<Result<PaymentBatchDetails>> ReleaseAsync(
        Guid actorId,
        Guid batchId,
        CancellationToken cancellationToken = default);

    Task<Result<PaymentBatchDetails>> ExecuteAsync(
        Guid actorId,
        Guid batchId,
        Guid paymentId,
        RecordPaymentExecutionRequest request,
        CancellationToken cancellationToken = default);

    Task<Result<PaymentBatchDetails>> FailAsync(
        Guid actorId,
        Guid batchId,
        Guid paymentId,
        RecordPaymentFailureRequest request,
        CancellationToken cancellationToken = default);

    Task<Result<PaymentBatchDetails>> ReverseAsync(
        Guid actorId,
        Guid batchId,
        Guid paymentId,
        ReversePaymentRequest request,
        CancellationToken cancellationToken = default);

    Task<Result<PaymentBatchDetails>> CancelAsync(
        Guid actorId,
        Guid batchId,
        CancelPaymentBatchRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>Applies a Platform approval outcome inside the consumer's transaction.</summary>
    Task ApplyApprovalOutcomeAsync(
        Guid batchId,
        Guid approvalInstanceId,
        bool approved,
        Guid actorId,
        string? comment,
        CancellationToken cancellationToken = default);
}
