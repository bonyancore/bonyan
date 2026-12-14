using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;
using Construction.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Construction.Reporting.Infrastructure.Persistence;

/// <summary>Read models only. Consumers write them with SQL in their own transaction.</summary>
public sealed class ReportingDbContext(DbContextOptions<ReportingDbContext> options, ITenantContext tenantContext)
    : ModuleDbContext(options, Schema, tenantContext)
{
    public const string Schema = "reporting";

    public DbSet<ProjectRow> Projects => Set<ProjectRow>();
    public DbSet<TradeRow> Trades => Set<TradeRow>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.Entity<ProjectRow>(b =>
        {
            b.ToTable("rm_project", Schema);
            b.HasKey(x => new { x.TenantId, x.ProjectId });
            b.Property(x => x.ActualPct).HasColumnType("numeric(9,6)");
        });
        modelBuilder.Entity<TradeRow>(b =>
        {
            b.ToTable("rm_trade_scorecard", Schema);
            b.HasKey(x => new { x.TenantId, x.ProjectId, x.WorkPackageId });
            b.Property(x => x.ActualPct).HasColumnType("numeric(9,6)");
        });
    }
}

public sealed class ProjectRow : ITenantScopedEntity
{
    public TenantId TenantId { get; set; }
    public Guid ProjectId { get; set; }
    public string? Code { get; set; }
    public string? NameAr { get; set; }
    public string? Status { get; set; }
    public string? Currency { get; set; }
    public decimal? ActualPct { get; set; }
    public DateTime AsOf { get; set; }
    public DateTime? BackfilledAt { get; set; }
}

public sealed class TradeRow : ITenantScopedEntity
{
    public TenantId TenantId { get; set; }
    public Guid ProjectId { get; set; }
    public Guid WorkPackageId { get; set; }
    public string? Code { get; set; }
    public string? NameAr { get; set; }
    public bool IsArchived { get; set; }
    public decimal? ActualPct { get; set; }
    public DateTime AsOf { get; set; }
}
