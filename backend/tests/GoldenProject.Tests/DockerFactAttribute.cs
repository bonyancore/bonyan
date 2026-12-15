using Xunit;

namespace Construction.GoldenProject.Tests;

/// <summary>Needs Docker. Skipped unless INTEGRATION_TESTS_ENABLED=true, like the other live suites.</summary>
public sealed class DockerFactAttribute : FactAttribute
{
    public DockerFactAttribute()
    {
        if (!GoldenFixture.Enabled)
        {
            Skip = "Set INTEGRATION_TESTS_ENABLED=true to run integration tests.";
        }
    }
}
