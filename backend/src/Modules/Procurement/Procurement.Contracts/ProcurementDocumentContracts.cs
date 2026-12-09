using System.Data.Common;
using Construction.Kernel;

namespace Construction.Procurement.Contracts;

/// <summary>
/// Platform-owned number-series and approval operations required by Procurement documents.
/// Until Platform implements the PRC_GRN / PRC_SI / PRC_PB series and record types, those
/// lifecycle actions remain unavailable; Procurement does not allocate substitute numbers.
/// </summary>
public interface IProcurementDocumentGateway
{
    Task<string> AllocateDocumentNumberAsync(DbConnection connection, DbTransaction transaction,
        string seriesCode, Guid recordId, CancellationToken cancellationToken = default);

    Task<Result<Guid>> RequestApprovalAsync(DbConnection connection, DbTransaction transaction,
        Guid actorId, string recordType, Guid recordId, Guid projectId, decimal amount, string currency,
        CancellationToken cancellationToken = default);
}

public static class ProcurementDocumentTypes
{
    public const string GoodsReceipt = "procurement.goods_receipt";
    public const string SupplierInvoice = "procurement.supplier_invoice";
}
