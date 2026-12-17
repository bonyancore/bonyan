using Construction.Core.Core.Domain.Zones;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Xunit;

namespace Construction.Core.Domain.Tests.Zones;

public sealed class ProjectZoneTests
{
    private static readonly TenantId DefaultTenant = TenantId.From(Guid.NewGuid());
    private static readonly Guid DefaultProjectId = Guid.NewGuid();

    [Fact]
    public void Create_WithValidData_ReturnsActiveZone()
    {
        var zone = ProjectZone.Create(
            id: Guid.NewGuid(),
            tenantId: DefaultTenant,
            projectId: DefaultProjectId,
            code: "  B3-F2  ",
            nameAr: "  الدور الثاني  ",
            zoneType: ZoneType.Floor,
            path: "/B3/B3-F2",
            depth: 2,
            sortOrder: 1,
            parentId: Guid.NewGuid(),
            nameEn: "  Floor 2  ",
            levelNo: 2,
            grossAreaM2: 450.25m);

        Assert.Equal(ZoneStatus.Active, zone.Status);
        Assert.Equal("B3-F2", zone.Code);
        Assert.Equal("الدور الثاني", zone.NameAr);
        Assert.Equal("Floor 2", zone.NameEn);
        Assert.Equal(ZoneType.Floor, zone.ZoneType);
        Assert.Equal("/B3/B3-F2", zone.Path);
        Assert.Equal(2, zone.Depth);
        Assert.Equal(2, zone.LevelNo);
        Assert.Equal(450.25m, zone.GrossAreaM2);
    }

    [Fact]
    public void Create_WithBlankCode_ThrowsArgumentException()
    {
        var ex = Assert.Throws<ArgumentException>(() => ProjectZone.Create(
            Guid.NewGuid(), DefaultTenant, DefaultProjectId, "   ", "الدور", ZoneType.Floor, "/X", 1, 1));
        Assert.Equal("code", ex.ParamName);
    }

    [Fact]
    public void Create_WithBlankNameAr_ThrowsZoneNameRequired()
    {
        var ex = Assert.Throws<DomainRuleViolation>(() => ProjectZone.Create(
            Guid.NewGuid(), DefaultTenant, DefaultProjectId, "B3", "   ", ZoneType.Building, "/B3", 1, 1));
        Assert.Equal("core.zone_name_required", ex.Code);
    }

    [Fact]
    public void Create_WithDepthZero_ThrowsDepthExceeded()
    {
        var ex = Assert.Throws<DomainRuleViolation>(() => ProjectZone.Create(
            Guid.NewGuid(), DefaultTenant, DefaultProjectId, "B3", "مبنى", ZoneType.Building, "/B3", 0, 1));
        Assert.Equal("core.zone_depth_exceeded", ex.Code);
    }

    [Fact]
    public void Create_WithDepthSix_ThrowsDepthExceeded()
    {
        var ex = Assert.Throws<DomainRuleViolation>(() => ProjectZone.Create(
            Guid.NewGuid(), DefaultTenant, DefaultProjectId, "U1", "وحدة", ZoneType.Unit, "/P/B/F/A/U/U1", 6, 1));
        Assert.Equal("core.zone_depth_exceeded", ex.Code);
    }

    [Fact]
    public void Create_WithDepthFive_Succeeds()
    {
        var zone = ProjectZone.Create(
            Guid.NewGuid(), DefaultTenant, DefaultProjectId, "U1", "وحدة 1", ZoneType.Unit, "/P1/B3/F2/A1/U1", 5, 1);

        Assert.Equal(5, zone.Depth);
        Assert.Equal(ZoneStatus.Active, zone.Status);
    }

    [Fact]
    public void Rename_WithValidName_UpdatesNameAr()
    {
        var zone = ProjectZone.Create(
            Guid.NewGuid(), DefaultTenant, DefaultProjectId, "B3", "مبنى 3", ZoneType.Building, "/B3", 1, 1);

        zone.Rename("  برج 3  ", "  Tower 3  ");

        Assert.Equal("برج 3", zone.NameAr);
        Assert.Equal("Tower 3", zone.NameEn);
    }

    [Fact]
    public void Rename_WithBothNamesBlank_ThrowsZoneNameRequired()
    {
        var zone = ProjectZone.Create(
            Guid.NewGuid(), DefaultTenant, DefaultProjectId, "B3", "مبنى 3", ZoneType.Building, "/B3", 1, 1);

        var ex = Assert.Throws<DomainRuleViolation>(() => zone.Rename("  ", " "));
        Assert.Equal("core.zone_name_required", ex.Code);

        zone.Rename("  ", "Tower 3");
        Assert.Equal("Tower 3", zone.NameEn);
    }

    [Fact]
    public void Archive_ActiveZone_SetsArchived()
    {
        var zone = ProjectZone.Create(
            Guid.NewGuid(), DefaultTenant, DefaultProjectId, "B3", "مبنى 3", ZoneType.Building, "/B3", 1, 1);

        zone.Archive();

        Assert.Equal(ZoneStatus.Archived, zone.Status);
    }

    [Fact]
    public void Archive_AlreadyArchived_IsNoOp()
    {
        var zone = ProjectZone.Create(
            Guid.NewGuid(), DefaultTenant, DefaultProjectId, "B3", "مبنى 3", ZoneType.Building, "/B3", 1, 1);

        zone.Archive();
        zone.Archive();

        Assert.Equal(ZoneStatus.Archived, zone.Status);
    }

    [Fact]
    public void Reactivate_ArchivedZone_SetsActive()
    {
        var zone = ProjectZone.Create(
            Guid.NewGuid(), DefaultTenant, DefaultProjectId, "B3", "مبنى 3", ZoneType.Building, "/B3", 1, 1);

        zone.Archive();
        zone.Reactivate();

        Assert.Equal(ZoneStatus.Active, zone.Status);
    }

    [Fact]
    public void Move_ToSelf_ThrowsZoneCycle()
    {
        var id = Guid.NewGuid();
        var zone = ProjectZone.Create(
            id, DefaultTenant, DefaultProjectId, "B3", "مبنى 3", ZoneType.Building, "/B3", 1, 1);

        var ex = Assert.Throws<DomainRuleViolation>(() => zone.Move(id, "/B3/B3", 2, 1));
        Assert.Equal("core.zone_cycle", ex.Code);
    }
}
