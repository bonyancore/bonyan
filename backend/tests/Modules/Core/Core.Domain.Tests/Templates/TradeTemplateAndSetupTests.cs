using Construction.Core.Contracts.Queries;
using Construction.Core.Core.Application;
using Construction.Core.Core.Domain.Projects;
using Construction.Core.Core.Domain.Seeding;
using Construction.Core.Core.Domain.Trades;
using Construction.Core.Core.Domain.WorkPackages;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Xunit;

namespace Construction.Core.Domain.Tests.Templates;

/// <summary>COR-109: setup steps, readiness checks, trades and templates.</summary>
public sealed class TradeTemplateAndSetupTests
{
    private static readonly TenantId Tenant = TenantId.From(Guid.NewGuid());

    private static ProjectSetupStep Step(string key) =>
        ProjectSetupStep.Create(Guid.NewGuid(), Tenant, Guid.NewGuid(), key);

    private static ProjectReadinessCheck ReadinessCheck(string severity, string result) =>
        ProjectReadinessCheck.Create(
            Guid.NewGuid(), Tenant, Guid.NewGuid(), "core.client_set", "core", SetupSteps.Details,
            severity, result, "readiness.core.client_set", null, DateTimeOffset.UtcNow);

    [Fact]
    public void SetupStep_Create_SetsNotStarted() =>
        Assert.Equal("not_started", Step(SetupSteps.Details).Status);

    [Fact]
    public void SetupStep_Create_UnknownKey_Throws() =>
        Assert.Equal("core.setup_step_invalid", Assert.Throws<DomainRuleViolation>(() => Step("nope")).Code);

    [Fact]
    public void SetupStep_Complete_SetsComplete()
    {
        var step = Step(SetupSteps.Template);
        var by = Guid.NewGuid();
        var at = DateTimeOffset.UtcNow;

        step.Complete(by, at);

        Assert.Equal("complete", step.Status);
        Assert.Equal(by, step.CompletedBy);
        Assert.Equal(at, step.CompletedAt);
    }

    [Fact]
    public void SetupStep_Skip_WithoutReason_Throws() =>
        Assert.Throws<ArgumentException>(() => Step(SetupSteps.Template).Skip(" "));

    [Theory]
    [InlineData("template")]
    [InlineData("boq_budget")]
    [InlineData("schedule")]
    public void SetupStep_Skip_AllowedSteps_Succeeds(string key)
    {
        var step = Step(key);

        step.Skip("not needed on this job");

        Assert.Equal("skipped", step.Status);
        Assert.Equal("not needed on this job", step.SkipReason);
    }

    [Theory]
    [InlineData("details")]
    [InlineData("team")]
    [InlineData("review")]
    public void SetupStep_Skip_RequiredStep_Throws(string key) =>
        Assert.Equal(
            "core.setup_step_not_skippable",
            Assert.Throws<DomainRuleViolation>(() => Step(key).Skip("please")).Code);

    [Theory]
    [InlineData("blocker", "fail", true)]
    [InlineData("blocker", "pass", false)]
    [InlineData("warning", "fail", false)]
    public void ReadinessCheck_IsBlocker_OnlyWhenFailedBlocker(string severity, string result, bool expected) =>
        Assert.Equal(expected, ReadinessCheck(severity, result).IsBlocker);

    [Fact]
    public void Trade_Disable_AndEnable()
    {
        var trade = Trade.Create(Guid.NewGuid(), Tenant, "07", "خرسانة", "Concrete", "M3", ProgressMethod.Quantity, 1);

        trade.Disable();
        Assert.False(trade.IsEnabled);
        Assert.Equal("m3", trade.PrimaryUnitCode);

        trade.Enable();
        Assert.True(trade.IsEnabled);
    }

    [Fact]
    public void Trade_Optional_StartsDisabled() =>
        Assert.False(Trade.Create(
            Guid.NewGuid(), Tenant, "20", "طرق", "Roads", "m2", ProgressMethod.Quantity, 20, isOptional: true).IsEnabled);

    [Fact]
    public void SeedCatalog_MatchesTheSpecCounts()
    {
        Assert.Equal(22, SeedCatalog.Trades.Count);
        Assert.Equal(["20", "21", "22"], SeedCatalog.Trades.Where(t => t.IsOptional).Select(t => t.Code));
        Assert.Equal("19", Assert.Single(SeedCatalog.Trades, t => t.IsTimeRelated).Code);
        Assert.Equal(["RES", "COM", "INF", "FIT"], SeedCatalog.Templates.Select(t => t.Code));

        var residential = SeedCatalog.Templates[0].Items;
        Assert.Equal(19, residential.Count);
        // BR-COR-32 example: 14 per building x 6 + 4 project-wide = 88.
        Assert.Equal(14, residential.Count(i => i.IncludeByDefault && i.Scope == TemplateItemScope.PerBuilding));
        Assert.Equal(4, residential.Count(i => i.IncludeByDefault && i.Scope == TemplateItemScope.Project));
    }

    [Fact]
    public void SeedCatalog_ReferencesOnlySeededUnitsAndTrades()
    {
        var units = SeedCatalog.Units.Select(u => u.Code).ToHashSet();
        var trades = SeedCatalog.Trades.Select(t => t.Code).ToHashSet();

        Assert.All(SeedCatalog.Trades, t =>
        {
            Assert.Contains(t.UnitCode, units);
            Assert.True(t.SecondaryUnitCode is null || units.Contains(t.SecondaryUnitCode));
        });
        Assert.All(SeedCatalog.Templates.SelectMany(t => t.Items), i => Assert.Contains(i.TradeCode, trades));
    }

    [Fact]
    public void WorkPackageCodes_UseZoneAndTrade_AndSuffixRepeats()
    {
        var taken = new HashSet<string>();

        Assert.Equal("07", WorkPackageCodes.Next("07", null, taken));
        Assert.Equal("B1-07", WorkPackageCodes.Next("07", "B1", taken));
        Assert.Equal("B1-07-2", WorkPackageCodes.Next("07", "B1", taken));
    }

    [Fact]
    public async Task Evaluator_ProviderThatDoesNotAnswer_IsAFailedBlocker()
    {
        var evaluator = new ProjectReadinessEvaluator([new SilentProvider()], TimeSpan.FromMilliseconds(50));

        var result = await evaluator.EvaluateAsync(Guid.NewGuid());

        var blocker = Assert.Single(result.Blockers);
        Assert.Equal(ProjectReadinessEvaluator.ProviderUnavailable, blocker.Check.MessageCode);
    }

    private sealed class SilentProvider : IReadinessProvider
    {
        public string ProviderName => "cost";

        public Task<IReadOnlyList<ReadinessCheckDto>> EvaluateAsync(Guid projectId, CancellationToken ct = default) =>
            new TaskCompletionSource<IReadOnlyList<ReadinessCheckDto>>().Task;
    }

    [Fact]
    public void TradeTemplate_SystemTemplate_IsSystem()
    {
        var template = TradeTemplate.Create(
            Guid.NewGuid(), Tenant, "RES", "سكني", "Residential", ProjectType.Residential, isSystem: true);

        Assert.True(template.IsSystem);
        Assert.True(template.IsActive);
    }

    [Fact]
    public async Task Evaluator_MergesEveryProvider_AndSeparatesBlockersFromWarnings()
    {
        var evaluator = new ProjectReadinessEvaluator(
        [
            new FakeProvider("core", new ReadinessCheckDto("core.a", "details", "blocker", "pass", "m")),
            new FakeProvider("cost",
                new ReadinessCheckDto("cost.budget", "boq_budget", "blocker", "fail", "m"),
                new ReadinessCheckDto("cost.contingency", "boq_budget", "warning", "fail", "m")),
        ]);

        var result = await evaluator.EvaluateAsync(Guid.NewGuid());

        Assert.Equal(3, result.Checks.Count);
        Assert.Equal("cost.budget", Assert.Single(result.Blockers).Check.CheckKey);
        Assert.Equal("cost.contingency", Assert.Single(result.Warnings).Check.CheckKey);
        Assert.False(result.AllPass);
    }

    /// <summary>Stands in for another module's provider, which does not exist yet.</summary>
    private sealed class FakeProvider(string name, params ReadinessCheckDto[] checks) : IReadinessProvider
    {
        public string ProviderName => name;

        public Task<IReadOnlyList<ReadinessCheckDto>> EvaluateAsync(Guid projectId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<ReadinessCheckDto>>(checks);
    }
}
