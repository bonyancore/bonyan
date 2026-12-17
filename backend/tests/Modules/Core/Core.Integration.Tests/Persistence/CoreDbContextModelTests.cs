using Construction.Core;
using Construction.Core.Core.Domain.Projects;
using Construction.Core.Core.Domain.WorkPackages;
using Construction.Core.Infrastructure;
using Construction.Core.Infrastructure.Persistence;
using Construction.Kernel.Tenancy;
using Construction.Kernel.Users;
using Construction.Persistence.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Construction.Core.Integration.Tests.Persistence;

/// <summary>
/// Verifies the EF Core Npgsql model (tables, schema, snake_case columns, checks,
/// indexes, converters, filters, concurrency tokens) and DI wiring without Docker.
/// </summary>
public sealed class CoreDbContextModelTests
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
    public void Projects_Table_Is_In_Core_Schema()
    {
        using var ctx = BuildContext();
        var et = ctx.Model.FindEntityType(typeof(Project))!;
        Assert.Equal("projects", et.GetTableName());
        Assert.Equal("core", et.GetSchema());
    }

    [Fact]
    public void WorkPackages_Table_Is_In_Core_Schema()
    {
        using var ctx = BuildContext();
        var et = ctx.Model.FindEntityType(typeof(WorkPackage))!;
        Assert.Equal("work_packages", et.GetTableName());
        Assert.Equal("core", et.GetSchema());
    }

    [Fact]
    public void Projects_Columns_Use_SnakeCase()
    {
        using var ctx = BuildContext();
        var et = ctx.Model.FindEntityType(typeof(Project))!;
        var table = StoreObjectIdentifier.Table("projects", "core");

        var columnNames = et.GetProperties()
            .Select(p => p.GetColumnName(table))
            .ToHashSet(StringComparer.Ordinal);

        Assert.Contains("id", columnNames);
        Assert.Contains("tenant_id", columnNames);
        Assert.Contains("code", columnNames);
        Assert.Contains("name_ar", columnNames);
        Assert.Contains("name_en", columnNames);
        Assert.Contains("project_type", columnNames);
        Assert.Contains("status", columnNames);
        Assert.Contains("contract_currency", columnNames);
        Assert.Contains("client_party_id", columnNames);
        Assert.Contains("planned_start_date", columnNames);
        Assert.Contains("planned_end_date", columnNames);
        Assert.Contains("actual_start_date", columnNames);
        Assert.Contains("origin_type", columnNames);
        Assert.Contains("origin_id", columnNames);
        Assert.Contains("hold_reason", columnNames);
        Assert.Contains("activated_at", columnNames);
        Assert.Contains("actual_end_date", columnNames);
        Assert.Contains("closed_at", columnNames);
        Assert.Contains("close_reason", columnNames);
        foreach (var column in new[]
                 {
                     "consultant_party_id", "contract_type", "contract_value_amount", "contract_value_includes_vat",
                     "vat_tax_code_id", "address", "city", "governorate", "country_code", "latitude", "longitude",
                     "site_timezone", "gross_floor_area_m2", "trade_template_id", "site_roles_see_costs",
                     "current_setup_step", "go_live_override_reason", "go_live_override_by",
                 })
        {
            Assert.Contains(column, columnNames);
        }
        Assert.Contains("xmin", columnNames);
        Assert.Contains("created_at", columnNames);
        Assert.Contains("created_by", columnNames);
        Assert.Contains("updated_at", columnNames);
        Assert.Contains("updated_by", columnNames);
    }

    [Fact]
    public void WorkPackages_Columns_Use_SnakeCase()
    {
        using var ctx = BuildContext();
        var et = ctx.Model.FindEntityType(typeof(WorkPackage))!;
        var table = StoreObjectIdentifier.Table("work_packages", "core");

        var columnNames = et.GetProperties()
            .Select(p => p.GetColumnName(table))
            .ToHashSet(StringComparer.Ordinal);

        Assert.Contains("id", columnNames);
        Assert.Contains("tenant_id", columnNames);
        Assert.Contains("project_id", columnNames);
        Assert.Contains("trade_id", columnNames);
        Assert.Contains("zone_id", columnNames);
        Assert.Contains("parent_id", columnNames);
        Assert.Contains("code", columnNames);
        Assert.Contains("name_ar", columnNames);
        Assert.Contains("name_en", columnNames);
        Assert.Contains("progress_method", columnNames);
        Assert.Contains("default_unit_code", columnNames);
        Assert.Contains("is_time_related", columnNames);
        Assert.Contains("responsible_user_id", columnNames);
        Assert.Contains("status", columnNames);
        Assert.Contains("xmin", columnNames);
        Assert.Contains("created_at", columnNames);
        Assert.Contains("created_by", columnNames);
        Assert.Contains("updated_at", columnNames);
        Assert.Contains("updated_by", columnNames);
    }

    [Fact]
    public void Projects_Has_Expected_Check_Constraints()
    {
        using var ctx = BuildContext();
        var model = ctx.GetService<IDesignTimeModel>().Model;
        var et = model.FindEntityType(typeof(Project))!;
        var names = et.GetCheckConstraints()
            .Select(c => c.Name)
            .ToHashSet(StringComparer.Ordinal);

        Assert.Contains("ck_projects_status", names);
        Assert.Contains("ck_projects_project_type", names);
        Assert.Contains("ck_projects_origin_type", names);
        Assert.Contains("ck_projects_planned_dates", names);
        Assert.Contains("ck_projects_contract_value", names);
        Assert.Contains("ck_projects_origin_id", names);
        Assert.Contains("ck_projects_contract_type", names);
        Assert.Contains("ck_projects_current_setup_step", names);
    }

    [Fact]
    public void WorkPackages_Has_Expected_Check_Constraints()
    {
        using var ctx = BuildContext();
        var model = ctx.GetService<IDesignTimeModel>().Model;
        var et = model.FindEntityType(typeof(WorkPackage))!;
        var names = et.GetCheckConstraints()
            .Select(c => c.Name)
            .ToHashSet(StringComparer.Ordinal);

        Assert.Contains("ck_work_packages_status", names);
        Assert.Contains("ck_work_packages_progress_method", names);
    }

    [Fact]
    public void Projects_Has_All_Expected_Indexes()
    {
        using var ctx = BuildContext();
        var model = ctx.GetService<IDesignTimeModel>().Model;
        var et = model.FindEntityType(typeof(Project))!;
        var indexes = et.GetIndexes().ToList();

        Assert.Contains(indexes, i =>
            i.IsUnique && i.Properties.Select(p => p.Name).SequenceEqual(["TenantId", "Id"]));

        Assert.Contains(indexes, i =>
            i.IsUnique && i.Properties.Select(p => p.Name).SequenceEqual(["TenantId", "Code"]));

        Assert.Contains(indexes, i =>
            i.IsUnique
            && i.Properties.Select(p => p.Name).SequenceEqual(["TenantId", "OriginType", "OriginId"])
            && i.GetFilter() == "origin_type <> 'manual'");

        Assert.Contains(indexes, i =>
            !i.IsUnique && i.Properties.Select(p => p.Name).SequenceEqual(["TenantId", "Status", "PlannedEndDate"]));

        Assert.Contains(indexes, i =>
            !i.IsUnique && i.Properties.Select(p => p.Name).SequenceEqual(["TenantId", "ClientPartyId"]));

        Assert.Contains(indexes, i =>
            !i.IsUnique
            && i.Properties.Select(p => p.Name).SequenceEqual(["TenantId", "CreatedAt", "Id"])
            && i.IsDescending is { Count: 0 } or [false, true, true]);
    }

    [Fact]
    public void WorkPackages_Has_All_Expected_Indexes()
    {
        using var ctx = BuildContext();
        var model = ctx.GetService<IDesignTimeModel>().Model;
        var et = model.FindEntityType(typeof(WorkPackage))!;
        var indexes = et.GetIndexes().ToList();

        Assert.Contains(indexes, i =>
            i.IsUnique && i.Properties.Select(p => p.Name).SequenceEqual(["TenantId", "Id"]));

        Assert.Contains(indexes, i =>
            i.IsUnique && i.Properties.Select(p => p.Name).SequenceEqual(["TenantId", "ProjectId", "Code"]));

        var slotIndex = indexes.FirstOrDefault(i =>
            i.IsUnique && i.Properties.Select(p => p.Name).SequenceEqual(["TenantId", "ProjectId", "TradeId", "ZoneId"]));
        Assert.NotNull(slotIndex);
        Assert.Equal("parent_id IS NULL AND status <> 'archived'", slotIndex.GetFilter());
        Assert.Equal(false, slotIndex.FindAnnotation("Npgsql:NullsDistinct")?.Value);

        Assert.Contains(indexes, i =>
            !i.IsUnique && i.Properties.Select(p => p.Name).SequenceEqual(["TenantId", "ProjectId", "Status"]));

        Assert.Contains(indexes, i =>
            !i.IsUnique && i.Properties.Select(p => p.Name).SequenceEqual(["TenantId", "ProjectId", "TradeId"]));

        Assert.Contains(indexes, i =>
            !i.IsUnique && i.Properties.Select(p => p.Name).SequenceEqual(["TenantId", "ResponsibleUserId"]));

        Assert.Contains(indexes, i =>
            !i.IsUnique && i.Properties.Select(p => p.Name).SequenceEqual(["ParentId"]));
    }

    [Fact]
    public void WorkPackages_Has_Composite_ForeignKey_To_Projects()
    {
        using var ctx = BuildContext();
        var et = ctx.Model.FindEntityType(typeof(WorkPackage))!;

        var fk = et.GetForeignKeys().FirstOrDefault(f =>
            f.PrincipalEntityType.ClrType == typeof(Project)
            && f.Properties.Select(p => p.Name).SequenceEqual(["TenantId", "ProjectId"])
            && f.PrincipalKey.Properties.Select(p => p.Name).SequenceEqual(["TenantId", "Id"]));

        Assert.NotNull(fk);
        Assert.Equal(DeleteBehavior.Restrict, fk.DeleteBehavior);
    }

    [Fact]
    public void Projects_And_WorkPackages_Have_Tenant_Query_Filters()
    {
        using var ctx = BuildContext();

        var projectEt = ctx.Model.FindEntityType(typeof(Project))!;
        var wpEt = ctx.Model.FindEntityType(typeof(WorkPackage))!;

        Assert.NotEmpty(projectEt.GetDeclaredQueryFilters());
        Assert.NotEmpty(wpEt.GetDeclaredQueryFilters());
    }

    [Fact]
    public void Projects_And_WorkPackages_Use_Xmin_RowVersion_ConcurrencyToken()
    {
        using var ctx = BuildContext();

        foreach (var clrType in new[] { typeof(Project), typeof(WorkPackage) })
        {
            var et = ctx.Model.FindEntityType(clrType)!;
            var prop = et.FindProperty(nameof(Project.RowVersion))!;
            Assert.True(prop.IsConcurrencyToken);
            Assert.Equal("xmin", prop.GetColumnName());
        }
    }

    [Fact]
    public void Enum_ValueConverters_Map_To_SnakeCase_DbValues()
    {
        using var ctx = BuildContext();

        var projectEt = ctx.Model.FindEntityType(typeof(Project))!;
        var statusConverter = projectEt.FindProperty(nameof(Project.Status))!.GetValueConverter();
        Assert.NotNull(statusConverter);
        Assert.Equal("on_hold", statusConverter.ConvertToProvider(ProjectStatus.OnHold));
        Assert.Equal(ProjectStatus.OnHold, statusConverter.ConvertFromProvider("on_hold"));

        var typeConverter = projectEt.FindProperty(nameof(Project.ProjectType))!.GetValueConverter();
        Assert.NotNull(typeConverter);
        Assert.Equal("fit_out", typeConverter.ConvertToProvider(ProjectType.FitOut));

        var originConverter = projectEt.FindProperty(nameof(Project.OriginType))!.GetValueConverter();
        Assert.NotNull(originConverter);
        Assert.Equal("tender", originConverter.ConvertToProvider(ProjectOriginType.Tender));

        var wpEt = ctx.Model.FindEntityType(typeof(WorkPackage))!;
        var wpStatusConverter = wpEt.FindProperty(nameof(WorkPackage.Status))!.GetValueConverter();
        Assert.NotNull(wpStatusConverter);
        Assert.Equal("on_hold", wpStatusConverter.ConvertToProvider(WorkPackageStatus.OnHold));

        var pmConverter = wpEt.FindProperty(nameof(WorkPackage.ProgressMethod))!.GetValueConverter();
        Assert.NotNull(pmConverter);
        Assert.Equal("quantity", pmConverter.ConvertToProvider(ProgressMethod.Quantity));
    }

    [Fact]
    public void AddCoreInfrastructure_Resolves_CoreDbContext_From_DI()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = "Host=localhost;Database=dummy;Username=dummy;Password=dummy"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddScoped<ITenantContext, SettableTenantContext>();
        services.AddScoped<IUserContext, NullUserContext>();
        services.AddCoreInfrastructure(config);

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();

        Assert.NotNull(db);
        Assert.Equal("core", db.Model.GetDefaultSchema());
    }

    [Fact]
    public void CoreModule_Declares_CoreDbContext_Migration()
    {
        var module = new CoreModule();
        Assert.Equal("core", module.Code);
        var migration = Assert.Single(module.Migrations);
        Assert.Equal(CoreDbContext.Schema, migration.Schema);
        Assert.Equal(typeof(CoreDbContext), migration.DbContextType);
    }

    private sealed class NullUserContext : IUserContext
    {
        public bool IsAuthenticated => false;
        public Guid? UserId => null;
    }
}
