using Construction.Kernel.Tenancy;
using Construction.Procurement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Metadata;
using Xunit;

namespace Construction.Procurement.Domain.Tests;

public sealed class ProcurementModelTests
{
    [Fact]
    public void ModelBuildsAndContainsTicket406And407Tables()
    {
        var options = new DbContextOptionsBuilder<ProcurementDbContext>()
            .UseNpgsql("Host=localhost;Database=construction_model;Username=app;Password=app")
            .Options;
        using var db = new ProcurementDbContext(options, new AsyncLocalTenantContext());

        var createScript = db.Database.GenerateCreateScript();

        Assert.Contains("rfqs", createScript);
        Assert.Contains("rfq_comparison_snapshots", createScript);
        Assert.Contains("quotes", createScript);
        Assert.Contains("purchase_orders", createScript);
        Assert.Contains("purchase_order_versions", createScript);
        Assert.Contains("purchase_order_delivery_slots", createScript);
        Assert.Contains("budget_lines", createScript);
    }

    [Fact]
    public void MigrationSnapshotMatchesTheCurrentModel()
    {
        var options = new DbContextOptionsBuilder<ProcurementDbContext>()
            .UseNpgsql("Host=localhost;Database=construction_model;Username=app;Password=app")
            .UseSnakeCaseNamingConvention()
            .Options;
        using var db = new ProcurementDbContext(options, new AsyncLocalTenantContext());
        var migrationsAssembly = db.GetService<IMigrationsAssembly>();
        var modelDiffer = db.GetService<IMigrationsModelDiffer>();
        var designTimeModel = db.GetService<IDesignTimeModel>().Model;
        var modelRuntimeInitializer = db.GetService<IModelRuntimeInitializer>();
        var snapshotModel = migrationsAssembly.ModelSnapshot?.Model;

        Assert.NotNull(snapshotModel);
        var finalizedSnapshot = modelRuntimeInitializer.Initialize(snapshotModel!);
        var differences = modelDiffer.GetDifferences(
            finalizedSnapshot.GetRelationalModel(),
            designTimeModel.GetRelationalModel());

        Assert.Empty(differences);
    }

    [Fact]
    public void NewMigrationEnablesTenantRlsForEveryNewTable()
    {
        var options = new DbContextOptionsBuilder<ProcurementDbContext>()
            .UseNpgsql("Host=localhost;Database=construction_model;Username=app;Password=app")
            .UseSnakeCaseNamingConvention()
            .Options;
        using var db = new ProcurementDbContext(options, new AsyncLocalTenantContext());
        var migrator = db.GetService<IMigrator>();

        var script = migrator.GenerateScript(
            "20261208120000_AddSupplierProfiles",
            "20261208193357_AddRfqAndPurchaseOrders");

        Assert.Contains("ENABLE ROW LEVEL SECURITY", script, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("budget_lines", script, StringComparison.Ordinal);
        Assert.Contains("purchase_orders", script, StringComparison.Ordinal);
        Assert.Contains("rfq_comparison_snapshots", script, StringComparison.Ordinal);
    }
}
