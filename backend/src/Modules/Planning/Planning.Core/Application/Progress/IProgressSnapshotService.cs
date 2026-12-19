using Construction.Kernel;

namespace Construction.Planning.Core.Application.Progress;

public interface IProgressSnapshotService
{
    /// <summary>Captures (or updates) one project's daily progress snapshot.</summary>
    Task<Result> CaptureAsync(Guid projectId, DateOnly date, CancellationToken ct = default);

    /// <summary>Captures today's snapshot for every project in the current tenant.</summary>
    Task<int> CaptureDailyAsync(CancellationToken ct = default);
}
