using System.Text.Json;
using Construction.Messaging;
using Construction.Planning.Contracts.Events;
using Xunit;

namespace Construction.Cost.Integration.Tests.EarnedValue;

/// <summary>
/// The consumer side of the real Planning contract: the event type name, the registered schema file
/// and the payload the Cost projection actually reads. A fake envelope is never used as producer
/// proof; this file only pins the contract the producer publishes.
/// </summary>
public sealed class ProgressVerifiedContractTests
{
    private static readonly JsonSerializerOptions CamelCase = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false
    };

    [Fact]
    public void The_event_type_name_matches_its_schema_file()
    {
        Assert.Equal("planning.progress.verified.v1", EventTypeAttribute.GetEventType<ProgressVerifiedV1>());
        Assert.True(File.Exists(SchemaPath("planning.progress.verified.v1.schema.json")));
    }

    [Fact]
    public void A_payload_with_the_fields_cost_reads_validates_against_the_producer_schema()
    {
        var payload = new ProgressVerifiedV1(
            Guid.CreateVersion7(),
            1,
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            null,
            new DateOnly(2026, 11, 30),
            null,
            null,
            null,
            40m,
            40m,
            40m,
            "budget",
            new DateOnly(2026, 11, 30),
            Guid.CreateVersion7(),
            false,
            false,
            null);

        var json = JsonSerializer.Serialize(payload, CamelCase);
        var result = JsonSchemaValidator.Validate(json, LoadSchema("planning.progress.verified.v1.schema.json"));

        Assert.True(result.IsValid, string.Join("; ", result.Errors));
    }

    [Fact]
    public void A_percentage_sent_as_text_fails_the_contract()
    {
        // The repository validator supports type, required, enum and format, not numeric bounds; the
        // bound itself is enforced by the projection (EarnedValueProjectionTests).
        var json = JsonSerializer.Serialize(new
        {
            progressRecordId = Guid.CreateVersion7(),
            version = 1,
            workPackageId = Guid.CreateVersion7(),
            activityId = Guid.CreateVersion7(),
            zoneId = (Guid?)null,
            entryDate = "2026-11-30",
            verifiedQty = (decimal?)null,
            verifiedCumulativeQty = (decimal?)null,
            unitCode = (string?)null,
            activityPctVerified = "forty",
            wpPctVerified = 40m,
            projectPctVerified = 40m,
            weightBasis = "budget",
            asOfDate = "2026-11-30",
            verifiedBy = Guid.CreateVersion7(),
            selfVerified = false,
            autoVerified = false,
            supersedesProgressRecordId = (Guid?)null
        }, CamelCase);

        var result = JsonSchemaValidator.Validate(json, LoadSchema("planning.progress.verified.v1.schema.json"));

        Assert.False(result.IsValid);
    }

    [Fact]
    public void A_payload_missing_a_required_field_fails_the_contract()
    {
        var json = JsonSerializer.Serialize(new { progressRecordId = Guid.CreateVersion7(), version = 1 }, CamelCase);

        var result = JsonSchemaValidator.Validate(json, LoadSchema("planning.progress.verified.v1.schema.json"));

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.Contains("workPackageId", StringComparison.Ordinal));
    }

    private static string LoadSchema(string fileName) => File.ReadAllText(SchemaPath(fileName));

    private static string SchemaPath(string fileName) =>
        Path.Combine(RepositoryRoot(), "contracts", "events", fileName);

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null
               && !File.Exists(Path.Combine(directory.FullName, "backend", "Construction.sln")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName
            ?? throw new InvalidOperationException("Could not locate the repository root (backend/Construction.sln).");
    }
}
