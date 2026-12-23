using Construction.Kernel;
using Construction.Procurement.Contracts;

namespace Construction.Procurement.Core.Application.Ports;

/// <summary>
/// The purchase-order workflow of PRC-408: create a draft, edit it, submit it to Platform approvals,
/// apply the approval outcome, issue it, amend it and cancel it. Every state change publishes its
/// integration event through the Procurement outbox inside the same transaction.
/// </summary>
public interface IPurchaseOrderService
{
    Task<Result<PurchaseOrderDetails>> CreateAsync(
        Guid actorId,
        CreatePurchaseOrderRequest request,
        CancellationToken cancellationToken = default);

    Task<Result<PurchaseOrderDetails>> GetAsync(
        Guid purchaseOrderId,
        CancellationToken cancellationToken = default);

    Task<Result<PurchaseOrderListPage>> ListAsync(
        Guid projectId,
        Guid? supplierId,
        string? status,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);

    Task<Result<PurchaseOrderDetails>> ReplaceDraftAsync(
        Guid actorId,
        Guid purchaseOrderId,
        uint? expectedVersion,
        PurchaseOrderVersionRequest request,
        CancellationToken cancellationToken = default);

    Task<Result<PurchaseOrderDetails>> SubmitAsync(
        Guid actorId,
        Guid purchaseOrderId,
        CancellationToken cancellationToken = default);

    Task<Result<PurchaseOrderDetails>> IssueAsync(
        Guid actorId,
        Guid purchaseOrderId,
        CancellationToken cancellationToken = default);

    Task<Result<PurchaseOrderDetails>> CreateAmendmentAsync(
        Guid actorId,
        Guid purchaseOrderId,
        uint? expectedVersion,
        CreatePurchaseOrderAmendmentRequest request,
        CancellationToken cancellationToken = default);

    Task<Result<PurchaseOrderDetails>> ReplaceAmendmentAsync(
        Guid actorId,
        Guid purchaseOrderId,
        uint? expectedVersion,
        PurchaseOrderVersionRequest request,
        CancellationToken cancellationToken = default);

    Task<Result<PurchaseOrderDetails>> CancelAsync(
        Guid actorId,
        Guid purchaseOrderId,
        uint? expectedVersion,
        CancelPurchaseOrderRequest request,
        CancellationToken cancellationToken = default);

    Task<Result<PurchaseOrderDetails>> AcknowledgeAsync(
        Guid actorId,
        Guid purchaseOrderId,
        CancellationToken cancellationToken = default);

    Task<Result<PurchaseOrderDetails>> ShortCloseAsync(
        Guid actorId,
        Guid purchaseOrderId,
        uint? expectedVersion,
        ShortClosePurchaseOrderRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Applies a Platform approval outcome. The caller owns the transaction, so the consumer and this
    /// write share one commit.
    /// </summary>
    Task ApplyApprovalOutcomeAsync(
        Guid purchaseOrderId,
        Guid approvalInstanceId,
        bool approved,
        Guid actorId,
        string? comment,
        CancellationToken cancellationToken = default);
}
