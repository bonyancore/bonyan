using Xunit;

namespace Construction.Core.Integration.Tests;

/// <summary>
/// Skips the test when INTEGRATION_TESTS_ENABLED != "true".
/// Set the env var to run against a real PostgreSQL container.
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
