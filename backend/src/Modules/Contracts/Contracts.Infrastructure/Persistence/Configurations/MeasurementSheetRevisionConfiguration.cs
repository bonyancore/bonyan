using Construction.Contracts.Core.Domain;
using Construction.Contracts.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Contracts.Infrastructure.Persistence.Configurations;

internal sealed class MeasurementSheetRevisionConfiguration : IEntityTypeConfiguration<MeasurementSheetRevision>
{
    public void Configure(EntityTypeBuilder<MeasurementSheetRevision> builder)
    {
        builder.ToTable("measurement_sheet_revisions", ContractsDbContext.Schema);

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id).HasColumnName("id").IsRequired();
        builder.Property(x => x.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(x => x.SheetId).HasColumnName("sheet_id").IsRequired();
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

        builder.HasIndex(x => new { x.TenantId, x.SheetId, x.OccurredAt })
            .HasDatabaseName("ix_measurement_sheet_revisions_sheet_occurred");
    }
}