using Construction.Core.Core.Domain.CostCodes;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Xunit;

namespace Construction.Core.Domain.Tests.CostCodes;

public sealed class CostCodeTests
{
    private static readonly TenantId Tenant = TenantId.From(Guid.NewGuid());

    private static CostCode NewCode(
        string code = "07",
        int level = CostCodeHierarchy.MinLevel,
        string? path = null,
        bool isPostable = false,
        Guid? parentId = null,
        string? category = null,
        string? defaultUnitCode = null,
        string? seedKey = null)
        => CostCode.Create(
            Guid.NewGuid(),
            Tenant,
            code,
            $"كود {code}",
            $"Code {code}",
            level,
            path ?? code,
            sortOrder: 1,
            isPostable: isPostable,
            parentId: parentId,
            category: category,
            defaultUnitCode: defaultUnitCode,
            seedKey: seedKey);

    [Fact]
    public void Create_ValidGroupingNode_Succeeds()
    {
        var code = CostCode.Create(
            Guid.NewGuid(), Tenant, "  07  ", "  أعمال العزل  ", "  Waterproofing  ",
            level: 1, path: "07", sortOrder: 7, isPostable: false);

        Assert.Equal("07", code.Code);
        Assert.Equal("أعمال العزل", code.NameAr);
        Assert.Equal("Waterproofing", code.NameEn);
        Assert.Equal(1, code.Level);
        Assert.Equal("07", code.Path);
        Assert.Equal(7, code.SortOrder);
        Assert.False(code.IsPostable);
        Assert.Null(code.Category);
        Assert.True(code.IsActive);
        Assert.True(code.IsCustomized);
        Assert.Null(code.SeedKey);
    }

    [Fact]
    public void Create_PostableWithoutCategory_Throws()
    {
        var ex = Assert.Throws<DomainRuleViolation>(() => NewCode(isPostable: true));

        Assert.Equal("core.cost_code_category_required", ex.Code);
    }

    [Fact]
    public void Create_PostableWithCategory_Succeeds()
    {
        var code = NewCode(isPostable: true, category: "Material");

        Assert.True(code.IsPostable);
        Assert.Equal(CostCodeCategories.Material, code.Category);
    }

    [Fact]
    public void Create_UnknownCategory_Throws()
    {
        var ex = Assert.Throws<DomainRuleViolation>(
            () => NewCode(isPostable: true, category: "consultancy"));

        Assert.Equal("core.cost_code_category_invalid", ex.Code);
    }

    [Fact]
    public void Create_LevelAboveMaximum_Throws()
    {
        var ex = Assert.Throws<DomainRuleViolation>(
            () => NewCode(level: CostCodeHierarchy.MaxLevel + 1));

        Assert.Equal("core.cost_code_level_invalid", ex.Code);
    }

    [Fact]
    public void Create_LevelBelowMinimum_Throws()
    {
        var ex = Assert.Throws<DomainRuleViolation>(() => NewCode(level: 0));

        Assert.Equal("core.cost_code_level_invalid", ex.Code);
    }

    [Fact]
    public void Create_LevelAtMaximum_Succeeds()
    {
        var code = NewCode(level: CostCodeHierarchy.MaxLevel);

        Assert.Equal(CostCodeHierarchy.MaxLevel, code.Level);
    }

    [Fact]
    public void Create_EmptyName_Throws()
    {
        var ex = Assert.Throws<DomainRuleViolation>(() => CostCode.Create(
            Guid.NewGuid(), Tenant, "07", "  ", "Waterproofing", 1, "07", 1, isPostable: false));

        Assert.Equal("core.cost_code_name_required", ex.Code);
    }

    [Fact]
    public void Create_EmptyId_Throws()
    {
        Assert.Throws<ArgumentException>(() => CostCode.Create(
            Guid.Empty, Tenant, "07", "عزل", "Waterproofing", 1, "07", 1, isPostable: false));
    }

    [Fact]
    public void Create_EmptyCode_Throws()
    {
        Assert.Throws<ArgumentException>(() => CostCode.Create(
            Guid.NewGuid(), Tenant, "  ", "عزل", "Waterproofing", 1, "07", 1, isPostable: false));
    }

    [Fact]
    public void Create_ParentEqualToSelf_Throws()
    {
        var id = Guid.NewGuid();

        var ex = Assert.Throws<DomainRuleViolation>(() => CostCode.Create(
            id, Tenant, "07", "عزل", "Waterproofing", 1, "07", 1,
            isPostable: false, parentId: id));

        Assert.Equal("core.cost_code_cycle", ex.Code);
    }

    [Fact]
    public void Create_DefaultUnitCode_IsNormalized()
    {
        var code = NewCode(defaultUnitCode: "  M3  ");

        Assert.Equal("m3", code.DefaultUnitCode);
    }

    [Fact]
    public void Create_BlankDefaultUnitCode_BecomesNull()
    {
        var code = NewCode(defaultUnitCode: "   ");

        Assert.Null(code.DefaultUnitCode);
    }

    [Fact]
    public void Create_WithSeedKey_IsNotCustomized()
    {
        var code = NewCode(seedKey: "csi.07");

        Assert.Equal("csi.07", code.SeedKey);
        Assert.False(code.IsCustomized);
    }

    [Fact]
    public void Create_EmptyTradeId_BecomesNull()
    {
        var code = CostCode.Create(
            Guid.NewGuid(), Tenant, "07", "عزل", "Waterproofing", 1, "07", 1,
            isPostable: false, tradeId: Guid.Empty);

        Assert.Null(code.TradeId);
    }

    [Fact]
    public void UpdateDetails_ChangesEditableFieldsAndMarksCustomized()
    {
        var code = NewCode(isPostable: true, category: CostCodeCategories.Material);

        code.UpdateDetails("عزل رول", "Roll Waterproofing", 9, CostCodeCategories.Subcontract, "M2");

        Assert.Equal("عزل رول", code.NameAr);
        Assert.Equal("Roll Waterproofing", code.NameEn);
        Assert.Equal(9, code.SortOrder);
        Assert.Equal(CostCodeCategories.Subcontract, code.Category);
        Assert.Equal("m2", code.DefaultUnitCode);
        Assert.True(code.IsCustomized);
    }

    [Fact]
    public void UpdateDetails_PostableCodeLosingCategory_Throws()
    {
        var code = NewCode(isPostable: true, category: CostCodeCategories.Material);

        var ex = Assert.Throws<DomainRuleViolation>(
            () => code.UpdateDetails("عزل", "Waterproofing", 1, category: null));

        Assert.Equal("core.cost_code_category_required", ex.Code);
        Assert.Equal(CostCodeCategories.Material, code.Category);
    }

    [Fact]
    public void UpdateDetails_EmptyName_Throws()
    {
        var code = NewCode();

        var ex = Assert.Throws<DomainRuleViolation>(
            () => code.UpdateDetails("عزل", "  ", 1));

        Assert.Equal("core.cost_code_name_required", ex.Code);
    }

    [Fact]
    public void ClearPostable_DropsPostableAndCategory()
    {
        var code = NewCode(isPostable: true, category: CostCodeCategories.Labour);

        code.ClearPostable();

        Assert.False(code.IsPostable);
        Assert.Null(code.Category);
    }

    [Fact]
    public void RetireAndRestore_ToggleActiveFlag()
    {
        var code = NewCode();

        code.Retire();
        Assert.False(code.IsActive);

        code.Restore();
        Assert.True(code.IsActive);
    }

    [Fact]
    public void Reparent_UpdatesParentPathAndLevel()
    {
        var parentId = Guid.NewGuid();
        var code = NewCode(code: "010", path: "010");

        code.Reparent(parentId, "07.010", 2);

        Assert.Equal(parentId, code.ParentId);
        Assert.Equal("07.010", code.Path);
        Assert.Equal(2, code.Level);
    }

    [Fact]
    public void Reparent_ToSelf_Throws()
    {
        var code = NewCode();

        var ex = Assert.Throws<DomainRuleViolation>(() => code.Reparent(code.Id, "07.07", 2));

        Assert.Equal("core.cost_code_cycle", ex.Code);
    }

    [Fact]
    public void Reparent_LevelAboveMaximum_Throws()
    {
        var code = NewCode();

        var ex = Assert.Throws<DomainRuleViolation>(
            () => code.Reparent(Guid.NewGuid(), "07.07", CostCodeHierarchy.MaxLevel + 1));

        Assert.Equal("core.cost_code_level_invalid", ex.Code);
    }

    [Fact]
    public void Rename_UpdatesNamesAndMarksCustomized()
    {
        var code = NewCode(seedKey: "csi.07");
        Assert.False(code.IsCustomized);

        code.Rename("عزل جديد", "New Waterproofing");

        Assert.Equal("عزل جديد", code.NameAr);
        Assert.Equal("New Waterproofing", code.NameEn);
        Assert.True(code.IsCustomized);
    }

    [Fact]
    public void Rename_EmptyName_Throws()
    {
        var code = NewCode();

        var ex = Assert.Throws<DomainRuleViolation>(() => code.Rename("عزل", " "));

        Assert.Equal("core.cost_code_name_required", ex.Code);
    }
}

public sealed class CostCodeCategoriesTests
{
    [Theory]
    [InlineData("material")]
    [InlineData("labour")]
    [InlineData("subcontract")]
    [InlineData("equipment")]
    [InlineData("other")]
    public void IsValid_KnownCategory_ReturnsTrue(string category)
    {
        Assert.True(CostCodeCategories.IsValid(category));
    }

    [Theory]
    [InlineData("consultancy")]
    [InlineData("")]
    [InlineData(null)]
    public void IsValid_UnknownCategory_ReturnsFalse(string? category)
    {
        Assert.False(CostCodeCategories.IsValid(category));
    }

    [Fact]
    public void Normalize_TrimsAndLowercases()
    {
        Assert.Equal("material", CostCodeCategories.Normalize("  MATERIAL  "));
    }

    [Fact]
    public void All_ContainsEveryCategory()
    {
        Assert.Equal(5, CostCodeCategories.All.Count);
    }
}
