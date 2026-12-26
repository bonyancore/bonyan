namespace Construction.Kernel;

/// <summary>
/// Shared names for request correlation propagation across the API, outbox and Worker.
/// </summary>
public static class Correlation
{
    public const string HeaderName = "X-Correlation-ID";
    public const string CorrelationIdKey = "correlation_id";
    public const string TenantIdKey = "tenant_id";
}
