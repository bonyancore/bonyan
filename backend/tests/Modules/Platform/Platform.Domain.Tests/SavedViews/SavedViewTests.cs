using Construction.Kernel;
using Construction.Platform.Core.Domain.SavedViews;
using System.Text.Json;
using Xunit;

namespace Construction.Platform.Domain.Tests.SavedViews;

public sealed class SavedViewTests
{
    private static DateTimeOffset Now => new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void NormalizeModule_lowercases_and_validates()
    {
        Assert.Equal("platform", SavedView.NormalizeModule("  Platform  "));
        Assert.Throws<DomainRuleViolation>(() => SavedView.NormalizeModule(""));
        Assert.Throws<DomainRuleViolation>(() => SavedView.NormalizeModule(new string('a', 65)));
    }

    [Fact]
    public void NormalizeViewKey_preserves_case_and_allowed_chars()
    {
        Assert.Equal("tasks.board", SavedView.NormalizeViewKey("tasks.board"));
        Assert.Throws<DomainRuleViolation>(() => SavedView.NormalizeViewKey("bad key!"));
    }

    [Fact]
    public void NormalizeName_trims_and_validates_length()
    {
        Assert.Equal("My view", SavedView.NormalizeName("  My view  "));
        Assert.Throws<DomainRuleViolation>(() => SavedView.NormalizeName("   "));
        Assert.Throws<DomainRuleViolation>(() => SavedView.NormalizeName(new string('a', 121)));
    }

    [Fact]
    public void NormalizeStateJson_requires_object()
    {
        Assert.Throws<DomainRuleViolation>(() => SavedView.NormalizeStateJson("[1,2]"));
        Assert.Throws<DomainRuleViolation>(() => SavedView.NormalizeStateJson("not json"));
        var normalized = SavedView.NormalizeStateJson(" { \"b\": 1, \"a\": 2 } ");
        using var doc = JsonDocument.Parse(normalized);
        Assert.Equal(JsonValueKind.Object, doc.RootElement.ValueKind);
    }

    [Fact]
    public void Create_sets_defaults_and_timestamps()
    {
        var id = Guid.NewGuid();
        var tenantId = new Construction.Kernel.Tenancy.TenantId(Guid.NewGuid());
        var userId = Guid.NewGuid();
        var entity = SavedView.Create(id, tenantId, userId, "platform", "tasks.board", "Board", "{\"x\":1}", false, true, Now);
        Assert.Equal(id, entity.Id);
        Assert.Equal(userId, entity.UserId);
        Assert.True(entity.IsDefault);
        Assert.Equal(Now, entity.CreatedAt);
        Assert.Equal(1, entity.RowVersion);
    }

    [Fact]
    public void Update_increments_row_version()
    {
        var entity = SavedView.Create(Guid.NewGuid(), new Construction.Kernel.Tenancy.TenantId(Guid.NewGuid()), Guid.NewGuid(),
            "platform", "tasks.board", "Board", "{}", false, false, Now);
        var before = entity.RowVersion;
        entity.Update("Renamed", null, null, null, Now.AddMinutes(1));
        Assert.Equal(before + 1, entity.RowVersion);
        Assert.Equal("Renamed", entity.Name);
    }

    [Fact]
    public void SetDefault_noop_when_same()
    {
        var entity = SavedView.Create(Guid.NewGuid(), new Construction.Kernel.Tenancy.TenantId(Guid.NewGuid()), Guid.NewGuid(),
            "platform", "tasks.board", "Board", "{}", false, true, Now);
        var before = entity.RowVersion;
        entity.SetDefault(true, Now.AddMinutes(1));
        Assert.Equal(before, entity.RowVersion);
    }
}
