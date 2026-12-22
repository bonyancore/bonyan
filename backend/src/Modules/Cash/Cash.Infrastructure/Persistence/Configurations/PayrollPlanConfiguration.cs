using Construction.Cash.Core.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Cash.Infrastructure.Persistence.Configurations;

internal sealed class PayrollPlanConfiguration : IEntityTypeConfiguration<PayrollPlan>
{
    public void Configure(EntityTypeBuilder<PayrollPlan> builder)
    {
        builder.ToTable("payroll_plans", CashDbContext.Schema, t =>
        {
            t.HasCheckConstraint("ck_payroll_plans_category", "category IN ('direct_labor','site_staff','head_office','subcontract_labor','other')");
            t.HasCheckConstraint("ck_payroll_plans_status", "status IN ('planned','approved','paid','cancelled')");
            t.HasCheckConstraint("ck_payroll_plans_amount", "amount > 0");
            t.HasCheckConstraint("ck_payroll_plans_headcount", "headcount IS NULL OR headcount >= 0");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(x => x.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(x => x.ProjectId).HasColumnName("project_id").IsRequired(false);
        builder.Property(x => x.Category).HasColumnName("category").HasMaxLength(32).IsRequired();
        builder.Property(x => x.Label).HasColumnName("label").HasMaxLength(200).IsRequired();
        builder.Property(x => x.PayDate).HasColumnName("pay_date").HasColumnType("date").IsRequired();
        builder.Property(x => x.Amount).HasColumnName("amount").HasPrecision(18, 4).IsRequired();
        builder.Property(x => x.Currency).HasColumnName("currency").HasMaxLength(3).IsRequired();
        builder.Property(x => x.Headcount).HasColumnName("headcount").IsRequired(false);
        builder.Property(x => x.Status).HasColumnName("status").HasMaxLength(16).IsRequired();
        builder.Property(x => x.Notes).HasColumnName("notes").HasMaxLength(1000).IsRequired(false);
        builder.Property(x => x.CreatedBy).HasColumnName("created_by").IsRequired();
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp with time zone").IsRequired();
        builder.Property(x => x.UpdatedBy).HasColumnName("updated_by").IsRequired();
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamp with time zone").IsRequired();

        builder.HasIndex(x => new { x.TenantId, x.PayDate, x.Status })
            .HasDatabaseName("ix_payroll_plans_paydate_status");
    }
}
