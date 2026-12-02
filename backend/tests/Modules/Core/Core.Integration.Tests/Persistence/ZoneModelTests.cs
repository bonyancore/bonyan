using Construction.Core.Core.Domain.WorkPackages;
using Construction.Core.Core.Domain.Zones;
using Construction.Core.Infrastructure.Persistence;
using Construction.Persistence.Tenancy;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Construction.Core.Integration.Tests.Persistence;

public sealed class ZoneModelTests
{
    private static CoreDbContext BuildContext()
    {
        var options = new DbContextOptionsBuilder<CoreDbContext>()
            .UseNpgsql(
                "Host=localhost;Database=dummy;Username=dummy;Password=dummy",
                n => n.MigrationsHistoryTable("__ef_migrations_history", CoreDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .Options;

        return new CoreDbContext(options, new SettableTenantContext());
    }

    [Fact]
    public void Zones_Table_Is_In_Core_Schema()
    {
        using var ctx = BuildContext();
        var et = ctx.Model.FindEntityType(typeof(ProjectZone))!;

        Assert.Equal("zones", et.GetTableName());
        Assert.Equal("core", et.GetSchema());
    }

    [Fact]
    public void Zones_Has_Unique_Index_On_TenantId_ProjectId_Code()
    {
        using var ctx = BuildContext();
        var et = ctx.Model.FindEntityType(typeof(ProjectZone))!;

        var idx = et.GetIndexes().FirstOrDefault(i => i.GetDatabaseName() == "ux_zones_tenant_project_code");
        Assert.NotNull(idx);
        Assert.True(idx.IsUnique);
        Assert.Equal(
            [nameof(ProjectZone.TenantId), nameof(ProjectZone.ProjectId), nameof(ProjectZone.Code)],
            idx.Properties.Select(p => p.Name).ToArray());
    }

    [Fact]
    public void Zones_Has_Tenant_Query_Filter()
    {
        using var ctx = BuildContext();
        var et = ctx.Model.FindEntityType(typeof(ProjectZone))!;

        Assert.NotNull(et.GetDeclaredQueryFilters().FirstOrDefault());
    }

    [Fact]
    public void Zones_Status_Has_Value_Converter()
    {
        using var ctx = BuildContext();
        var et = ctx.Model.FindEntityType(typeof(ProjectZone))!;

        var statusProp = et.FindProperty(nameof(ProjectZone.Status))!;
        Assert.NotNull(statusProp.GetValueConverter());
    }

    [Fact]
    public void WorkPackages_Has_ForeignKey_To_Zones()
    {
        using var ctx = BuildContext();
        var et = ctx.Model.FindEntityType(typeof(WorkPackage))!;

        var fk = et.GetForeignKeys().FirstOrDefault(f => f.PrincipalEntityType.ClrType == typeof(ProjectZone));
        Assert.NotNull(fk);
        Assert.Equal(DeleteBehavior.Restrict, fk.DeleteBehavior);
        Assert.Equal([nameof(WorkPackage.ZoneId)], fk.Properties.Select(p => p.Name).ToArray());
    }
}
