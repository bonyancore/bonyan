using System.Text.Json;
using Construction.Planning.Contracts.Events;
using Xunit;

namespace Construction.Planning.Domain.Tests;

public sealed class PlanningEventContractTests
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    [Fact]
    public void Verified_progress_payload_matches_schema_property_names()
    {
        var id = Guid.NewGuid();
        AssertPayloadNames("planning.progress.verified.v1.schema.json",
            new ProgressVerifiedV1(id, 1, id, id, null, new DateOnly(2026, 12, 5), 5, 5, "m2",
                50, 50, 25, "equal", new DateOnly(2026, 12, 5), id, false, false, null));
    }

    [Fact]
    public void Recorded_progress_payload_matches_schema_property_names()
    {
        var id = Guid.NewGuid();
        AssertPayloadNames("planning.progress.recorded.v1.schema.json",
            new ProgressRecordedV1(id, 1, id, id, null, new DateOnly(2026, 12, 5), "quantity", 5m, 5m, "m2",
                50m, id, null, null));
    }

    [Fact]
    public void Confirmed_request_payload_matches_schema_property_names()
    {
        var id = Guid.NewGuid();
        var date = new DateOnly(2026, 12, 5);
        AssertPayloadNames("planning.site_request.confirmed.v1.schema.json",
            new SiteRequestConfirmedV1(id, "SR-0001", "material", id, "EGP", null, null, date, "normal",
                id, Guid.NewGuid(), "unknown", false, null,
                [new ConfirmedSiteRequestLineV1(id, 1, id, null, "cement", null, 5, "bag", date, 10, [])]));
    }

    [Fact]
    public void Daily_report_payload_matches_schema_property_names()
    {
        var id = Guid.NewGuid();
        AssertPayloadNames("planning.daily_report.submitted.v1.schema.json",
            new DailyReportSubmittedV1(id, "DR-0001", new DateOnly(2026, 12, 5), "clear", false,
                4, 0, 0, 0, false, [], id));
    }

    [Fact]
    public void Baseline_payloads_match_schema_property_names()
    {
        var id = Guid.NewGuid();
        var date = new DateOnly(2027, 1, 3);
        BaselineWorkPackageV1[] packages = [new(id, date, date, 1, [new BaselinePointV1(date, 0)])];
        AssertPayloadNames("planning.schedule.baselined.v1.schema.json",
            new ScheduleBaselinedV1(id, id, "BL-01", 1, date, date, 1, true, packages, []));
        AssertPayloadNames("planning.schedule.revised.v1.schema.json",
            new ScheduleRevisedV1(id, id, "BL-02", 2, date, date, 1, true, packages, [], id, "client change", null, 0));
    }

    private static void AssertPayloadNames<T>(string schemaName, T payload)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Schemas", schemaName);
        using var schema = JsonDocument.Parse(File.ReadAllText(path));
        using var json = JsonDocument.Parse(JsonSerializer.Serialize(payload, JsonOptions));
        var fields = json.RootElement.EnumerateObject().Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
        var allowed = schema.RootElement.GetProperty("properties").EnumerateObject()
            .Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
        var required = schema.RootElement.GetProperty("required").EnumerateArray()
            .Select(e => e.GetString()!).ToHashSet(StringComparer.Ordinal);
        Assert.Subset(allowed, fields);
        Assert.Subset(fields, required);
        Assert.DoesNotContain("aggregateId", fields);
    }
}
