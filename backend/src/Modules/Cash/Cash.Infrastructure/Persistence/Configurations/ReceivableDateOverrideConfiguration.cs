using Construction.Cash.Core.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Cash.Infrastructure.Persistence.Configurations;

internal sealed class ReceivableDateOverrideConfiguration : IEntityTypeConfiguration<ReceivableDateOverride>
{
    public void Configure(EntityTypeBuilder<ReceivableDateOverride> builder)
    {
        builder.ToTable("receivable_date_overrides", CashDbContext.Schema);
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(x => x.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(x => x.ProjectId).HasColumnName("project_id").IsRequired();
        builder.Property(x => x.ReceivableId).HasColumnName("receivable_id").IsRequired();
        builder.Property(x => x.OldExpectedDate).HasColumnName("old_expected_date").HasColumnType("date").IsRequired();
        builder.Property(x => x.NewExpectedDate).HasColumnName("new_expected_date").HasColumnType("date").IsRequired();
        builder.Property(x => x.Reason).HasColumnName("reason").HasMaxLength(2000).IsRequired();
        builder.Property(x => x.ActorId).HasColumnName("actor_id").IsRequired();
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp with time zone").IsRequired();

        builder.HasIndex(x => new { x.TenantId, x.ReceivableId, x.CreatedAt })
            .HasDatabaseName("ix_receivable_date_overrides_tenant_receivable_time");
    }
}
