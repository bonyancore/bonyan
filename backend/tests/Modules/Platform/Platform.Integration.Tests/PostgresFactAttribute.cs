using Xunit;

namespace Construction.Platform.Integration.Tests;

/// <summary>
/// Runs only when <c>INTEGRATION_TESTS_ENABLED=true</c>, like the other suites that need a live server.
/// </summary>
public sealed class PostgresFactAttribute : FactAttribute
{
    public PostgresFactAttribute()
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
