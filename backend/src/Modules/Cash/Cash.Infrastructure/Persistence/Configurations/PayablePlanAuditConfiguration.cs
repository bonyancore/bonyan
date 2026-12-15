using Construction.Cash.Core.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Cash.Infrastructure.Persistence.Configurations;

internal sealed class PayablePlanAuditConfiguration : IEntityTypeConfiguration<PayablePlanAudit>
{
    public void Configure(EntityTypeBuilder<PayablePlanAudit> builder)
    {
        builder.ToTable("payable_plan_audit", CashDbContext.Schema);
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id).HasColumnName("id").IsRequired();
        builder.Property(x => x.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(x => x.ProjectId).HasColumnName("project_id").IsRequired();
        builder.Property(x => x.PayableId).HasColumnName("payable_id").IsRequired();
        builder.Property(x => x.Action).HasColumnName("action").IsRequired().HasMaxLength(30);
        builder.Property(x => x.Priority).HasColumnName("priority").IsRequired(false);
        builder.Property(x => x.ProposedPayDate).HasColumnName("proposed_pay_date").IsRequired(false);
        builder.Property(x => x.PlannedPayDate).HasColumnName("planned_pay_date").IsRequired(false);
        builder.Property(x => x.Reason).HasColumnName("reason").IsRequired(false).HasMaxLength(2000);
        builder.Property(x => x.ActorId).HasColumnName("actor_id").IsRequired();
        builder.Property(x => x.OccurredAt).HasColumnName("occurred_at").IsRequired();

        builder.HasIndex(x => new { x.TenantId, x.PayableId, x.OccurredAt })
            .HasDatabaseName("ix_payable_plan_audit_tenant_payable_time");
    }
}
