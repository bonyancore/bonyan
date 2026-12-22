using Construction.Contracts.Core.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Contracts.Infrastructure.Persistence.Configurations;

internal sealed class VariationOrderConfiguration : IEntityTypeConfiguration<VariationOrder>
{
    public void Configure(EntityTypeBuilder<VariationOrder> builder)
    {
        builder.ToTable("variation_orders", ContractsDbContext.Schema, t =>
        {
            t.HasCheckConstraint(
                "ck_variation_orders_type",
                "variation_type IN ('addition','omission','substitution')");
            t.HasCheckConstraint(
                "ck_variation_orders_status",
                "status IN ('draft','submitted','approved','rejected')");
            t.HasCheckConstraint(
                "ck_variation_orders_amount_sign",
                "(variation_type = 'addition' AND estimated_amount > 0) OR (variation_type = 'omission' AND estimated_amount < 0) OR (variation_type = 'substitution')");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id).HasColumnName("id").IsRequired();
        builder.Property(x => x.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(x => x.VariationNumber).HasColumnName("variation_number").HasMaxLength(64).IsRequired();
        builder.Property(x => x.ContractId).HasColumnName("contract_id").IsRequired();
        builder.Property(x => x.ProjectId).HasColumnName("project_id").IsRequired();
        builder.Property(x => x.Title).HasColumnName("title").HasMaxLength(250).IsRequired();
        builder.Property(x => x.Description).HasColumnName("description").HasMaxLength(2000).IsRequired(false);
        builder.Property(x => x.VariationType)
            .HasColumnName("variation_type")
            .HasMaxLength(24)
            .HasConversion(
                v => v.ToDbString(),
                s => VariationOrderEnumExtensions.ParseType(s))
            .IsRequired();
        builder.Property(x => x.Status)
            .HasColumnName("status")
            .HasMaxLength(24)
            .HasConversion(
                v => v.ToDbString(),
                s => VariationOrderEnumExtensions.ParseStatus(s))
            .IsRequired();
        builder.Property(x => x.EstimatedAmount).HasColumnName("estimated_amount").HasPrecision(18, 4).IsRequired();
        builder.Property(x => x.ApprovedAmount).HasColumnName("approved_amount").HasPrecision(18, 4).IsRequired(false);
        builder.Property(x => x.Currency).HasColumnName("currency").HasMaxLength(3).IsRequired();
        builder.Property(x => x.TimeImpactDays).HasColumnName("time_impact_days").IsRequired(false);
        builder.Property(x => x.BoqItemId).HasColumnName("boq_item_id").IsRequired(false);
        builder.Property(x => x.ReferenceDoc).HasColumnName("reference_doc").HasMaxLength(128).IsRequired(false);
        builder.Property(x => x.SubmittedBy).HasColumnName("submitted_by").IsRequired(false);
        builder.Property(x => x.SubmittedAt).HasColumnName("submitted_at").HasColumnType("timestamp with time zone").IsRequired(false);
        builder.Property(x => x.DecidedBy).HasColumnName("decided_by").IsRequired(false);
        builder.Property(x => x.DecidedAt).HasColumnName("decided_at").HasColumnType("timestamp with time zone").IsRequired(false);
        builder.Property(x => x.DecisionReason).HasColumnName("decision_reason").HasMaxLength(1000).IsRequired(false);
        builder.Property(x => x.RowVersion).IsRowVersion().HasColumnName("xmin").HasColumnType("xid").ValueGeneratedOnAddOrUpdate();
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp with time zone").IsRequired();
        builder.Property(x => x.CreatedBy).HasColumnName("created_by").IsRequired(false);
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamp with time zone").IsRequired();
        builder.Property(x => x.UpdatedBy).HasColumnName("updated_by").IsRequired(false);

        builder.HasOne<ClientContract>()
            .WithMany()
            .HasForeignKey(x => x.ContractId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<BoqItem>()
            .WithMany()
            .HasForeignKey(x => x.BoqItemId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.TenantId, x.VariationNumber })
            .IsUnique()
            .HasDatabaseName("uq_variation_orders_number");

        builder.HasIndex(x => new { x.TenantId, x.ContractId, x.Status })
            .HasDatabaseName("ix_variation_orders_contract_status");
    }
}
