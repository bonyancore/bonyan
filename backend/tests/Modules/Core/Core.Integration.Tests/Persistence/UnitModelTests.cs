using Construction.Core.Core.Domain.Units;
using Construction.Core.Infrastructure.Persistence;
using Construction.Kernel.Persistence;
using Construction.Persistence.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Xunit;

namespace Construction.Core.Integration.Tests.Persistence;

/// <summary>
/// Verifies the COR-105 EF model (tables, columns, checks, indexes, concurrency tokens)
/// without needing Docker.
/// </summary>
public sealed class UnitModelTests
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

    /// <summary>
    /// Check constraints and index annotations live in the design-time model only;
    /// the runtime (read-optimized) model does not carry them.
    /// </summary>
    private static IModel DesignTimeModel(CoreDbContext ctx) =>
        ctx.GetService<IDesignTimeModel>().Model;

    [Fact]
    public void Units_Table_Is_In_Core_Schema()
    {
        using var ctx = BuildContext();
        var et = ctx.Model.FindEntityType(typeof(Unit))!;

        Assert.Equal("units", et.GetTableName());
        Assert.Equal("core", et.GetSchema());
    }

    [Fact]
    public void UnitConversions_Table_Is_In_Core_Schema()
    {
        using var ctx = BuildContext();
        var et = ctx.Model.FindEntityType(typeof(UnitConversion))!;

        Assert.Equal("unit_conversions", et.GetTableName());
        Assert.Equal("core", et.GetSchema());
    }

    [Fact]
    public void Units_Columns_Use_SnakeCase()
    {
        using var ctx = BuildContext();
        var et = ctx.Model.FindEntityType(typeof(Unit))!;
        var table = StoreObjectIdentifier.Table("units", "core");

        var columns = et.GetProperties()
            .Select(p => p.GetColumnName(table))
            .Where(n => n is not null)
            .ToList();

        Assert.Contains("tenant_id", columns);
        Assert.Contains("code", columns);
        Assert.Contains("name_ar", columns);
        Assert.Contains("name_en", columns);
        Assert.Contains("dimension", columns);
        Assert.Contains("base_unit_code", columns);
        Assert.Contains("to_base_factor", columns);
        Assert.Contains("quantity_decimals", columns);
        Assert.Contains("is_system", columns);
        Assert.Contains("is_active", columns);
        Assert.Contains("sort_order", columns);
        Assert.Contains("created_at", columns);
        Assert.Contains("updated_at", columns);
    }

    [Fact]
    public void UnitConversions_Columns_Use_SnakeCase()
    {
        using var ctx = BuildContext();
        var et = ctx.Model.FindEntityType(typeof(UnitConversion))!;
        var table = StoreObjectIdentifier.Table("unit_conversions", "core");

        var columns = et.GetProperties()
            .Select(p => p.GetColumnName(table))
            .Where(n => n is not null)
            .ToList();

        Assert.Contains("tenant_id", columns);
        Assert.Contains("from_unit_code", columns);
        Assert.Contains("to_unit_code", columns);
        Assert.Contains("factor", columns);
        Assert.Contains("material_id", columns);
        Assert.Contains("kind", columns);
        Assert.Contains("note", columns);
    }

    [Fact]
    public void Units_Has_Concurrency_Token()
    {
        using var ctx = BuildContext();
        var et = ctx.Model.FindEntityType(typeof(Unit))!;

        var rowVersion = et.FindProperty(nameof(Unit.RowVersion))!;

        Assert.True(rowVersion.IsConcurrencyToken);
        Assert.Equal("xid", rowVersion.GetColumnType());
    }

    [Fact]
    public void UnitConversions_Has_Concurrency_Token()
    {
        using var ctx = BuildContext();
        var et = ctx.Model.FindEntityType(typeof(UnitConversion))!;

        var rowVersion = et.FindProperty(nameof(UnitConversion.RowVersion))!;

        Assert.True(rowVersion.IsConcurrencyToken);
        Assert.Equal("xid", rowVersion.GetColumnType());
    }

    [Fact]
    public void Units_Have_Check_Constraints()
    {
        using var ctx = BuildContext();
        var et = DesignTimeModel(ctx).FindEntityType(typeof(Unit))!;

        var checks = et.GetCheckConstraints().Select(c => c.Name).ToList();

        Assert.Contains("ck_units_dimension", checks);
        Assert.Contains("ck_units_to_base_factor", checks);
        Assert.Contains("ck_units_quantity_decimals", checks);
        Assert.Contains("ck_units_base_unit_requires_factor", checks);
    }

    [Fact]
    public void UnitConversions_Have_Check_Constraints()
    {
        using var ctx = BuildContext();
        var et = DesignTimeModel(ctx).FindEntityType(typeof(UnitConversion))!;

        var checks = et.GetCheckConstraints().Select(c => c.Name).ToList();

        Assert.Contains("ck_unit_conversions_factor", checks);
        Assert.Contains("ck_unit_conversions_different", checks);
        Assert.Contains("ck_unit_conversions_kind", checks);
    }

    [Fact]
    public void UnitConversions_Pair_Index_Is_Unique_And_NullsNotDistinct()
    {
        using var ctx = BuildContext();
        var et = DesignTimeModel(ctx).FindEntityType(typeof(UnitConversion))!;

        var index = et.GetIndexes()
            .Single(i => i.GetDatabaseName() == "ux_unit_conversions_pair");

        Assert.True(index.IsUnique);

        // Npgsql records NULLS NOT DISTINCT as a model annotation, not an IIndex member.
        Assert.Equal(false, index.FindAnnotation("Npgsql:NullsDistinct")?.Value);

        var columns = index.Properties.Select(p => p.Name).ToList();
        Assert.Equal(
            new List<string> { "TenantId", "FromUnitCode", "ToUnitCode", "MaterialId" },
            columns);
    }

    [Fact]
    public void Units_Code_Is_Unique_Per_Tenant()
    {
        using var ctx = BuildContext();
        var et = ctx.Model.FindEntityType(typeof(Unit))!;

        // The alternate key (tenant_id, code) carries the uniqueness and backs the base-unit FK.
        var alternateKey = et.GetKeys()
            .SingleOrDefault(k => k.Properties.Select(p => p.Name)
                .SequenceEqual(new List<string> { "TenantId", "Code" }));

        Assert.NotNull(alternateKey);
    }

    [Fact]
    public void Units_BaseUnit_ForeignKey_Points_At_Tenant_And_Code()
    {
        using var ctx = BuildContext();
        var et = ctx.Model.FindEntityType(typeof(Unit))!;

        var fk = et.GetForeignKeys()
            .Single(f => f.Properties.Any(p => p.Name == nameof(Unit.BaseUnitCode)));

        Assert.Equal("units", fk.PrincipalEntityType.GetTableName());
        Assert.Equal(
            new List<string> { "TenantId", "BaseUnitCode" },
            fk.Properties.Select(p => p.Name).ToList());
        Assert.Equal(DeleteBehavior.Restrict, fk.DeleteBehavior);
    }

    [Fact]
    public void UnitConversions_Reference_Units_For_Both_Codes()
    {
        using var ctx = BuildContext();
        var et = ctx.Model.FindEntityType(typeof(UnitConversion))!;

        var fks = et.GetForeignKeys()
            .Where(f => f.PrincipalEntityType.ClrType == typeof(Unit))
            .ToList();

        Assert.Equal(2, fks.Count);
        Assert.All(fks, fk =>
        {
            Assert.Equal("units", fk.PrincipalEntityType.GetTableName());
            Assert.Equal(DeleteBehavior.Restrict, fk.DeleteBehavior);
        });
    }

    [Fact]
    public void Units_Implements_TenantScoped_And_Concurrency_Contracts()
    {
        Assert.True(typeof(ITenantScopedEntity).IsAssignableFrom(typeof(Unit)));
        Assert.True(typeof(IAuditableEntity).IsAssignableFrom(typeof(Unit)));
        Assert.True(typeof(IConcurrencyVersioned).IsAssignableFrom(typeof(Unit)));
        Assert.True(typeof(ITenantScopedEntity).IsAssignableFrom(typeof(UnitConversion)));
        Assert.True(typeof(IConcurrencyVersioned).IsAssignableFrom(typeof(UnitConversion)));
    }
}
