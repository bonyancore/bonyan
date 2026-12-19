using Construction.Kernel;
using Construction.Planning.Contracts.Dtos;

namespace Construction.Planning.Core.Application.Progress;

public interface IProgressEntryService
{
    Task<Result<ProgressEntryDto>> CreateAsync(Guid actor, CreateProgressEntryInput input, CancellationToken ct = default);
    Task<Result<ProgressEntryDto>> CreateInTransactionAsync(Guid actor, CreateProgressEntryInput input, CancellationToken ct = default);
    Task<Result<ProgressEntryDto>> GetAsync(Guid id, CancellationToken ct = default);
    Task<Result<IReadOnlyList<ProgressEntryDto>>> ListAsync(Guid projectId, bool queue, CancellationToken ct = default);
    Task<Result<ProgressEntryDto>> CorrectAsync(Guid actor, Guid id, uint? version, CorrectProgressEntryInput input, CancellationToken ct = default);
    Task<Result<IReadOnlyList<ProgressEntryDto>>> BulkVerifyAsync(Guid actor, IReadOnlyList<Guid> ids, CancellationToken ct = default);
    Task<Result<ProgressEntryDto>> VerifyAsync(Guid actor, Guid id, uint? version, VerifyProgressEntryInput input, CancellationToken ct = default);
    Task<Result<ProgressEntryDto>> RejectAsync(Guid actor, Guid id, uint? version, string reason, CancellationToken ct = default);
}
