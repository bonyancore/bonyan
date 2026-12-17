using Construction.Core.Core.Domain.Units;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Xunit;

namespace Construction.Core.Domain.Tests.Units;

public sealed class UnitConverterTests
{
    private static readonly TenantId Tenant = TenantId.From(Guid.NewGuid());
    private static readonly Guid CementId = Guid.NewGuid();

    // Base units plus the cement pack unit from the spec example.
    private static readonly Unit Metre = Unit.Create(
        Guid.NewGuid(), Tenant, "m", "متر", "Metre", UnitDimensions.Length, 1);

    private static readonly Unit Kilogram = Unit.Create(
        Guid.NewGuid(), Tenant, "kg", "كيلوجرام", "Kilogram", UnitDimensions.Mass, 1);

    private static readonly Unit Tonne = Unit.Create(
        Guid.NewGuid(), Tenant, "t", "طن", "Tonne", UnitDimensions.Mass, 2,
        baseUnitCode: "kg", toBaseFactor: 1000m);

    private static readonly Unit Bag = Unit.Create(
        Guid.NewGuid(), Tenant, "bag", "كيس", "Bag", UnitDimensions.Mass, 3);

    private static readonly Unit CubicMetre = Unit.Create(
        Guid.NewGuid(), Tenant, "m3", "متر مكعب", "Cubic Metre", UnitDimensions.Volume, 1);

    private static readonly Unit Litre = Unit.Create(
        Guid.NewGuid(), Tenant, "l", "لتر", "Litre", UnitDimensions.Volume, 2,
        baseUnitCode: "m3", toBaseFactor: 0.001m);

    private static readonly Unit[] AllUnits = [Metre, Kilogram, Tonne, Bag, CubicMetre, Litre];

    private static UnitConverter ConverterWith(params UnitConversion[] conversions) =>
        new(AllUnits, conversions);

    private static UnitConversion Row(
        string from, string to, decimal factor, Guid? materialId = null, string kind = UnitConversionKinds.Pack)
        => UnitConversion.Create(Guid.NewGuid(), Tenant, from, to, factor, kind, materialId);

    [Fact]
    public void Convert_SameUnit_ReturnsQty()
    {
        var result = ConverterWith().Convert(60m, "t", "t");

        Assert.True(result.IsSuccess);
        Assert.Equal(60m, result.Value);
    }

    [Fact]
    public void Convert_DirectRow_UsesRow()
    {
        // 60 t -> bag for cement: 60 * 50 = 3000
        var converter = ConverterWith(Row("t", "bag", 50m, CementId));

        var result = converter.Convert(60m, "t", "bag", CementId);

        Assert.True(result.IsSuccess);
        Assert.Equal(3000m, result.Value);
    }

    [Fact]
    public void Convert_InverseRow_Divides()
    {
        // 3000 bags -> t: 3000 / 50 = 60
        var converter = ConverterWith(Row("t", "bag", 50m, CementId));

        var result = converter.Convert(3000m, "bag", "t", CementId);

        Assert.True(result.IsSuccess);
        Assert.Equal(60m, result.Value);
    }

    [Fact]
    public void Convert_SameDimension_UsesBaseFactors()
    {
        // 1 t = 1000 kg through the shared base factor.
        var result = ConverterWith().Convert(1m, "t", "kg");

        Assert.True(result.IsSuccess);
        Assert.Equal(1000m, result.Value);
    }

    [Fact]
    public void Convert_SameDimension_Volume_UsesBaseFactors()
    {
        // 2500 l = 2.5 m3
        var result = ConverterWith().Convert(2500m, "l", "m3");

        Assert.True(result.IsSuccess);
        Assert.Equal(2.5m, result.Value);
    }

    [Fact]
    public void Convert_TwoHop_CementBagToTon()
    {
        // The spec example, expressed the other way round: 1200 bags -> t.
        // bag -> kg needs the material row, then kg -> t is the base factor.
        var converter = ConverterWith(Row("bag", "kg", 50m, CementId));

        var result = converter.Convert(1200m, "bag", "t", CementId);

        Assert.True(result.IsSuccess);
        Assert.Equal(60m, result.Value);
    }

    [Fact]
    public void Convert_GeneralRow_AppliesWhenNoMaterialRow()
    {
        var converter = ConverterWith(Row("t", "bag", 20m));

        var result = converter.Convert(2m, "t", "bag");

        Assert.True(result.IsSuccess);
        Assert.Equal(40m, result.Value);
    }

    [Fact]
    public void Convert_MaterialRowWinsOverGeneralRow()
    {
        var converter = ConverterWith(
            Row("t", "bag", 20m),
            Row("t", "bag", 50m, CementId));

        var result = converter.Convert(2m, "t", "bag", CementId);

        Assert.True(result.IsSuccess);
        Assert.Equal(100m, result.Value);
    }

    [Fact]
    public void Convert_NoPossiblePath_Fails()
    {
        // No row and different dimensions: mass -> volume has no path.
        var result = ConverterWith().Convert(1m, "kg", "m3");

        Assert.True(result.IsFailure);
        Assert.Equal("core.unit_conversion_unavailable", result.Error.Code);
    }

    [Fact]
    public void Convert_UnknownUnit_Fails()
    {
        var result = ConverterWith().Convert(1m, "kg", "parsec");

        Assert.True(result.IsFailure);
        Assert.Equal("core.unit_not_found", result.Error.Code);
    }

    [Fact]
    public void Convert_NonZeroInputNeverRoundsToZero()
    {
        // 0.000001 m3 -> l is 0.001 l; with 2 decimals + 2 the value survives.
        var result = ConverterWith().Convert(0.000001m, "m3", "l");

        Assert.True(result.IsSuccess);
        Assert.NotEqual(0m, result.Value);
        Assert.Equal(0.001m, result.Value);
    }

    [Fact]
    public void Convert_RoundsToTargetDecimalsPlusTwo()
    {
        // 1 m3 = 1000 l exactly; 1/3 m3 -> l = 333.3333 (2 + 2 decimals).
        var result = ConverterWith().Convert(1m / 3m, "m3", "l");

        Assert.True(result.IsSuccess);
        Assert.Equal(333.3333m, result.Value);
    }

    [Fact]
    public void UnitExists_ReflectsKnownCodes()
    {
        var converter = ConverterWith();

        Assert.True(converter.UnitExists("KG"));
        Assert.False(converter.UnitExists("parsec"));
    }

    [Fact]
    public void UnitConversion_Create_SameUnit_Throws()
    {
        var ex = Assert.Throws<DomainRuleViolation>(() =>
            UnitConversion.Create(Guid.NewGuid(), Tenant, "kg", "KG", 1m, UnitConversionKinds.Cross));

        Assert.Equal("core.unit_conversion_same_unit", ex.Code);
    }

    [Fact]
    public void UnitConversion_Create_NegativeFactor_Throws()
    {
        var ex = Assert.Throws<DomainRuleViolation>(() =>
            UnitConversion.Create(Guid.NewGuid(), Tenant, "t", "bag", 0m, UnitConversionKinds.Pack));

        Assert.Equal("core.unit_factor_invalid", ex.Code);
    }

    [Fact]
    public void UnitConversion_Create_UnknownKind_Throws()
    {
        var ex = Assert.Throws<DomainRuleViolation>(() =>
            UnitConversion.Create(Guid.NewGuid(), Tenant, "t", "bag", 50m, "weight"));

        Assert.Equal("core.unit_conversion_kind_invalid", ex.Code);
    }

    [Fact]
    public void MaterialInverse_TakesPrecedenceOver_GeneralForward()
    {
        var materialId = Guid.NewGuid();
        var generalForward = UnitConversion.Create(
            Guid.NewGuid(), Tenant, "KG", "BAG", 0.04m, UnitConversionKinds.Pack); // general: 1 kg = 0.04 bag (25 kg/bag)
        var materialInverse = UnitConversion.Create(
            Guid.NewGuid(), Tenant, "BAG", "KG", 50m, UnitConversionKinds.Pack, materialId); // material: 1 bag = 50 kg

        var converter = ConverterWith(generalForward, materialInverse);
        var result = converter.Convert(100m, "kg", "bag", materialId);

        Assert.True(result.IsSuccess);
        Assert.Equal(2m, result.Value); // 100 / 50 = 2 bags (not 100 * 0.04 = 4)
    }
}
