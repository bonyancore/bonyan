using Construction.Cost.Contracts.Ledger;
using Construction.Cost.Core.Domain.Ledger;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Cost.Infrastructure.Persistence.Configurations;

/// <summary>
/// Where the <c>suspend</c> late-posting policy parks a posting (spec 08 §5.4): nothing enters a closed
/// period and nothing is dropped, and the row carries the producer identity so it can be posted again
/// after a reopen.
/// </summary>
internal sealed class PostingSuspenseConfiguration : IEntityTypeConfiguration<PostingSuspense>
{
    public void Configure(EntityTypeBuilder<PostingSuspense> b)
    {
        b.ToTable("posting_suspense", CostDbContext.Schema);

        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();

        b.Property(x => x.TenantId).IsRequired();
        b.Property(x => x.ProjectId).IsRequired();
        b.Property(x => x.PeriodId);

        b.Property(x => x.Measure)
            .HasConversion(
                measure => measure.ToWireName(),
                value => CostMeasureNames.Parse(value))
            .HasMaxLength(20)
            .IsRequired();

        b.Property(x => x.Kind)
            .HasColumnName("entry_kind")
            .HasConversion(
                kind => kind.ToWireName(),
                value => EntryKindNames.Parse(value))
            .HasMaxLength(40)
            .IsRequired();

        b.Property(x => x.Amount).HasColumnType("numeric(18,4)").IsRequired();
        b.Property(x => x.Currency).HasMaxLength(3).IsRequired();
        b.Property(x => x.FxRate).HasColumnType("numeric(18,8)");
        b.Property(x => x.VatAmountBase).HasColumnType("numeric(18,4)").HasDefaultValue(0m).IsRequired();
        b.Property(x => x.PostingDate).HasColumnType("date").IsRequired();

        b.Property(x => x.SourceType).HasMaxLength(60).IsRequired();
        b.Property(x => x.SourceId).IsRequired();
        b.Property(x => x.SourceLineId);
        b.Property(x => x.SourceVersion).IsRequired();
        b.Property(x => x.PostingKey).HasMaxLength(200).IsRequired();
        b.Property(x => x.Reason).HasMaxLength(500);
        b.Property(x => x.CreatedAt).HasColumnType("timestamp with time zone").IsRequired();

        // A suspended posting is parked once per producer identity.
        b.HasIndex(x => new { x.TenantId, x.PostingKey })
            .IsUnique()
            .HasDatabaseName("ux_posting_suspense_tenant_posting_key");

        b.HasIndex(x => new { x.TenantId, x.ProjectId, x.PostingDate })
            .HasDatabaseName("ix_posting_suspense_tenant_project_date");
    }
}
