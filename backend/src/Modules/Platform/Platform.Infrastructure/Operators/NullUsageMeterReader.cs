using Construction.Platform.Core.Application.Operators;

namespace Construction.Platform.Infrastructure.Operators;

/// <summary>
/// Default R1 Lite <see cref="IUsageMeterReader"/> implementation.
/// Because UsageMeter is deferred to R1.5, this always returns <see cref="UsageVerificationStatus.Unavailable"/>
/// so downgrades cannot be blindly applied without usage verification (BR-CTL-09).
/// </summary>
public sealed class NullUsageMeterReader : IUsageMeterReader
{
    public Task<UsageVerificationResult> VerifyPlanLimitsAsync(
        Guid tenantId,
        IReadOnlyDictionary<string, decimal> targetLimits,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(UsageVerificationResult.Unavailable());
}
