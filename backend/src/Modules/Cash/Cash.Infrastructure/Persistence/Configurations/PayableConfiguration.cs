using Construction.Cash.Core.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Cash.Infrastructure.Persistence.Configurations;

internal sealed class PayableConfiguration : IEntityTypeConfiguration<Payable>
{
    public void Configure(EntityTypeBuilder<Payable> builder)
    {
        builder.ToTable("payables", CashDbContext.Schema);
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id).HasColumnName("id").IsRequired();
        builder.Property(x => x.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(x => x.ProjectId).HasColumnName("project_id").IsRequired();
        builder.Property(x => x.SourceType).HasColumnName("source_type").IsRequired().HasMaxLength(100);
        builder.Property(x => x.SourceId).HasColumnName("source_id").IsRequired();
        builder.Property(x => x.SourceVersion).HasColumnName("source_version").IsRequired();
        builder.Property(x => x.DueDate).HasColumnName("due_date").IsRequired();
        builder.Property(x => x.AmountBase).HasColumnName("amount_base").HasColumnType("numeric(18,4)").IsRequired();
        builder.Property(x => x.Currency).HasColumnName("currency").IsRequired().HasMaxLength(10);
        builder.Property(x => x.Priority).HasColumnName("priority").IsRequired();
        builder.Property(x => x.PaymentTerms).HasColumnName("payment_terms").IsRequired(false).HasMaxLength(200);
        builder.Property(x => x.Status).HasColumnName("status").IsRequired().HasMaxLength(30).HasDefaultValue("matched");
        builder.Property(x => x.PreviousStatus).HasColumnName("previous_status").IsRequired(false).HasMaxLength(30);
        builder.Property(x => x.DisputedReason).HasColumnName("disputed_reason").IsRequired(false).HasMaxLength(2000);
        builder.Property(x => x.PlannedPayDate).HasColumnName("planned_pay_date").IsRequired(false);
        builder.Property(x => x.ProposedPayDate).HasColumnName("proposed_pay_date").IsRequired(false);
        builder.Property(x => x.ProposedPayReason).HasColumnName("proposed_pay_reason").IsRequired(false).HasMaxLength(2000);
        builder.Property(x => x.PlannedPayReason).HasColumnName("planned_pay_reason").IsRequired(false).HasMaxLength(2000);
        builder.Property(x => x.Paid).HasColumnName("paid").IsRequired();
        builder.Property(x => x.PaidDate).HasColumnName("paid_date").IsRequired(false);
        builder.Property(x => x.PaidAmountBase).HasColumnName("paid_amount_base").HasColumnType("numeric(18,4)").IsRequired(false);
        builder.Property(x => x.Notes).HasColumnName("notes").IsRequired(false).HasMaxLength(2000);
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();
        builder.Property(x => x.CreatedBy).HasColumnName("created_by").IsRequired();
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at").IsRequired();
        builder.Property(x => x.UpdatedBy).HasColumnName("updated_by").IsRequired();
        builder.Property(x => x.RowVersion).HasColumnName("row_version").IsRequired().IsConcurrencyToken();

        builder.HasIndex(x => new { x.TenantId, x.SourceId, x.SourceType }).IsUnique()
            .HasDatabaseName("uq_payables_tenant_source");
        builder.HasIndex(x => new { x.TenantId, x.ProjectId, x.DueDate })
            .HasDatabaseName("ix_payables_tenant_project_due");
    }
}
