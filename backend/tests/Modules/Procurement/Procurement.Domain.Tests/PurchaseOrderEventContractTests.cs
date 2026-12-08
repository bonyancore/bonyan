using System.Reflection;
using System.Globalization;
using System.Text.Json;
using Construction.Messaging;
using Construction.Procurement.Contracts.Events;
using Xunit;

namespace Construction.Procurement.Domain.Tests;

public sealed class PurchaseOrderEventContractTests
{
    private static readonly JsonSerializerOptions CamelCase = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    private static readonly Guid Id = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid ProjectId = Guid.Parse("22222222-2222-2222-2222-222222222222");

    public static TheoryData<string, object> Samples => new()
    {
        { PurchaseOrderIssuedV1.EventTypeName, new PurchaseOrderIssuedV1(
            Id, "PO-0001", 1, ProjectId, Id, DateTimeOffset.Parse("2026-12-08T12:00:00Z", CultureInfo.InvariantCulture),
            new DateOnly(2026, 12, 8), "net_30", 30, 1000m, 1000m, "EGP", 1m,
            [new PurchaseOrderIssuedLineV1(1, Id, null, Id, ProjectId, 10m, "BAG", 100m, 0m,
                1000m, 1000m, 100m, 2, new DateOnly(2026, 12, 10))]) },
        { PurchaseOrderChangedV1.EventTypeName, new PurchaseOrderChangedV1(
            Id, 2, 1, "amendment", "updated quantity", 200m,
            [new PurchaseOrderChangedLineV1(1, Id, null, Id, ProjectId, 12m, "BAG", 100m, 0m,
                1200m, 1200m, 200m, 100m, 2, new DateOnly(2026, 12, 10))]) },
        { PurchaseOrderCancelledV1.EventTypeName, new PurchaseOrderCancelledV1(
            Id, 2, "duplicate order", 1200m,
            [new PurchaseOrderCancelledLineV1(1, Id, ProjectId, 1200m)]) }
    };

    [Theory]
    [MemberData(nameof(Samples))]
    public void Payload_ValidatesAgainstItsPublishedSchema(string expectedType, object payload)
    {
        var eventType = payload.GetType().GetCustomAttribute<EventTypeAttribute>()!.EventType;
        Assert.Equal(expectedType, eventType);

        var result = JsonSchemaValidator.Validate(
            JsonSerializer.Serialize(payload, payload.GetType(), CamelCase),
            File.ReadAllText(SchemaPath(eventType)));

        Assert.True(result.IsValid, string.Join("; ", result.Errors));
    }

    [Fact]
    public void EveryPoEventHasARegisteredContractAndSchema()
    {
        var types = new[] { typeof(PurchaseOrderIssuedV1), typeof(PurchaseOrderChangedV1), typeof(PurchaseOrderCancelledV1) };

        Assert.All(types, type =>
        {
            var eventType = type.GetCustomAttribute<EventTypeAttribute>()?.EventType;
            Assert.False(string.IsNullOrWhiteSpace(eventType));
            Assert.True(File.Exists(SchemaPath(eventType!)), $"Missing schema for {eventType}.");
        });
    }

    [Fact]
    public void SchemasRejectExtraAndMissingProperties()
    {
        var schema = File.ReadAllText(SchemaPath(PurchaseOrderCancelledV1.EventTypeName));
        var sample = JsonSerializer.Serialize(new PurchaseOrderCancelledV1(
            Id, 2, "duplicate order", 1200m,
            [new PurchaseOrderCancelledLineV1(1, Id, ProjectId, 1200m)]), CamelCase);

        Assert.True(JsonSchemaValidator.Validate(sample, schema).IsValid);
        Assert.False(JsonSchemaValidator.Validate(sample[..^1] + ",\"extra\":1}", schema).IsValid);
        Assert.False(JsonSchemaValidator.Validate("{}", schema).IsValid);
    }

    private static string SchemaPath(string eventType) => Path.Combine(
        RepositoryRoot(), "backend", "src", "Modules", "Procurement", "Procurement.Contracts", "Events", "Schemas",
        eventType["procurement.".Length..] + ".schema.json");

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "backend", "Construction.sln")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }
}
