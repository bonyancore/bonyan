using System.Text.Json;
using Construction.Core.Core.Domain.Materials;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Xunit;

namespace Construction.Core.Domain.Tests.Materials;

public sealed class MaterialDomainTests
{
    private static readonly TenantId Tenant = TenantId.From(Guid.NewGuid());

    private static MaterialCategory NewCategory(int validityDays = 7, string nameAr = "أسمنت", string nameEn = "Cement")
        => MaterialCategory.Create(Guid.NewGuid(), Tenant, "cem", nameAr, nameEn, validityDays,
            VolatilityClass.High, sortOrder: 1);

    private static Material NewMaterial(bool requiresReview = false, string nameAr = "أسمنت بورتلاندي",
        int? validityOverride = null, string? seedKey = null)
        => Material.Create(Guid.NewGuid(), Tenant, "MAT-0001", Guid.NewGuid(), nameAr, "Portland cement",
            "KG", "portland cement", requiresReview, validityDaysOverride: validityOverride, seedKey: seedKey);

    // ----------------------------------------------------------- category
    [Fact]
    public void Create_Category_Valid_Succeeds()
    {
        var category = NewCategory();

        Assert.True(category.IsActive);
        Assert.Equal("CEM", category.Code);
        Assert.Equal(7, category.ValidityDays);
        Assert.Equal(VolatilityClass.High, category.VolatilityClass);
        Assert.True(category.IsCustomized);
    }

    [Fact]
    public void Create_Category_ValidityDaysZero_Throws()
    {
        var ex = Assert.Throws<DomainRuleViolation>(() => NewCategory(validityDays: 0));
        Assert.Equal("core.material_validity_invalid", ex.Code);
    }

    [Fact]
    public void Create_Category_BlankName_Throws()
    {
        var ex = Assert.Throws<DomainRuleViolation>(() => NewCategory(nameAr: " "));
        Assert.Equal("core.material_name_required", ex.Code);
    }

    [Fact]
    public void Create_Category_AsItsOwnParent_Throws()
    {
        var id = Guid.NewGuid();
        var ex = Assert.Throws<DomainRuleViolation>(() => MaterialCategory.Create(
            id, Tenant, "CEM", "أسمنت", "Cement", 7, VolatilityClass.Low, 1, parentId: id));
        Assert.Equal("core.material_category_cycle", ex.Code);
    }

    [Fact]
    public void Category_Deactivate_And_Reactivate()
    {
        var category = NewCategory();

        category.Deactivate();
        Assert.False(category.IsActive);

        category.Reactivate();
        Assert.True(category.IsActive);
    }

    [Fact]
    public void Category_UpdateDetails_MarksCustomized_AndRejectsZeroValidity()
    {
        var category = MaterialCategory.Create(Guid.NewGuid(), Tenant, "STL", "حديد", "Steel", 3,
            VolatilityClass.High, 1, seedKey: "cat.stl");
        Assert.False(category.IsCustomized);

        category.UpdateDetails("حديد تسليح", "Rebar", 5, 2, null, "KG");

        Assert.True(category.IsCustomized);
        Assert.Equal(5, category.ValidityDays);
        Assert.Equal("kg", category.DefaultUnitCode);
        var ex = Assert.Throws<DomainRuleViolation>(() => category.UpdateDetails("حديد", "Steel", 0, 1, null, null));
        Assert.Equal("core.material_validity_invalid", ex.Code);
    }

    // ---------------------------------------------------------- attribute
    [Fact]
    public void Attribute_Create_RequiresSnakeCaseKey()
    {
        var ex = Assert.Throws<DomainRuleViolation>(() => CategoryAttributeDefinition.Create(
            Guid.NewGuid(), Tenant, Guid.NewGuid(), "Grade 40", "درجة", "Grade", AttributeDataType.Text,
            true, false, 1));
        Assert.Equal("core.material_attribute_invalid", ex.Code);
    }

    [Fact]
    public void Attribute_Enum_RequiresValues_AndOthersRejectThem()
    {
        var values = JsonDocument.Parse("""[{"value":"40","name_ar":"٤٠","name_en":"40"}]""");

        var enumAttr = CategoryAttributeDefinition.Create(Guid.NewGuid(), Tenant, Guid.NewGuid(), "grade",
            "درجة", "Grade", AttributeDataType.Enum, true, true, 1, enumValues: values);
        Assert.Equal(AttributeDataType.Enum, enumAttr.DataType);

        Assert.Equal("core.material_attribute_invalid", Assert.Throws<DomainRuleViolation>(() =>
            CategoryAttributeDefinition.Create(Guid.NewGuid(), Tenant, Guid.NewGuid(), "grade",
                "درجة", "Grade", AttributeDataType.Enum, true, true, 1)).Code);
        Assert.Equal("core.material_attribute_invalid", Assert.Throws<DomainRuleViolation>(() =>
            CategoryAttributeDefinition.Create(Guid.NewGuid(), Tenant, Guid.NewGuid(), "grade",
                "درجة", "Grade", AttributeDataType.Text, true, true, 1, enumValues: values)).Code);
    }

    [Theory]
    [InlineData("""[]""")]
    [InlineData("""["42.5N"]""")]
    [InlineData("""[{"value":"A","name_ar":"أ"}]""")]
    [InlineData("""[{"value":" ","name_ar":"أ","name_en":"A"}]""")]
    [InlineData("""[{"value":"A","name_ar":"أ","name_en":"A"},{"value":"A","name_ar":"ب","name_en":"B"}]""")]
    public void Attribute_Enum_RejectsMalformedEntries(string json)
    {
        var ex = Assert.Throws<DomainRuleViolation>(() => CategoryAttributeDefinition.Create(
            Guid.NewGuid(), Tenant, Guid.NewGuid(), "grade", "درجة", "Grade", AttributeDataType.Enum,
            true, true, 1, enumValues: JsonDocument.Parse(json)));
        Assert.Equal("core.material_attribute_invalid", ex.Code);
    }

    [Fact]
    public void Attribute_Unit_IsOnlyAllowedForNumbers()
    {
        var number = CategoryAttributeDefinition.Create(Guid.NewGuid(), Tenant, Guid.NewGuid(), "diameter_mm",
            "القطر", "Diameter", AttributeDataType.Number, true, true, 1, unitCode: "MM");
        Assert.Equal("mm", number.UnitCode);

        Assert.Equal("core.material_attribute_invalid", Assert.Throws<DomainRuleViolation>(() =>
            CategoryAttributeDefinition.Create(Guid.NewGuid(), Tenant, Guid.NewGuid(), "brand",
                "الماركة", "Brand", AttributeDataType.Text, false, false, 1, unitCode: "mm")).Code);
    }

    // ----------------------------------------------------------- material
    [Fact]
    public void Create_Material_Valid_Succeeds()
    {
        var active = NewMaterial(requiresReview: false);
        var pending = NewMaterial(requiresReview: true);

        Assert.Equal(MaterialStatus.Active, active.Status);
        Assert.Equal(MaterialStatus.PendingReview, pending.Status);
        Assert.Equal("kg", active.BaseUnitCode);
        Assert.Equal("{}", active.Specs.RootElement.GetRawText());
        Assert.True(active.IsCustomized);
        Assert.False(active.IsStandard);
    }

    [Fact]
    public void Create_Material_TreatsJsonNullSpecs_AsEmptyObject()
    {
        // System.Text.Json deserialises a JSON null into a JsonDocument of kind Null.
        var material = Material.Create(Guid.NewGuid(), Tenant, "MAT-0002", Guid.NewGuid(), "أسمنت", "Cement",
            "kg", "cement", false, specs: JsonDocument.Parse("null"));

        Assert.Equal(JsonValueKind.Object, material.Specs.RootElement.ValueKind);
    }

    [Fact]
    public void Create_Material_FromSeed_IsStandard()
    {
        var material = NewMaterial(seedKey: "mat.cem.001");

        Assert.True(material.IsStandard);
        Assert.False(material.IsCustomized);
    }

    [Fact]
    public void Create_Material_BlankNameAr_Throws()
    {
        var ex = Assert.Throws<DomainRuleViolation>(() => NewMaterial(nameAr: ""));
        Assert.Equal("core.material_name_required", ex.Code);
    }

    [Fact]
    public void Create_Material_ValidityOverrideZero_Throws()
    {
        var ex = Assert.Throws<DomainRuleViolation>(() => NewMaterial(validityOverride: 0));
        Assert.Equal("core.material_validity_invalid", ex.Code);
    }

    [Fact]
    public void Approve_FromPendingReview_Succeeds()
    {
        var material = NewMaterial(requiresReview: true);

        material.Approve();

        Assert.Equal(MaterialStatus.Active, material.Status);
    }

    [Fact]
    public void Approve_FromActive_ThrowsInvalidTransition()
    {
        var material = NewMaterial();

        var ex = Assert.Throws<DomainRuleViolation>(material.Approve);
        Assert.Equal("core.material_invalid_transition", ex.Code);
    }

    [Fact]
    public void Deactivate_FromActive_Succeeds()
    {
        var material = NewMaterial();

        material.Deactivate();

        Assert.Equal(MaterialStatus.Inactive, material.Status);
    }

    [Fact]
    public void Deactivate_FromInactive_ThrowsInvalidTransition()
    {
        var material = NewMaterial();
        material.Deactivate();

        var ex = Assert.Throws<DomainRuleViolation>(material.Deactivate);
        Assert.Equal("core.material_invalid_transition", ex.Code);
    }

    [Fact]
    public void Reactivate_FromInactive_Succeeds_AndFromActiveThrows()
    {
        var material = NewMaterial();
        Assert.Equal("core.material_invalid_transition", Assert.Throws<DomainRuleViolation>(material.Reactivate).Code);

        material.Deactivate();
        material.Reactivate();

        Assert.Equal(MaterialStatus.Active, material.Status);
    }

    [Fact]
    public void MarkMerged_SetsStatusAndTarget()
    {
        var material = NewMaterial();
        var target = Guid.NewGuid();

        material.MarkMerged(target);

        Assert.Equal(MaterialStatus.Merged, material.Status);
        Assert.Equal(target, material.MergedIntoId);
    }

    [Fact]
    public void MarkMerged_AlreadyMerged_Throws()
    {
        var material = NewMaterial();
        material.MarkMerged(Guid.NewGuid());

        var ex = Assert.Throws<DomainRuleViolation>(() => material.MarkMerged(Guid.NewGuid()));
        Assert.Equal("core.material_already_merged", ex.Code);
    }

    // -------------------------------------------------------------- alias
    [Fact]
    public void Alias_BlankText_Throws()
    {
        var ex = Assert.Throws<DomainRuleViolation>(() => MaterialAlias.Create(
            Guid.NewGuid(), Tenant, Guid.NewGuid(), "  ", ""));
        Assert.Equal("core.material_alias_invalid", ex.Code);
    }

    [Fact]
    public void Alias_Create_KeepsTextAndSupplierScope()
    {
        var supplier = Guid.NewGuid();

        var alias = MaterialAlias.Create(Guid.NewGuid(), Tenant, Guid.NewGuid(), " حديد عز ", "حديد عز", supplier);

        Assert.Equal("حديد عز", alias.AliasText);
        Assert.Equal(supplier, alias.SupplierPartyId);
    }

    // ------------------------------------------------------ normalisation
    [Fact]
    public void Normalize_UnifiesArabicVariants_Digits_AndPunctuation()
    {
        Assert.Equal("اسمنت بورتلاندي 42 5", MaterialNormalization.Normalize("  أسمنتٌ  بورتلاندي (٤٢.٥) "));
        Assert.Equal("حديد عز grade 40", MaterialNormalization.Normalize("حديد عز - Grade 40"));
        Assert.Equal(string.Empty, MaterialNormalization.Normalize("   "));
        Assert.Equal(string.Empty, MaterialNormalization.Normalize(null));
    }

    [Fact]
    public void BuildSearchText_ConcatenatesNamesAndSpecs()
    {
        var text = MaterialNormalization.BuildSearchText("أسمنت", "Cement", null, "EN 197-1");

        Assert.Equal("اسمنت cement en 197 1", text);
    }

    // -------------------------------------------------------------- enums
    [Fact]
    public void EnumRoundtrip_AllMaterialStatuses()
    {
        foreach (var status in Enum.GetValues<MaterialStatus>())
            Assert.Equal(status, MaterialEnumExtensions.ParseMaterialStatus(status.ToDbValue()));

        Assert.Throws<ArgumentOutOfRangeException>(() => MaterialEnumExtensions.ParseMaterialStatus("nope"));
    }

    [Fact]
    public void EnumRoundtrip_AllVolatilityClasses()
    {
        foreach (var volatility in Enum.GetValues<VolatilityClass>())
            Assert.Equal(volatility, MaterialEnumExtensions.ParseVolatilityClass(volatility.ToDbValue()));

        Assert.Throws<ArgumentOutOfRangeException>(() => MaterialEnumExtensions.ParseVolatilityClass("nope"));
    }

    [Fact]
    public void EnumRoundtrip_AllAttributeDataTypes()
    {
        foreach (var type in Enum.GetValues<AttributeDataType>())
            Assert.Equal(type, MaterialEnumExtensions.ParseAttributeDataType(type.ToDbValue()));

        Assert.Throws<ArgumentOutOfRangeException>(() => MaterialEnumExtensions.ParseAttributeDataType("nope"));
    }
}
