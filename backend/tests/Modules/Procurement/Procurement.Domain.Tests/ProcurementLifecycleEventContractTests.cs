using System.Globalization;
using System.Reflection;
using System.Text.Json;
using Construction.Messaging;
using Construction.Procurement.Contracts.Events;
using Xunit;

namespace Construction.Procurement.Domain.Tests;

public sealed class ProcurementLifecycleEventContractTests
{
    private static readonly JsonSerializerOptions CamelCase = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    private static readonly Guid Id = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid ProjectId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid SupplierId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly DateOnly Today = new(2026, 12, 8);

    public static TheoryData<string, object> Samples => new()
    {
        { SupplierInvoiceRegisteredV1.EventTypeName, new SupplierInvoiceRegisteredV1(Id, "PRC_SI-1", "SUP-1",
            ProjectId, SupplierId, Id, 100m, "EGP", "matched") },
        { SupplierInvoiceMatchedV1.EventTypeName, new SupplierInvoiceMatchedV1(Id, "PRC_SI-1", "SUP-1",
            ProjectId, SupplierId, Id, 100m, "EGP", "matched",
            [new SupplierInvoiceMatchedLineV1(Id, 1m, 1m, "matched", 0m, 100m)]) },
        { SupplierInvoiceDisputedV1.EventTypeName, new SupplierInvoiceDisputedV1(Id, "PRC_SI-1", "SUP-1",
            ProjectId, SupplierId, Id, 100m, "EGP", "price mismatch") },
        { PaymentScheduledV1.EventTypeName, new PaymentScheduledV1(Id, Id, "PRC-PAY-1", SupplierId,
            ProjectId, Today.AddDays(5), 100m, "EGP", [new PaymentScheduledAllocationV1(Id, 100m)]) },
        { PaymentExecutedV1.EventTypeName, new PaymentExecutedV1(Id, "PRC-PAY-1", Today, "BANK-1", 100m,
            "EGP", [new PaymentExecutedAllocationV1(Id, ProjectId, null, 100m, 1m, 86m)], false) },
        { PaymentExecutedV1.EventTypeName, new PaymentExecutedV1(Id, "PRC-PAY-1", Today, "BANK-1", -100m,
            "EGP", [new PaymentExecutedAllocationV1(Id, ProjectId, null, -100m, 1m, -86m)], true) }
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
    public void EveryNewLifecycleEventHasASchemaFile()
    {
        var eventTypes = new[]
        {
            typeof(SupplierInvoiceRegisteredV1), typeof(SupplierInvoiceMatchedV1), typeof(SupplierInvoiceDisputedV1),
            typeof(PaymentScheduledV1), typeof(PaymentExecutedV1)
        };

        Assert.All(eventTypes, type =>
        {
            var eventType = type.GetCustomAttribute<EventTypeAttribute>()?.EventType;
            Assert.False(string.IsNullOrWhiteSpace(eventType));
            Assert.True(File.Exists(SchemaPath(eventType!)), $"Missing schema for {eventType}.");
        });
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
