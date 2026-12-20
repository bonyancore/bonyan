using Construction.Contracts.Core.Domain;
using Construction.Contracts.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Contracts.Infrastructure.Persistence.Configurations;

internal sealed class PaymentApplicationHistoryConfiguration : IEntityTypeConfiguration<PaymentApplicationHistory>
{
    public void Configure(EntityTypeBuilder<PaymentApplicationHistory> builder)
    {
        builder.ToTable("payment_application_history", ContractsDbContext.Schema);

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id).HasColumnName("id").IsRequired();
        builder.Property(x => x.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(x => x.ApplicationId).HasColumnName("application_id").IsRequired();
        builder.Property(x => x.Action).HasColumnName("action").HasMaxLength(64).IsRequired();
        builder.Property(x => x.ActorId).HasColumnName("actor_id").IsRequired(false);
        builder.Property(x => x.OccurredAt).HasColumnName("occurred_at").HasColumnType("timestamp with time zone").IsRequired();
        builder.Property(x => x.PreviousStatus).HasColumnName("previous_status").HasMaxLength(32).IsRequired(false);
        builder.Property(x => x.NewStatus).HasColumnName("new_status").HasMaxLength(32).IsRequired(false);
        builder.Property(x => x.Details).HasColumnName("details").HasColumnType("text").IsRequired(false);
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp with time zone").IsRequired();
        builder.Property(x => x.CreatedBy).HasColumnName("created_by").IsRequired(false);
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamp with time zone").IsRequired();
        builder.Property(x => x.UpdatedBy).HasColumnName("updated_by").IsRequired(false);

        builder.HasIndex(x => new { x.TenantId, x.ApplicationId, x.OccurredAt })
            .HasDatabaseName("ix_payment_application_history_app_occurred");
    }
}