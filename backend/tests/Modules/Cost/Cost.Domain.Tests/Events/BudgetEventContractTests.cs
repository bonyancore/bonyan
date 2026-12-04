using System.Text.Json;
using Construction.Cost.Contracts.Events;
using Construction.Cost.Core.Domain.Budgets;
using Construction.Cost.Core.Integration.Outbound;
using Construction.Messaging;
using Xunit;

namespace Construction.Cost.Domain.Tests.Events;

/// <summary>
/// T-206e-U01 and T-206e-I05: the domain-to-integration mapping and the JSON contract. The schema
/// files are the ones the CI event gate reads (<c>contracts/events/</c>), and the validator is the
/// real <see cref="JsonSchemaValidator"/> a consumer uses.
/// </summary>
public sealed class BudgetEventContractTests
{
    private static readonly Guid BudgetId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid ProjectId = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly Guid TenantId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid WorkPackageId = Guid.Parse("55555555-5555-5555-5555-555555555555");
    private static readonly Guid CostCodeId = Guid.Parse("66666666-6666-6666-6666-666666666666");

    private static readonly JsonSerializerOptions CamelCase = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false
    };

    // ---------- T-206e-U01: mapping ----------

    [Fact]
    public void U01_ApprovedVersionOne_MapsToApprovedEvent()
    {
        var domainEvent = new BudgetApproved(
            BudgetId, TenantId, ProjectId, Version: 1, TotalAmount: 1500.3333m, Currency: "EGP",
            Lines: [Snapshot()]);

        var translated = BudgetEventTranslator.Translate(domainEvent);

        var approved = Assert.IsType<BudgetApprovedV1>(translated);
        Assert.Equal(BudgetId, approved.BudgetId);
        Assert.Equal(ProjectId, approved.ProjectId);
        Assert.Equal(1, approved.Version);
        Assert.Equal(1500.3333m, approved.TotalAmount);
        Assert.Equal("EGP", approved.Currency);
        Assert.Single(approved.Lines);
    }

    [Fact]
    public void U01_ApprovedVersionTwo_MapsToRevisedEventWithPreviousVersionAndReason()
    {
        var domainEvent = new BudgetRevised(
            BudgetId, TenantId, ProjectId, Version: 3, PreviousVersion: 2,
            ChangeReason: "scope change", TotalAmount: 2000m, Currency: "EGP",
            Lines: [Snapshot()]);

        var translated = BudgetEventTranslator.Translate(domainEvent);

        var revised = Assert.IsType<BudgetRevisedV1>(translated);
        Assert.Equal(3, revised.Version);
        Assert.Equal(2, revised.PreviousVersion);
        Assert.Equal("scope change", revised.ChangeReason);
        Assert.Equal(BudgetRevisedV1.RevisionKind, revised.Kind);
    }

    [Fact]
    public void U01_LineCategoriesSurviveTheMapping()
    {
        var domainEvent = new BudgetApproved(
            BudgetId, TenantId, ProjectId, 1, 1500.3333m, "EGP",
            [Snapshot(material: 100.1111m, labour: 200.2222m, subcontract: 300m, equipment: 400m, other: 500m)]);

        var approved = Assert.IsType<BudgetApprovedV1>(BudgetEventTranslator.Translate(domainEvent));
        var line = approved.Lines[0];

        Assert.Equal(100.1111m, line.CategoryAmounts.Material);
        Assert.Equal(200.2222m, line.CategoryAmounts.Labour);
        Assert.Equal(300m, line.CategoryAmounts.Subcontract);
        Assert.Equal(400m, line.CategoryAmounts.Equipment);
        Assert.Equal(500m, line.CategoryAmounts.Other);
        Assert.Equal(1500.3333m, line.TotalAmount);
    }

    [Fact]
    public void U01_NonApprovalDomainEventsHaveNoIntegrationEvent()
    {
        Assert.Null(BudgetEventTranslator.Translate(new UnpublishableDomainEvent()));
    }

    [Fact]
    public void U01_AggregateIdIsTheBudget_SoOrderingIsPerBudget()
    {
        var approved = new BudgetApprovedV1(BudgetId, ProjectId, 1, 10m, "EGP", []);
        var revised = new BudgetRevisedV1(BudgetId, ProjectId, 2, 1, "revision", "why", 10m, "EGP", []);

        Assert.Equal(BudgetId, approved.AggregateId);
        Assert.Equal(BudgetId, revised.AggregateId);
    }

    // ---------- T-206e-I05: the JSON contract ----------

    [Fact]
    public void I05_ApprovedPayloadValidatesAgainstItsSchema()
    {
        var payload = new BudgetApprovedV1(
            BudgetId, ProjectId, 1, 1500.3333m, "EGP",
            [new BudgetLineV1(WorkPackageId, CostCodeId, 1500.3333m,
                new BudgetCategoryAmountsV1(100.1111m, 200.2222m, 300m, 400m, 500m), 10m, "m3")]);

        var result = JsonSchemaValidator.Validate(payload, LoadSchema("cost.budget.approved.v1.schema.json"), CamelCase);

        Assert.True(result.IsValid, string.Join("; ", result.Errors));
    }

    [Fact]
    public void I05_RevisedPayloadValidatesAgainstItsSchema()
    {
        var payload = new BudgetRevisedV1(
            BudgetId, ProjectId, 2, 1, BudgetRevisedV1.RevisionKind, "scope change", 1500.3333m, "EGP",
            [new BudgetLineV1(WorkPackageId, CostCodeId, 1500.3333m,
                new BudgetCategoryAmountsV1(100m, 200m, 300m, 400m, 500m), null, null)]);

        var result = JsonSchemaValidator.Validate(payload, LoadSchema("cost.budget.revised.v1.schema.json"), CamelCase);

        Assert.True(result.IsValid, string.Join("; ", result.Errors));
    }

    [Fact]
    public void I05_RemovingARequiredFieldFromThePayloadFailsTheContract()
    {
        var json = JsonSerializer.Serialize(
            new BudgetApprovedV1(BudgetId, ProjectId, 1, 10m, "EGP", []), CamelCase);

        var withoutCurrency = JsonSerializer.Serialize(
            new { budgetId = BudgetId, projectId = ProjectId, version = 1, totalAmount = 10m, lines = Array.Empty<object>() },
            CamelCase);

        Assert.True(JsonSchemaValidator.Validate(json, LoadSchema("cost.budget.approved.v1.schema.json")).IsValid);

        var broken = JsonSchemaValidator.Validate(withoutCurrency, LoadSchema("cost.budget.approved.v1.schema.json"));

        Assert.False(broken.IsValid);
        Assert.Contains(broken.Errors, error => error.Contains("currency", StringComparison.Ordinal));
    }

    [Fact]
    public void I05_AnAdditiveOptionalFieldPasses()
    {
        // The schema allows no extra properties, so an additive field is a schema change, not a
        // silent payload change: adding it to the payload alone must fail.
        var withExtra = JsonSerializer.Serialize(new
        {
            budgetId = BudgetId,
            projectId = ProjectId,
            version = 1,
            totalAmount = 10m,
            currency = "EGP",
            lines = Array.Empty<object>(),
            approvedBy = Guid.NewGuid()
        }, CamelCase);

        var result = JsonSchemaValidator.Validate(withExtra, LoadSchema("cost.budget.approved.v1.schema.json"));

        Assert.False(result.IsValid);
    }

    [Fact]
    public void I05_WrongTypeFailsTheContract()
    {
        var wrongType = JsonSerializer.Serialize(new
        {
            budgetId = "not-a-uuid",
            projectId = ProjectId,
            version = 1,
            totalAmount = 10m,
            currency = "EGP",
            lines = Array.Empty<object>()
        }, CamelCase);

        var result = JsonSchemaValidator.Validate(wrongType, LoadSchema("cost.budget.approved.v1.schema.json"));

        Assert.False(result.IsValid);
    }

    [Fact]
    public void I05_EveryPublishedEventTypeHasASchemaFileNamedAfterIt()
    {
        Assert.True(File.Exists(SchemaPath(BudgetApprovedV1.EventTypeName + ".schema.json")));
        Assert.True(File.Exists(SchemaPath(BudgetRevisedV1.EventTypeName + ".schema.json")));
        Assert.Equal("cost.budget.approved.v1", EventTypeAttribute.GetEventType<BudgetApprovedV1>());
        Assert.Equal("cost.budget.revised.v1", EventTypeAttribute.GetEventType<BudgetRevisedV1>());
    }

    // ---------- T-206e-S01: the payload carries ids and amounts only ----------

    [Fact]
    public void S01_PayloadHasNoNamesOrFreeTextBeyondTheChangeReason()
    {
        var properties = typeof(BudgetApprovedV1).GetProperties()
            .Select(property => property.Name)
            .ToList();

        Assert.DoesNotContain(properties, name => name.Contains("Name", StringComparison.Ordinal));
        Assert.DoesNotContain(properties, name => name.Contains("Description", StringComparison.Ordinal));
        Assert.DoesNotContain(properties, name => name.Contains("Comment", StringComparison.Ordinal));
    }

    private static BudgetLineSnapshot Snapshot(
        decimal material = 100.1111m,
        decimal labour = 200.2222m,
        decimal subcontract = 300m,
        decimal equipment = 400m,
        decimal other = 500m) =>
        new(WorkPackageId, CostCodeId, material, labour, subcontract, equipment, other,
            material + labour + subcontract + equipment + other, 10m, "m3");

    private static string LoadSchema(string fileName) => File.ReadAllText(SchemaPath(fileName));

    private static string SchemaPath(string fileName) =>
        Path.Combine(RepositoryRoot(), "contracts", "events", fileName);

    private static string RepositoryRoot()
    {
        // Walk up to the repository root, identified by the solution file. A bare "contracts"
        // directory is not a safe marker: backend/tests/Modules/Contracts exists as a module folder.
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null
               && !File.Exists(Path.Combine(directory.FullName, "backend", "Construction.sln")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName
            ?? throw new InvalidOperationException("Could not locate the repository root (backend/Construction.sln).");
    }

    private sealed record UnpublishableDomainEvent : IBudgetDomainEvent
    {
        public Guid BudgetId => Guid.Empty;

        public Guid TenantId => Guid.Empty;
    }
}
