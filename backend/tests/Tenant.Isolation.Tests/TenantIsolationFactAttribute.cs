using Xunit;

namespace Construction.Tenant.Isolation.Tests;

/// <summary>
/// Runs database-backed tenant isolation tests when either Testcontainers (INTEGRATION_TESTS_ENABLED=true)
/// or Live PostgreSQL (LIVE_PG_ENABLED=true) is explicitly enabled.
/// </summary>
public sealed class TenantIsolationFactAttribute : FactAttribute
{
    public TenantIsolationFactAttribute()
    {
        if (!TenantIsolationFixture.Enabled)
        {
            Skip = "Tenant isolation database tests are disabled. Set INTEGRATION_TESTS_ENABLED=true (Docker/Testcontainers) or LIVE_PG_ENABLED=true (Live PostgreSQL) to run.";
        }
    }
}
