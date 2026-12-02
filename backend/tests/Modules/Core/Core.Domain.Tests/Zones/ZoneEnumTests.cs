using Construction.Core.Core.Domain.Zones;
using Xunit;

namespace Construction.Core.Domain.Tests.Zones;

public sealed class ZoneEnumTests
{
    [Theory]
    [InlineData(ZoneStatus.Active, "active")]
    [InlineData(ZoneStatus.Archived, "archived")]
    public void ZoneStatus_RoundTrips(ZoneStatus status, string dbValue)
    {
        Assert.Equal(dbValue, status.ToDbValue());
        Assert.Equal(status, ZoneEnumExtensions.ParseZoneStatus(dbValue));
    }

    [Fact]
    public void ZoneStatus_UnknownValue_ThrowsArgumentOutOfRangeException()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ZoneEnumExtensions.ParseZoneStatus("unknown"));
    }

    [Theory]
    [InlineData(ZoneType.Phase, "phase")]
    [InlineData(ZoneType.Building, "building")]
    [InlineData(ZoneType.Floor, "floor")]
    [InlineData(ZoneType.Area, "area")]
    [InlineData(ZoneType.Unit, "unit")]
    [InlineData(ZoneType.External, "external")]
    public void ZoneType_RoundTrips(ZoneType type, string dbValue)
    {
        Assert.Equal(dbValue, type.ToDbValue());
        Assert.Equal(type, ZoneEnumExtensions.ParseZoneType(dbValue));
    }

    [Fact]
    public void ZoneType_UnknownValue_ThrowsArgumentOutOfRangeException()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ZoneEnumExtensions.ParseZoneType("unknown"));
    }
}
