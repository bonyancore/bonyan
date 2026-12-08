using Construction.Cost.Contracts;
using Construction.Kernel;

namespace Construction.Cost.Core.Application.Periods;

/// <summary>
/// Period use cases (CST-205): read, get-or-create, prepare, close and reopen. A close also writes the
/// snapshot row, in the same transaction as the status change.
/// </summary>
public interface ICostPeriodService
{
    Task<Result<CostPeriodDto>> GetAsync(Guid id, CancellationToken cancellationToken = default);

    Task<Result<IReadOnlyList<CostPeriodDto>>> ListAsync(
        Guid projectId, int? year, CancellationToken cancellationToken = default);

    Task<Result<CostPeriodDto>> GetOrCreateAsync(
        Guid projectId, int year, int month, Guid actorId, CancellationToken cancellationToken = default);

    Task<Result<CostPeriodDto>> PrepareAsync(
        Guid id, Guid actorId, uint? expectedRowVersion, CancellationToken cancellationToken = default);

    Task<Result<CostPeriodDto>> CloseAsync(
        Guid id, Guid actorId, uint? expectedRowVersion, CancellationToken cancellationToken = default);

    Task<Result<CostPeriodDto>> ReopenAsync(
        Guid id, Guid actorId, string? reason, uint? expectedRowVersion,
        CancellationToken cancellationToken = default);
}
