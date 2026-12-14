using Construction.Core.Core.Domain.Projects;
using Construction.Core.Core.Domain.Trades;
using Construction.Core.Core.Domain.WorkPackages;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Xunit;

namespace Construction.Core.Domain.Tests.Trades;

public sealed class TradeTemplateTests
{
    private static readonly TenantId Tenant = TenantId.From(Guid.NewGuid());

    private static TradeTemplate NewTemplate() => TradeTemplate.Create(
        Guid.NewGuid(), Tenant, "TPL-FITOUT", "تشطيب", "Fit-out");

    [Fact]
    public void UpdateDetails_TrimsAndMarksCustomized()
    {
        var template = NewTemplate();

        template.UpdateDetails(
            "  تشطيب سكني  ", "  Residential fit-out  ", ProjectType.FitOut, "وصف", "description");

        Assert.Equal("تشطيب سكني", template.NameAr);
        Assert.Equal("Residential fit-out", template.NameEn);
        Assert.Equal(ProjectType.FitOut, template.ProjectType);
        Assert.Equal("وصف", template.DescriptionAr);
        Assert.True(template.IsCustomized);
    }

    [Fact]
    public void UpdateDetails_ThenSeedRefresh_KeepsTenantEdit()
    {
        var template = NewTemplate();
        template.UpdateDetails("تشطيب سكني", "Residential fit-out", ProjectType.FitOut);

        var changed = template.ApplySeed("تشطيب", "Fit-out", null);

        Assert.False(changed);
        Assert.Equal("تشطيب سكني", template.NameAr);
    }

    [Theory]
    [InlineData("", "Fit-out")]
    [InlineData("تشطيب", " ")]
    public void UpdateDetails_BlankName_ThrowsNameRequired(string nameAr, string nameEn)
    {
        var template = NewTemplate();

        var error = Assert.Throws<DomainRuleViolation>(() =>
            template.UpdateDetails(nameAr, nameEn));

        Assert.Equal("core.template_name_required", error.Code);
    }

    [Fact]
    public void DeactivateAndReactivate_ToggleActive()
    {
        var template = NewTemplate();
        Assert.True(template.IsActive);

        template.Deactivate();
        Assert.False(template.IsActive);

        template.Reactivate();
        Assert.True(template.IsActive);
    }

    [Fact]
    public void ItemUpdateDetails_ChangesScopeMethodAndMode()
    {
        var item = TradeTemplateItem.Create(
            Guid.NewGuid(), Tenant, Guid.NewGuid(), Guid.NewGuid(),
            TemplateItemScope.Project, sortOrder: 1);

        item.UpdateDetails(
            TemplateItemScope.PerFloor, sortOrder: 4, includeByDefault: false,
            progressMethodOverride: ProgressMethod.Stage, costCodeMode: CostCodeMode.None);

        Assert.Equal(TemplateItemScope.PerFloor, item.Scope);
        Assert.Equal(4, item.SortOrder);
        Assert.False(item.IncludeByDefault);
        Assert.Equal(ProgressMethod.Stage, item.ProgressMethodOverride);
        Assert.Equal(CostCodeMode.None, item.CostCodeMode);
    }

    [Fact]
    public void ItemApplySeed_SameValues_ReportsNoChange()
    {
        var item = TradeTemplateItem.Create(
            Guid.NewGuid(), Tenant, Guid.NewGuid(), Guid.NewGuid(),
            TemplateItemScope.Project, sortOrder: 1);

        Assert.False(item.ApplySeed(TemplateItemScope.Project, includeByDefault: true, sortOrder: 1));
        Assert.True(item.ApplySeed(TemplateItemScope.PerBuilding, includeByDefault: true, sortOrder: 1));
    }
}
