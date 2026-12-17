using Xunit;

namespace Construction.Contracts.Integration.Tests;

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
