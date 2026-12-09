using Construction.Cost.Contracts.EarnedValue;
using Construction.Kernel;

namespace Construction.Cost.Core.Application.EarnedValue;

/// <summary>
/// CST-204 use cases: project earned value, its S-curve and the stored calculations.
/// The caller decides whether amounts may be returned; the service never accepts BAC or AC from a
/// request, and it never invents the schedule baseline.
/// </summary>
public interface IEarnedValueService
{
    Task<Result<EarnedValueView>> GetAsync(
        EarnedValueQuery query, bool includeAmounts, CancellationToken cancellationToken = default);

    Task<Result<SCurveView>> GetCurveAsync(
        EarnedValueQuery query, DateOnly to, bool includeAmounts, CancellationToken cancellationToken = default);

    Task<Result<EarnedValueSnapshotDto>> CreateSnapshotAsync(
        EarnedValueQuery query, Guid actorId, CancellationToken cancellationToken = default);

    Task<Result<EarnedValueSnapshotDto>> GetSnapshotAsync(
        Guid id, bool includeAmounts, CancellationToken cancellationToken = default);

    Task<Result<IReadOnlyList<EarnedValueSnapshotDto>>> ListSnapshotsAsync(
        Guid projectId,
        Guid? workPackageId,
        bool includeAmounts,
        CancellationToken cancellationToken = default);
}
