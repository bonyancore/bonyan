using Construction.Core.Core.Domain.Parties;
using Construction.Persistence.ValueConverters;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Core.Infrastructure.Persistence.Configurations;

internal sealed class PartyMergeJournalConfiguration : IEntityTypeConfiguration<PartyMergeJournal>
{
    public void Configure(EntityTypeBuilder<PartyMergeJournal> b)
    {
        b.ToTable("party_merge_journal", CoreDbContext.Schema);
        b.HasKey(x => x.MergeLogId);
        b.Property(x => x.MergeLogId).ValueGeneratedNever();
        b.Property(x => x.TenantId).HasConversion<TenantIdValueConverter>().IsRequired();
        b.Property(x => x.Snapshot).HasColumnType("jsonb").IsRequired();
        b.HasIndex(x => x.TenantId);
    }
}
