using Construction.Cash.Core.Domain;

namespace Construction.Cash.Core.Application.Ports;

/// <summary>G16: stores and reads receivable collection receipts.</summary>
public interface IReceivableReceiptRepository
{
    Task AddAsync(ReceivableReceipt receipt, CancellationToken ct = default);

    Task<IReadOnlyList<ReceivableReceipt>> ListAsync(
        Guid tenantId, Guid receivableId, CancellationToken ct = default);
}
