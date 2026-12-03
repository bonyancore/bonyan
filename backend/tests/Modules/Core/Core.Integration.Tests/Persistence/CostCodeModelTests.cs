using Construction.Core.Core.Domain.CostCodes;
using Construction.Core.Infrastructure.Persistence;
using Construction.Kernel.Persistence;
using Construction.Persistence.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Xunit;

namespace Construction.Core.Integration.Tests.Persistence;

/// <summary>
/// Verifies the COR-106 EF model (table, columns, checks, indexes, foreign keys,
/// concurrency token) without needing Docker.
/// </summary>
public sealed class CostCodeModelTests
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
    public void CostCodes_Table_Is_In_Core_Schema()
    {
        using var ctx = BuildContext();
        var et = ctx.Model.FindEntityType(typeof(CostCode))!;

        Assert.Equal("cost_codes", et.GetTableName());
        Assert.Equal("core", et.GetSchema());
    }

    [Fact]
    public void CostCodes_PrimaryKey_Is_Id()
    {
        using var ctx = BuildContext();
        var et = ctx.Model.FindEntityType(typeof(CostCode))!;

        Assert.Equal("id", et.FindPrimaryKey()!.Properties.Single().GetColumnName());
    }

    [Fact]
    public void CostCodes_Has_AlternateKey_On_TenantAndId()
    {
        using var ctx = BuildContext();
        var et = ctx.Model.FindEntityType(typeof(CostCode))!;

        var alternateKey = et.GetKeys()
            .SingleOrDefault(k => !k.IsPrimaryKey()
                && k.Properties.Select(p => p.GetColumnName()).SequenceEqual(["tenant_id", "id"]));

        Assert.NotNull(alternateKey);
    }

    [Fact]
    public void CostCodes_Required_Columns_Are_NotNullable()
    {
        using var ctx = BuildContext();
        var et = ctx.Model.FindEntityType(typeof(CostCode))!;

        foreach (var column in new[]
                 {
                     "tenant_id", "code", "level", "path", "name_ar", "name_en",
                     "is_postable", "is_active", "sort_order", "is_customized",
                     "created_at", "updated_at"
                 })
        {
            var property = et.GetProperties().Single(p => p.GetColumnName() == column);
            Assert.False(property.IsNullable, $"{column} should be NOT NULL");
        }
    }

    [Fact]
    public void CostCodes_Optional_Columns_Are_Nullable()
    {
        using var ctx = BuildContext();
        var et = ctx.Model.FindEntityType(typeof(CostCode))!;

        foreach (var column in new[]
                 {
                     "parent_id", "trade_id", "category", "default_unit_code",
                     "seed_key", "created_by", "updated_by"
                 })
        {
            var property = et.GetProperties().Single(p => p.GetColumnName() == column);
            Assert.True(property.IsNullable, $"{column} should be nullable");
        }
    }

    [Fact]
    public void CostCodes_RowVersion_Is_An_Xmin_ConcurrencyToken()
    {
        using var ctx = BuildContext();
        var et = ctx.Model.FindEntityType(typeof(CostCode))!;

        var rowVersion = et.GetProperties().Single(p => p.GetColumnName() == "xmin");

        Assert.True(rowVersion.IsConcurrencyToken);
        Assert.Equal("xid", rowVersion.GetColumnType());
    }

    [Fact]
    public void CostCodes_Has_Three_CheckConstraints()
    {
        using var ctx = BuildContext();
        var et = DesignTimeModel(ctx).FindEntityType(typeof(CostCode))!;

        var constraints = et.GetCheckConstraints()
            .Select(c => c.Name)
            .ToHashSet(StringComparer.Ordinal);

        Assert.Contains("ck_cost_codes_level", constraints);
        Assert.Contains("ck_cost_codes_category", constraints);
        Assert.Contains("ck_cost_codes_postable_needs_category", constraints);
    }

    [Fact]
    public void CostCodes_Level_CheckConstraint_BoundsTheHierarchy()
    {
        using var ctx = BuildContext();
        var et = DesignTimeModel(ctx).FindEntityType(typeof(CostCode))!;

        var check = et.GetCheckConstraints().Single(c => c.Name == "ck_cost_codes_level");

        Assert.Contains("BETWEEN 1 AND 6", check.Sql, StringComparison.Ordinal);
    }

    [Fact]
    public void CostCodes_Category_CheckConstraint_ListsEveryCategory()
    {
        using var ctx = BuildContext();
        var et = DesignTimeModel(ctx).FindEntityType(typeof(CostCode))!;

        var check = et.GetCheckConstraints().Single(c => c.Name == "ck_cost_codes_category");

        foreach (var category in CostCodeCategories.All)
        {
            Assert.Contains($"'{category}'", check.Sql, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void CostCodes_Has_UniqueIndex_On_TenantAndCode()
    {
        using var ctx = BuildContext();
        var et = ctx.Model.FindEntityType(typeof(CostCode))!;

        var index = et.GetIndexes()
            .Single(i => i.GetDatabaseName() == "ux_cost_codes_tenant_code");

        Assert.True(index.IsUnique);
        Assert.Equal(
            ["tenant_id", "code"],
            index.Properties.Select(p => p.GetColumnName()));
    }

    [Fact]
    public void CostCodes_Has_ParentSort_Index()
    {
        using var ctx = BuildContext();
        var et = ctx.Model.FindEntityType(typeof(CostCode))!;

        var index = et.GetIndexes()
            .Single(i => i.GetDatabaseName() == "ix_cost_codes_tenant_parent_sort");

        Assert.Equal(
            ["tenant_id", "parent_id", "sort_order"],
            index.Properties.Select(p => p.GetColumnName()));
    }

    [Fact]
    public void CostCodes_Has_TradeCategory_Index()
    {
        using var ctx = BuildContext();
        var et = ctx.Model.FindEntityType(typeof(CostCode))!;

        var index = et.GetIndexes()
            .Single(i => i.GetDatabaseName() == "ix_cost_codes_tenant_trade_category");

        Assert.Equal(
            ["tenant_id", "trade_id", "category"],
            index.Properties.Select(p => p.GetColumnName()));
    }

    [Fact]
    public void CostCodes_Path_Index_Uses_TextPatternOps()
    {
        using var ctx = BuildContext();
        var et = DesignTimeModel(ctx).FindEntityType(typeof(CostCode))!;

        var index = et.GetIndexes()
            .Single(i => i.GetDatabaseName() == "ix_cost_codes_tenant_path");

        var operators = index["Npgsql:IndexOperators"] as string[];

        Assert.NotNull(operators);
        Assert.Equal("text_pattern_ops", operators[1]);
    }

    [Fact]
    public void CostCodes_Has_SeedKey_Index()
    {
        using var ctx = BuildContext();
        var et = ctx.Model.FindEntityType(typeof(CostCode))!;

        var index = et.GetIndexes()
            .Single(i => i.GetDatabaseName() == "ix_cost_codes_seed_key");

        Assert.False(index.IsUnique);
        Assert.Equal("seed_key", index.Properties.Single().GetColumnName());
    }

    [Fact]
    public void CostCodes_SelfReferencing_ForeignKey_Is_Restrict()
    {
        using var ctx = BuildContext();
        var et = ctx.Model.FindEntityType(typeof(CostCode))!;

        var fk = et.GetForeignKeys()
            .Single(f => f.PrincipalEntityType.ClrType == typeof(CostCode));

        Assert.Equal(DeleteBehavior.Restrict, fk.DeleteBehavior);
        Assert.Equal(
            ["tenant_id", "parent_id"],
            fk.Properties.Select(p => p.GetColumnName()));
        Assert.Equal(
            ["tenant_id", "id"],
            fk.PrincipalKey.Properties.Select(p => p.GetColumnName()));
    }

    [Fact]
    public void CostCodes_DefaultUnit_ForeignKey_Targets_Units()
    {
        using var ctx = BuildContext();
        var et = ctx.Model.FindEntityType(typeof(CostCode))!;

        var fk = et.GetForeignKeys()
            .Single(f => f.PrincipalEntityType.GetTableName() == "units");

        Assert.Equal(DeleteBehavior.Restrict, fk.DeleteBehavior);
        Assert.Equal(
            ["tenant_id", "default_unit_code"],
            fk.Properties.Select(p => p.GetColumnName()));
        Assert.Equal(
            ["tenant_id", "code"],
            fk.PrincipalKey.Properties.Select(p => p.GetColumnName()));
    }
}
