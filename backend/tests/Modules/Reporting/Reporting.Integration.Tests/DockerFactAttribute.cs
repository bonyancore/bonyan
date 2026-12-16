using Xunit;

namespace Construction.Reporting.Integration.Tests;

/// <summary>
/// A fact that needs the real PostgreSQL server. Skipped unless INTEGRATION_TESTS_ENABLED=true,
/// which is the same switch the other modules' live suites use.
/// </summary>
public sealed class DockerFactAttribute : FactAttribute
{
    public DockerFactAttribute()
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
