using Xunit;

namespace Construction.Cash.Integration.Tests;

public sealed class CashPostgresFactAttribute : FactAttribute
{
    public CashPostgresFactAttribute()
    {
        if (!string.Equals(
                Environment.GetEnvironmentVariable("INTEGRATION_TESTS_ENABLED"),
                "true",
                StringComparison.OrdinalIgnoreCase))
        {
            Skip = "Set INTEGRATION_TESTS_ENABLED=true to run integration tests.";
        }
    }
}
