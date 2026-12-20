using Construction.Cash.Core.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Cash.Infrastructure.Persistence.Configurations;

internal sealed class PlannedCashItemConfiguration : IEntityTypeConfiguration<PlannedCashItem>
{
    public void Configure(EntityTypeBuilder<PlannedCashItem> builder)
    {
        builder.ToTable("planned_items", CashDbContext.Schema, t =>
        {
            t.HasCheckConstraint("ck_planned_items_direction", "direction IN ('inflow','outflow')");
            t.HasCheckConstraint("ck_planned_items_category", "category IN ('overhead','loan','tax','deposit','equity','other')");
            t.HasCheckConstraint("ck_planned_items_confidence", "confidence IN ('committed','expected','assumed')");
            t.HasCheckConstraint("ck_planned_items_status", "status IN ('planned','realized','cancelled')");
            t.HasCheckConstraint("ck_planned_items_amount", "amount > 0");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(x => x.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(x => x.ProjectId).HasColumnName("project_id").IsRequired(false);
        builder.Property(x => x.Direction).HasColumnName("direction").HasMaxLength(16).IsRequired();
        builder.Property(x => x.Category).HasColumnName("category").HasMaxLength(32).IsRequired();
        builder.Property(x => x.Label).HasColumnName("label").HasMaxLength(200).IsRequired();
        builder.Property(x => x.ExpectedDate).HasColumnName("expected_date").HasColumnType("date").IsRequired();
        builder.Property(x => x.Amount).HasColumnName("amount").HasPrecision(18, 4).IsRequired();
        builder.Property(x => x.Currency).HasColumnName("currency").HasMaxLength(3).IsRequired();
        builder.Property(x => x.Confidence).HasColumnName("confidence").HasMaxLength(16).IsRequired();
        builder.Property(x => x.Status).HasColumnName("status").HasMaxLength(16).IsRequired();
        builder.Property(x => x.Notes).HasColumnName("notes").HasMaxLength(1000).IsRequired(false);
        builder.Property(x => x.CreatedBy).HasColumnName("created_by").IsRequired();
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp with time zone").IsRequired();
        builder.Property(x => x.UpdatedBy).HasColumnName("updated_by").IsRequired();
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamp with time zone").IsRequired();

        builder.HasIndex(x => new { x.TenantId, x.ExpectedDate, x.Status })
            .HasDatabaseName("ix_planned_items_date_status");
    }
}
