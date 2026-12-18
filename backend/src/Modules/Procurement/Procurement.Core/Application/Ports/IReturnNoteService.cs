using Construction.Kernel;
using Construction.Procurement.Contracts.Dtos;

namespace Construction.Procurement.Core.Application.Ports;

public interface IReturnNoteService
{
    Task<Result<ReturnNoteDetails>> CreateAsync(Guid actorId, CreateReturnNoteRequest request, CancellationToken ct = default);
    Task<Result<ReturnNoteDetails>> UpdateAsync(Guid id, Guid actorId, UpdateReturnNoteRequest request, CancellationToken ct = default);
    Task<Result<ReturnNoteDetails>> GetAsync(Guid id, CancellationToken ct = default);
    Task<Result<ReturnNoteListPage>> ListAsync(Guid projectId, Guid? goodsReceiptId, int page, int pageSize, CancellationToken ct = default);
    Task<Result<ReturnNoteDetails>> PostAsync(Guid id, Guid actorId, CancellationToken ct = default);
    Task<Result<ReturnNoteDetails>> CancelAsync(Guid id, Guid actorId, CancelReturnNoteRequest request, CancellationToken ct = default);
}
