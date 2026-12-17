using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;
using Construction.Persistence;
using Construction.Reporting.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace Construction.Reporting.Infrastructure.Persistence;

/// <summary>Read models and exception handling state. Event projections write with SQL in their own transaction.</summary>
public sealed class ReportingDbContext(DbContextOptions<ReportingDbContext> options, ITenantContext tenantContext)
    : ModuleDbContext(options, Schema, tenantContext)
{
    public const string Schema = "reporting";

    public DbSet<ProjectRow> Projects => Set<ProjectRow>();
    public DbSet<TradeRow> Trades => Set<TradeRow>();
    public DbSet<ExceptionRuleRow> ExceptionRules => Set<ExceptionRuleRow>();
    public DbSet<ExceptionRuleOverrideRow> ExceptionRuleOverrides => Set<ExceptionRuleOverrideRow>();
    public DbSet<ReportingException> Exceptions => Set<ReportingException>();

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
        modelBuilder.Entity<ExceptionRuleRow>(b =>
        {
            b.ToTable("exception_rules", Schema);
            b.HasKey(x => new { x.TenantId, x.RuleCode });
            b.Property(x => x.Threshold1).HasColumnName("threshold_1").HasColumnType("numeric(18,4)");
            b.Property(x => x.Threshold2).HasColumnName("threshold_2").HasColumnType("numeric(18,4)");
        });
        modelBuilder.Entity<ExceptionRuleOverrideRow>(b =>
        {
            b.ToTable("exception_rule_overrides", Schema);
            b.HasKey(x => new { x.TenantId, x.ProjectId, x.RuleCode });
            b.Property(x => x.Threshold1).HasColumnName("threshold_1").HasColumnType("numeric(18,4)");
            b.Property(x => x.Threshold2).HasColumnName("threshold_2").HasColumnType("numeric(18,4)");
        });
        modelBuilder.Entity<ReportingException>(b =>
        {
            b.ToTable("rm_exceptions", Schema);
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.MeasureAmount).HasColumnType("numeric(18,4)");
            b.Property(x => x.RowVersion).IsConcurrencyToken();
        });
    }
}

public sealed class ExceptionRuleRow : ITenantScopedEntity
{
    public TenantId TenantId { get; set; }
    public string RuleCode { get; set; } = string.Empty;
    public bool IsEnabled { get; set; }
    public string Severity { get; set; } = ExceptionSeverities.Warning;
    public decimal Threshold1 { get; set; }
    public decimal? Threshold2 { get; set; }
    public Guid? UpdatedBy { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public sealed class ExceptionRuleOverrideRow : ITenantScopedEntity
{
    public TenantId TenantId { get; set; }
    public Guid ProjectId { get; set; }
    public string RuleCode { get; set; } = string.Empty;
    public bool? IsEnabled { get; set; }
    public decimal? Threshold1 { get; set; }
    public decimal? Threshold2 { get; set; }
    public string? Reason { get; set; }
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
