using Construction.Platform.Contracts.Operators;

namespace Construction.Platform.Core.Application.Operators;

public enum UsageVerificationStatus
{
    Compatible,
    ExceedsUsage,
    Unavailable
}

public sealed record UsageVerificationResult(
    UsageVerificationStatus Status,
    IReadOnlyList<UsageViolationDto> Violations)
{
    public static UsageVerificationResult Unavailable() =>
        new(UsageVerificationStatus.Unavailable, []);

    public static UsageVerificationResult Compatible() =>
        new(UsageVerificationStatus.Compatible, []);

    public static UsageVerificationResult Exceeds(IReadOnlyList<UsageViolationDto> violations) =>
        new(UsageVerificationStatus.ExceedsUsage, violations);
}

/// <summary>
/// Reads tenant usage metrics to verify downgrade compatibility under BR-CTL-09.
/// UsageMeter is deferred to R1.5; in R1 Lite the default implementation returns <see cref="UsageVerificationStatus.Unavailable"/>
/// so downgrades remain unapplied until usage can be verified.
/// </summary>
public interface IUsageMeterReader
{
    Task<UsageVerificationResult> VerifyPlanLimitsAsync(
        Guid tenantId,
        IReadOnlyDictionary<string, decimal> targetLimits,
        CancellationToken cancellationToken = default);
}
