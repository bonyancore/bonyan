using System.Reflection;
using System.Text.Json;
using Construction.Core.Contracts.Events;
using Construction.Messaging;
using Xunit;

namespace Construction.Core.Domain.Tests.Events;

/// <summary>
/// COR-103: every project and work package event has a JSON Schema next to it
/// (<c>Core.Contracts/Events/Schemas</c>), and the real payload the outbox writes validates against it.
/// </summary>
public sealed class CoreEventSchemaTests
{
    private static readonly JsonSerializerOptions CamelCase = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private static readonly Guid Id = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Project = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly DateTimeOffset SampleTime = new(2027, 1, 1, 0, 0, 0, TimeSpan.Zero);

    public static TheoryData<string, object> Samples => new()
    {
        { "core.project.created.v1", new ProjectCreatedV1(Project, "PRJ-0001", "برج", "fit_out", "EGP", null, "setup", "manual") },
        { "core.project.created.v1 (tender, client)", new ProjectCreatedV1(Project, "PRJ-0002", "برج", "mixed", "USD", Id, "draft", "tender") },
        { "core.project.activated.v1", new ProjectActivatedV1(Project, new DateOnly(2027, 3, 1), false, [], null) },
        { "core.project.activated.v1 (override)", new ProjectActivatedV1(Project, new DateOnly(2027, 3, 1), true, ["core.client_set"], Id) },
        { "core.project.closed.v1", new ProjectClosedV1(Project, new DateOnly(2028, 1, 1), SampleTime, false) },
        { "core.project.status_changed.v1", new ProjectStatusChangedV1(Project, "active", "on_hold", "rain", SampleTime) },
        { "core.project.status_changed.v1 (no reason)", new ProjectStatusChangedV1(Project, "on_hold", "active", null, SampleTime) },
        { "core.work_package.created.v1", new WorkPackageCreatedV1(Id, Project, Id, null, "PRJ-0001-WP-001", "بند", "planned", "quantity", false) },
        { "core.work_package.updated.v1", new WorkPackageUpdatedV1(Id, Project, ["nameAr"], "active", null) },
        { "core.work_package.updated.v1 (status)", new WorkPackageUpdatedV1(Id, Project, ["status"], "on_hold", "active") },
        { "core.work_package.archived.v1", new WorkPackageArchivedV1(Id, Project, "PRJ-0001-WP-001") },
        { "core.party.created.v1", new PartyCreatedV1(Id, "SUP-0001", "مورد", null, "company", "active", ["supplier", "subcontractor"]) },
        { "core.party.updated.v1", new PartyUpdatedV1(
            Id, "SUP-0001", "active", ["nameAr", "roles"], ["supplier", "subcontractor"], ["approved", "pending"]) },
        { "core.party.updated.v1 (merged)", new PartyUpdatedV1(
            Id, "SUP-0001", "merged", ["status"], ["supplier"], ["not_required"]) },
        { "core.party.blocked.v1", new PartyBlockedV1(
            Id, "new_orders", "fraud_suspected", SampleTime) },
        { "core.party.bank_account_verified.v1", new PartyBankAccountVerifiedV1(Id, Project, "EGP", true) },
        { "core.party.unblocked.v1", new PartyUnblockedV1(Id, SampleTime) },
        { "core.party.merged.v1", new PartyMergedV1(Id, Project, Id) },
        { "core.cost_code.created.v1", new CostCodeCreatedV1(Id, "07", "عزل", null, null, null, false, "07") },
        { "core.cost_code.created.v1 (leaf)", new CostCodeCreatedV1(Id, "07.010", "رول", "material", Id, Id, true, "07.010") },
        { "core.cost_code.updated.v1", new CostCodeUpdatedV1(Id, ["isActive"], false, true, "07.010") },
        { "core.fiscal_year.created.v1", new FiscalYearCreatedV1(Id, 2027, new DateOnly(2027, 1, 1), new DateOnly(2027, 12, 31)) },
    };

    [Theory]
    [MemberData(nameof(Samples))]
    public void RealPayload_ValidatesAgainstItsSchema(string label, object payload)
    {
        var eventType = payload.GetType().GetCustomAttribute<EventTypeAttribute>()!.EventType;
        Assert.StartsWith(eventType, label, StringComparison.Ordinal);

        var result = JsonSchemaValidator.Validate(
            JsonSerializer.Serialize(payload, payload.GetType(), CamelCase), LoadSchema(eventType));

        Assert.True(result.IsValid, string.Join("; ", result.Errors));
    }

    [Fact]
    public void EveryProjectAndWorkPackageEvent_HasASchemaFile()
    {
        var types = typeof(ProjectCreatedV1).Assembly.GetTypes()
            .Select(t => (Type: t, Attr: t.GetCustomAttribute<EventTypeAttribute>()))
            .Where(x => x.Attr is not null
                        && (x.Attr.EventType.StartsWith("core.project.", StringComparison.Ordinal)
                            || x.Attr.EventType.StartsWith("core.work_package.", StringComparison.Ordinal)))
            .Select(x => x.Attr!.EventType)
            .ToList();

        Assert.Equal(7, types.Count);
        Assert.All(types, t => Assert.True(File.Exists(SchemaPath(t)), $"Missing schema for {t}"));
    }

    [Fact]
    public void EveryCoreEvent_HasASchemaFile()
    {
        var types = typeof(ProjectCreatedV1).Assembly.GetTypes()
            .Select(t => t.GetCustomAttribute<EventTypeAttribute>()?.EventType)
            .OfType<string>()
            .ToList();

        Assert.NotEmpty(types);
        Assert.All(types, t => Assert.True(File.Exists(SchemaPath(t)), $"Missing schema for {t}"));
    }

    [Fact]
    public void ProjectCreatedSchema_RejectsAnUnknownProjectTypeAndOrigin()
    {
        var schema = LoadSchema("core.project.created.v1");
        var valid = JsonSerializer.Serialize(
            new ProjectCreatedV1(Project, "PRJ-0001", "برج", "residential", "EGP", null, "setup", "manual"), CamelCase);

        Assert.True(JsonSchemaValidator.Validate(valid, schema).IsValid);
        Assert.False(JsonSchemaValidator.Validate(valid.Replace("residential", "building", StringComparison.Ordinal), schema).IsValid);
        Assert.False(JsonSchemaValidator.Validate(valid.Replace("manual", "spreadsheet", StringComparison.Ordinal), schema).IsValid);
    }

    [Fact]
    public void PartySchemas_AcceptOlderPayloadsWithoutTheNewFields()
    {
        // Events written before the fields existed must keep validating.
        Assert.True(JsonSchemaValidator.Validate(
            $"{{\"partyId\":\"{Id}\",\"partyNo\":\"SUP-0001\",\"status\":\"active\"}}",
            LoadSchema("core.party.updated.v1")).IsValid);
        Assert.True(JsonSchemaValidator.Validate(
            $"{{\"partyId\":\"{Id}\",\"scope\":\"new_orders\",\"reasonCode\":\"other\"}}",
            LoadSchema("core.party.blocked.v1")).IsValid);
    }

    [Fact]
    public void Schemas_RejectExtraPropertiesAndMissingRequiredOnes()
    {
        var schema = LoadSchema("core.work_package.archived.v1");
        var valid = JsonSerializer.Serialize(new WorkPackageArchivedV1(Id, Project, "WP-1"), CamelCase);

        Assert.True(JsonSchemaValidator.Validate(valid, schema).IsValid);
        Assert.False(JsonSchemaValidator.Validate(valid.Replace("}", ",\"extra\":1}", StringComparison.Ordinal), schema).IsValid);
        Assert.False(JsonSchemaValidator.Validate("{\"workPackageId\":\"" + Id + "\"}", schema).IsValid);
    }

    [Fact]
    public void RootContractsFolder_HoldsTheSameSchemas_AsTheModule()
    {
        var moduleDir = Path.GetDirectoryName(SchemaPath("core.project.created.v1"))!;
        var rootDir = Path.Combine(RepositoryRoot(), "contracts", "events");
        var files = Directory.GetFiles(moduleDir, "*.schema.json");
        Assert.NotEmpty(files);
        foreach (var file in files)
        {
            var mirror = Path.Combine(rootDir, "core." + Path.GetFileName(file));
            Assert.True(File.Exists(mirror), $"contracts/events is missing {Path.GetFileName(mirror)}");
            Assert.Equal(
                File.ReadAllText(file).ReplaceLineEndings(),
                File.ReadAllText(mirror).ReplaceLineEndings());
        }
    }

    // core.project.created.v1 -> project.created.v1.schema.json (the module prefix is the folder, not the file)
    private static string LoadSchema(string eventType) => File.ReadAllText(SchemaPath(eventType));

    private static string SchemaPath(string eventType) =>
        Path.Combine(
            RepositoryRoot(), "backend", "src", "Modules", "Core", "Core.Contracts", "Events", "Schemas",
            eventType["core.".Length..] + ".schema.json");

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null
               && !File.Exists(Path.Combine(directory.FullName, "backend", "Construction.sln")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }
}
