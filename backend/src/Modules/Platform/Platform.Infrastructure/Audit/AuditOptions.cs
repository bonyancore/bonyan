namespace Construction.Platform.Infrastructure.Audit;

/// <summary>
/// Configuration options for PLT-109 audit logging, advisory-lock contention, and verification job.
/// </summary>
public sealed class AuditOptions
{
    public const string SectionName = "Platform:Audit";

    /// <summary>
    /// Total monotonic deadline for acquiring the per-tenant <c>pg_try_advisory_xact_lock</c>
    /// (enforced via linked <see cref="CancellationTokenSource"/>). Default: 250 ms.
    /// </summary>
    public TimeSpan LockAcquireBudget { get; set; } = TimeSpan.FromMilliseconds(250);

    /// <summary>Initial jittered retry delay when the per-tenant lock is contended. Default: 5 ms.</summary>
    public TimeSpan InitialRetryDelay { get; set; } = TimeSpan.FromMilliseconds(5);

    /// <summary>Maximum jittered retry delay cap. Default: 30 ms.</summary>
    public TimeSpan MaxRetryDelay { get; set; } = TimeSpan.FromMilliseconds(30);

    /// <summary>Streaming page size for full-chain and bounded verification. Default: 1000 rows.</summary>
    public int VerifyBatchSize { get; set; } = 1000;

    /// <summary>Timeout for nightly <c>platform_audit_chain_verify</c> job per tenant. Default: 15 minutes.</summary>
    public TimeSpan VerifyJobTimeout { get; set; } = TimeSpan.FromMinutes(15);

    /// <summary>
    /// Optional dedicated secret key for keyed HMAC-SHA-256 fingerprinting of unknown-email login telemetry.
    /// When omitted, a domain-separated key is derived from the startup-validated <c>Identity:JwtSigningKey</c>.
    /// Never hardcoded.
    /// </summary>
    public string? TelemetryHmacKey { get; set; }
}

