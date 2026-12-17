using Construction.Core.Core.Domain.Trades;
using Construction.Core.Core.Domain.WorkPackages;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Xunit;

namespace Construction.Core.Domain.Tests.Trades;

public sealed class TradeTests
{
    private static readonly TenantId Tenant = TenantId.From(Guid.NewGuid());

    private static Trade NewTrade(bool isOptional = false) => Trade.Create(
        Guid.NewGuid(), Tenant, "07", "عزل", "Waterproofing", "m2",
        ProgressMethod.Quantity, sortOrder: 7, isOptional: isOptional);

    [Fact]
    public void Create_And_Update_SetTheDefaultCostCode()
    {
        var code = Guid.NewGuid();
        var trade = Trade.Create(
            Guid.NewGuid(), Tenant, "07", "عزل", "Waterproofing", "m2",
            ProgressMethod.Quantity, sortOrder: 7, defaultCostCodeId: code);

        Assert.Equal(code, trade.DefaultCostCodeId);

        trade.SetDefaultCostCode(null);
        Assert.Null(trade.DefaultCostCodeId);
    }

    [Fact]
    public void Create_OptionalTrade_StartsDisabled()
    {
        var trade = NewTrade(isOptional: true);

        Assert.False(trade.IsEnabled);
        Assert.True(trade.IsOptional);
    }

    [Fact]
    public void UpdateDetails_TrimsAndMarksCustomized()
    {
        var trade = NewTrade();

        trade.UpdateDetails(
            "  عزل مائي  ", "  Waterproofing  ", "  M2  ",
            ProgressMethod.Milestone, sortOrder: 9,
            secondaryUnitCode: "  m3 ", typicalMeasureText: "area",
            isTimeRelated: true, isOptional: true);

        Assert.Equal("عزل مائي", trade.NameAr);
        Assert.Equal("Waterproofing", trade.NameEn);
        Assert.Equal("m2", trade.PrimaryUnitCode);
        Assert.Equal("m3", trade.SecondaryUnitCode);
        Assert.Equal(ProgressMethod.Milestone, trade.DefaultProgressMethod);
        Assert.True(trade.IsTimeRelated);
        Assert.True(trade.IsOptional);
        Assert.Equal(9, trade.SortOrder);
        Assert.True(trade.IsCustomized);
    }

    [Fact]
    public void UpdateDetails_ThenSeedRefresh_KeepsTenantEdit()
    {
        var trade = NewTrade();
        trade.UpdateDetails("عزل مائي", "Waterproofing", "m2", ProgressMethod.Milestone, sortOrder: 9);

        var changed = trade.ApplySeed("عزل", "Waterproofing", ProgressMethod.Quantity, false, 7);

        Assert.False(changed);
        Assert.Equal("عزل مائي", trade.NameAr);
        Assert.Equal(ProgressMethod.Milestone, trade.DefaultProgressMethod);
    }

    [Theory]
    [InlineData("", "Waterproofing")]
    [InlineData("عزل", " ")]
    public void UpdateDetails_BlankName_ThrowsNameRequired(string nameAr, string nameEn)
    {
        var trade = NewTrade();

        var error = Assert.Throws<DomainRuleViolation>(() =>
            trade.UpdateDetails(nameAr, nameEn, "m2", ProgressMethod.Quantity, sortOrder: 7));

        Assert.Equal("core.trade_name_required", error.Code);
    }

    [Fact]
    public void UpdateDetails_BlankUnit_ThrowsUnitRequired()
    {
        var trade = NewTrade();

        var error = Assert.Throws<DomainRuleViolation>(() =>
            trade.UpdateDetails("عزل", "Waterproofing", " ", ProgressMethod.Quantity, sortOrder: 7));

        Assert.Equal("core.trade_unit_required", error.Code);
    }

    [Fact]
    public void DisableAndEnable_ToggleWithoutCustomizing()
    {
        var trade = NewTrade();

        trade.Disable();
        Assert.False(trade.IsEnabled);

        trade.Enable();
        Assert.True(trade.IsEnabled);
        Assert.False(trade.IsCustomized);
    }
}
