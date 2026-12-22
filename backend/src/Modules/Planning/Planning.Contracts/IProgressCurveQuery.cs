using Construction.Kernel;

namespace Construction.Planning.Contracts;

/// <summary>Daily S-curve points (planned, reported and verified percentages per project).</summary>
public interface IProgressCurveQuery
{
    Task<Result<IReadOnlyList<ProgressCurvePointDto>>> GetCurveAsync(
        Guid projectId, DateOnly from, DateOnly to, CancellationToken ct = default);
}

public sealed record ProgressCurvePointDto(DateOnly Date, decimal? PlannedPct, decimal ReportedPct, decimal VerifiedPct);
