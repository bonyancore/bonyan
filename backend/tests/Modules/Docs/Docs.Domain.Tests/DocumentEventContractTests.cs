using System.Reflection;
using System.Text.Json;
using Construction.Docs.Contracts.Events;
using Construction.Messaging;
using Xunit;

namespace Construction.Docs.Domain.Tests;

public sealed class DocumentEventContractTests
{
    private static readonly JsonSerializerOptions CamelCase = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    [Fact]
    public void ApprovedEvent_PayloadValidatesAgainstItsPublishedSchema()
    {
        var documentId = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var payload = new DocumentRevisionApprovedV1(documentId, Guid.NewGuid(), Guid.NewGuid(), 1, "A",
            Guid.NewGuid(), "drawing", "A", "approved", Guid.NewGuid(),
            new DateTime(2026, 12, 19, 12, 0, 0, DateTimeKind.Utc));

        var eventType = payload.GetType().GetCustomAttribute<EventTypeAttribute>()!.EventType;
        Assert.Equal(DocumentRevisionApprovedV1.EventTypeName, eventType);
        Assert.Equal(documentId, payload.AggregateId);

        var result = JsonSchemaValidator.Validate(
            JsonSerializer.Serialize(payload, payload.GetType(), CamelCase),
            File.ReadAllText(SchemaPath(eventType)));

        Assert.True(result.IsValid, string.Join("; ", result.Errors));
    }

    [Fact]
    public void ApprovedEvent_HasASchemaFile()
    {
        var eventType = typeof(DocumentRevisionApprovedV1).GetCustomAttribute<EventTypeAttribute>()?.EventType;
        Assert.False(string.IsNullOrWhiteSpace(eventType));
        Assert.True(File.Exists(SchemaPath(eventType!)), $"Missing schema for {eventType}.");
    }

    private static string SchemaPath(string eventType) => Path.Combine(
        RepositoryRoot(), "backend", "src", "Modules", "Docs", "Docs.Contracts", "Events", "Schemas",
        eventType["docs.".Length..] + ".schema.json");

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "backend", "Construction.sln")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }
}
