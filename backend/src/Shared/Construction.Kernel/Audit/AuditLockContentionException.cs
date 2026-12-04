namespace Construction.Kernel.Audit;

/// <summary>
/// Thrown when <c>pg_try_advisory_xact_lock</c> cannot acquire the per-tenant audit hash-chain lock
/// within the configured bounded deadline (PLT-109). Mapped to HTTP 503 with <c>Retry-After: 1</c>.
/// </summary>
public sealed class AuditLockContentionException : Exception
{
    public const string DefaultErrorCode = "platform.audit_lock_busy";

    public Guid TenantId { get; }
    public TimeSpan Elapsed { get; }
    public string ErrorCode { get; } = DefaultErrorCode;

    public AuditLockContentionException(Guid tenantId, TimeSpan elapsed, Exception? innerException = null)
        : base(
            $"Audit hash-chain lock for tenant '{tenantId}' could not be acquired within {elapsed.TotalMilliseconds:F0} ms.",
            innerException)
    {
        TenantId = tenantId;
        Elapsed = elapsed;
    }
}

