namespace Construction.Procurement.Contracts;

public interface IProcurementPortfolioQuery
{
    Task<IReadOnlyList<ProjectProcurementSummary>> GetPortfolioAsync(
        IReadOnlyCollection<Guid> projectIds,
        DateOnly asOf,
        CancellationToken ct = default);
}

public sealed record ProjectProcurementSummary(
    Guid ProjectId,
    int PendingPurchaseRequests,
    int PendingPurchaseOrders,
    int PendingGoodsReceipts,
    int OverdueDeliveries,
    int SupplierInvoiceExceptions,
    int PendingPaymentBatches);