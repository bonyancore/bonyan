using Construction.Kernel;
using Construction.Procurement.Contracts.Dtos;

namespace Construction.Procurement.Core.Application.Ports;

public interface IGoodsReceiptService
{
    Task<Result<GoodsReceiptDetails>> CreateAsync(Guid actorId, CreateGoodsReceiptRequest request, CancellationToken ct = default);
    Task<Result<GoodsReceiptListPage>> ListAsync(Guid projectId, Guid? purchaseOrderId, DateOnly? fromDate,
        DateOnly? toDate, int page, int pageSize, CancellationToken ct = default);
    Task<Result<GoodsReceiptDetails>> GetAsync(Guid id, CancellationToken ct = default);
    Task<Result<GoodsReceiptDetails>> UpdateAsync(Guid id, Guid actorId, UpdateGoodsReceiptRequest request, CancellationToken ct = default);
    Task<Result<GoodsReceiptDetails>> PostAsync(Guid id, Guid actorId, bool mayAcceptOver,
        string? acceptOverReason, CancellationToken ct = default);
    Task<Result<GoodsReceiptDetails>> ReverseAsync(Guid id, Guid actorId, ReverseGoodsReceiptRequest request, CancellationToken ct = default);
    Task<Result<GoodsReceiptDetails>> DiscardAsync(Guid id, Guid actorId, CancellationToken ct = default);
}
