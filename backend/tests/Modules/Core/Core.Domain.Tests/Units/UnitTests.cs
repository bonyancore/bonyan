using Construction.Core.Core.Domain.Units;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Xunit;

namespace Construction.Core.Domain.Tests.Units;

public sealed class UnitTests
{
    private static readonly TenantId Tenant = TenantId.From(Guid.NewGuid());

    private static Unit NewUnit(
        string code = "m",
        string dimension = UnitDimensions.Length,
        bool isSystem = false,
        string? baseUnitCode = null,
        decimal? toBaseFactor = null)
        => Unit.Create(
            Guid.NewGuid(),
            Tenant,
            code,
            $"وحدة {code}",
            $"Unit {code}",
            dimension,
            sortOrder: 1,
            baseUnitCode: baseUnitCode,
            toBaseFactor: toBaseFactor,
            isSystem: isSystem);

    [Fact]
    public void Create_ValidUnit_Succeeds()
    {
        var unit = Unit.Create(
            Guid.NewGuid(), Tenant, "  M3  ", "  متر مكعب  ", "  Cubic Metre  ",
            UnitDimensions.Volume, sortOrder: 3, quantityDecimals: 3,
            symbolAr: "م3", symbolEn: "m³");

        Assert.Equal("m3", unit.Code);
        Assert.Equal("متر مكعب", unit.NameAr);
        Assert.Equal("Cubic Metre", unit.NameEn);
        Assert.Equal("م3", unit.SymbolAr);
        Assert.Equal("m³", unit.SymbolEn);
        Assert.Equal(UnitDimensions.Volume, unit.Dimension);
        Assert.Equal(3, unit.QuantityDecimals);
        Assert.True(unit.IsActive);
        Assert.False(unit.IsSystem);
    }

    [Fact]
    public void Create_BlankCode_Throws()
    {
        var ex = Assert.Throws<ArgumentException>(() => Unit.Create(
            Guid.NewGuid(), Tenant, "   ", "متر", "Metre", UnitDimensions.Length, 1));

        Assert.Equal("code", ex.ParamName);
    }

    [Fact]
    public void Create_BlankNameAr_Throws()
    {
        var ex = Assert.Throws<DomainRuleViolation>(() => Unit.Create(
            Guid.NewGuid(), Tenant, "m", "   ", "Metre", UnitDimensions.Length, 1));

        Assert.Equal("core.unit_name_required", ex.Code);
    }

    [Fact]
    public void Create_NegativeFactor_Throws()
    {
        var ex = Assert.Throws<DomainRuleViolation>(() => NewUnit(
            code: "km", baseUnitCode: "m", toBaseFactor: -1m));

        Assert.Equal("core.unit_factor_invalid", ex.Code);
    }

    [Fact]
    public void Create_BaseUnitWithoutFactor_Throws()
    {
        var ex = Assert.Throws<DomainRuleViolation>(() => NewUnit(code: "km", baseUnitCode: "m"));

        Assert.Equal("core.unit_factor_invalid", ex.Code);
    }

    [Fact]
    public void Create_UnknownDimension_Throws()
    {
        var ex = Assert.Throws<DomainRuleViolation>(() => NewUnit(code: "x", dimension: "weight"));

        Assert.Equal("core.unit_dimension_invalid", ex.Code);
    }

    [Fact]
    public void Retire_SystemUnit_Throws()
    {
        var unit = NewUnit(isSystem: true);

        var ex = Assert.Throws<DomainRuleViolation>(unit.Retire);

        Assert.Equal("core.unit_system_immutable", ex.Code);
    }

    [Fact]
    public void UpdateDetails_SystemUnit_Throws()
    {
        var unit = NewUnit(isSystem: true);

        var ex = Assert.Throws<DomainRuleViolation>(() =>
            unit.UpdateDetails("متر", "Metre", null, null, 2));

        Assert.Equal("core.unit_system_immutable", ex.Code);
    }

    [Fact]
    public void Retire_TenantUnit_SetsInactive()
    {
        var unit = NewUnit();

        unit.Retire();

        Assert.False(unit.IsActive);
    }
}
