namespace Construction.Planning.Contracts;

/// <summary>Planned progress from the current approved baseline. Percentages only, never amounts.</summary>
public interface IPlannedProgressQuery
{
    /// <summary>Null when the project (or work package) has no approved baseline.</summary>
    Task<decimal?> GetPlannedPercentAsync(
        Guid projectId, DateOnly asOf, Guid? workPackageId = null, CancellationToken cancellationToken = default);

    /// <summary>Every baselined work package at once, so a report does not ask one by one.</summary>
    Task<IReadOnlyDictionary<Guid, decimal>> GetWorkPackagePercentsAsync(
        Guid projectId, DateOnly asOf, CancellationToken cancellationToken = default);

    Task<BaselineCurveDto?> GetCurveAsync(Guid baselineId, CancellationToken cancellationToken = default);
}

public sealed record BaselineCurveDto(Guid BaselineId, IReadOnlyList<PlannedPointDto> Points);

public sealed record PlannedPointDto(Guid? WorkPackageId, DateOnly Date, decimal PlannedPct);
