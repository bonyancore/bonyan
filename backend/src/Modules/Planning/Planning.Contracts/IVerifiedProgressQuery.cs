namespace Construction.Planning.Contracts;

/// <summary>Verified progress as it stands now, in percent (0-100). Null when nothing is verified.</summary>
public interface IVerifiedProgressQuery
{
    Task<VerifiedProgressDto?> GetAsync(Guid projectId, CancellationToken ct = default);
}

public sealed record VerifiedProgressDto(decimal ProjectPct, IReadOnlyDictionary<Guid, decimal> WorkPackagePct);
