using System.Data.Common;
using Construction.Kernel;
using Construction.Platform.Contracts;
using Construction.Procurement.Contracts;

namespace Construction.Procurement.Infrastructure.Application;

/// <summary>
/// Bridges Procurement's document numbering and approval requests to Platform's
/// tenant-scoped <see cref="IProcurementPlatformGateway"/> inside the caller's transaction.
/// </summary>
internal sealed class ProcurementDocumentGateway(
    IProcurementPlatformGateway platform) : IProcurementDocumentGateway
{
    public Task<string> AllocateDocumentNumberAsync(
        DbConnection connection,
        DbTransaction transaction,
        string seriesCode,
        Guid recordId,
        CancellationToken cancellationToken = default)
    {
        var (mappedSeries, recordType) = seriesCode switch
        {
            "PRC_GRN" => ("GRN", ProcurementApprovalRecordTypes.GoodsReceipt),
            "PRC_RN" => ("RTN", ProcurementApprovalRecordTypes.GoodsReceipt),
            "PRC_RFQ" => ("RFQ", ProcurementApprovalRecordTypes.Rfq),
            "PRC_QT" => ("QT", ProcurementApprovalRecordTypes.Quotation),
            "PRC_SI" => ("INV", ProcurementApprovalRecordTypes.SupplierInvoice),
            "PRC_PB" => ("PAY", ProcurementApprovalRecordTypes.PaymentBatch),
            _ => throw new ArgumentException($"Unknown procurement document series '{seriesCode}'.", nameof(seriesCode))
        };

        return platform.AllocateDocumentNumberAsync(
            connection, transaction, mappedSeries, recordType, recordId, cancellationToken);
    }

    public Task<Result<Guid>> RequestApprovalAsync(
        DbConnection connection,
        DbTransaction transaction,
        Guid actorId,
        string recordType,
        Guid recordId,
        Guid projectId,
        decimal amount,
        string currency,
        CancellationToken cancellationToken = default) =>
        platform.RequestDocumentApprovalAsync(
            connection, transaction, recordType, actorId, recordId, projectId, amount, currency, cancellationToken);
}
