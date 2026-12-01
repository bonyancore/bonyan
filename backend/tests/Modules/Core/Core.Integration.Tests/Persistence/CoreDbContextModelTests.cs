using Construction.Core.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Construction.Core.Integration.Tests.Persistence;

/// <summary>
/// Verifies the EF model (table names, schema, indexes, filters) without a real database.
/// </summary>
public sealed class CoreDbContextModelTests
{
    private static CoreDbContext BuildContext()
    {
        var options = new DbContextOptionsBuilder<CoreDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new CoreDbContext(options, new Construction.Persistence.Tenancy.SettableTenantContext());
    }

    [Fact]
    public void Projects_Table_Is_In_Core_Schema()
    {
        using var ctx = BuildContext();
        var et = ctx.Model.FindEntityType(typeof(Construction.Core.Core.Domain.Projects.Project))!;
        Assert.Equal("projects", et.GetTableName());
        Assert.Equal("core", et.GetSchema());
    }

    [Fact]
    public void WorkPackages_Table_Is_In_Core_Schema()
    {
        using var ctx = BuildContext();
        var et = ctx.Model.FindEntityType(typeof(Construction.Core.Core.Domain.WorkPackages.WorkPackage))!;
        Assert.Equal("work_packages", et.GetTableName());
        Assert.Equal("core", et.GetSchema());
    }

    [Fact]
    public void Projects_Has_Unique_Index_On_TenantId_Code()
    {
        using var ctx = BuildContext();
        var et = ctx.Model.FindEntityType(typeof(Construction.Core.Core.Domain.Projects.Project))!;
        var idx = et.GetIndexes().FirstOrDefault(i =>
            i.IsUnique && i.Properties.Select(p => p.Name).SequenceEqual(["TenantId", "Code"]));
        Assert.NotNull(idx);
    }

    [Fact]
    public void WorkPackages_Has_Unique_Index_On_TenantId_ProjectId_Code()
    {
        using var ctx = BuildContext();
        var et = ctx.Model.FindEntityType(typeof(Construction.Core.Core.Domain.WorkPackages.WorkPackage))!;
        var idx = et.GetIndexes().FirstOrDefault(i =>
            i.IsUnique && i.Properties.Select(p => p.Name).SequenceEqual(["TenantId", "ProjectId", "Code"]));
        Assert.NotNull(idx);
    }

    [Fact]
    public void Projects_Has_Tenant_Query_Filter()
    {
        using var ctx = BuildContext();
        var et = ctx.Model.FindEntityType(typeof(Construction.Core.Core.Domain.Projects.Project))!;
        Assert.NotNull(et.GetDeclaredQueryFilters().FirstOrDefault());
    }

    [Fact]
    public void WorkPackages_Has_Tenant_Query_Filter()
    {
        using var ctx = BuildContext();
        var et = ctx.Model.FindEntityType(typeof(Construction.Core.Core.Domain.WorkPackages.WorkPackage))!;
        Assert.NotNull(et.GetDeclaredQueryFilters().FirstOrDefault());
    }

    [Fact]
    public void Projects_Status_Has_Value_Converter()
    {
        using var ctx = BuildContext();
        var et = ctx.Model.FindEntityType(typeof(Construction.Core.Core.Domain.Projects.Project))!;
        var prop = et.FindProperty("Status")!;
        Assert.NotNull(prop.GetValueConverter());
    }
}


