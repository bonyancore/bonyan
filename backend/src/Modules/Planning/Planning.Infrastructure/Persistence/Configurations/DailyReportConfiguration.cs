using Construction.Planning.Core.Domain.DailyReports;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Planning.Infrastructure.Persistence.Configurations;

internal sealed class DailyReportConfiguration : IEntityTypeConfiguration<DailyReport>
{
    public void Configure(EntityTypeBuilder<DailyReport> b)
    {
        b.ToTable("daily_reports", PlanningDbContext.Schema, table =>
        {
            table.HasCheckConstraint("ck_daily_report_manpower", "manpower_total >= 0");
            table.HasCheckConstraint("ck_daily_report_status", "status IN ('draft','submitted','reviewed','returned')");
        });
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.ReportNo).HasMaxLength(64).IsRequired();
        b.Property(x => x.Weather).HasMaxLength(16);
        b.Property(x => x.Status).HasMaxLength(16).IsRequired();
        b.Property(x => x.SummaryNote).HasMaxLength(4000);
        b.Property(x => x.ReviewNote).HasMaxLength(4000);
        b.Property(x => x.CreatedAt).HasColumnType("timestamp with time zone").IsRequired();
        b.Property(x => x.UpdatedAt).HasColumnType("timestamp with time zone").IsRequired();
        b.HasIndex(x => new { x.TenantId, x.ProjectId, x.ReportDate }).IsUnique()
            .HasDatabaseName("ux_daily_report_tenant_project_date");
        b.HasIndex(x => new { x.TenantId, x.ReportNo }).IsUnique()
            .HasDatabaseName("ux_daily_report_tenant_number");
    }
}
