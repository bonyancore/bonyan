using Construction.Core.Core.Domain.Parties;
using Construction.Persistence.ValueConverters;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Core.Infrastructure.Persistence.Configurations;

internal sealed class PartyDuplicateCandidateConfiguration : IEntityTypeConfiguration<PartyDuplicateCandidate>
{
    public void Configure(EntityTypeBuilder<PartyDuplicateCandidate> b)
    {
        b.ToTable("party_duplicate_candidates", CoreDbContext.Schema, t =>
        {
            t.HasCheckConstraint("ck_party_duplicate_candidates_score", "score >= 0 AND score <= 100");
            t.HasCheckConstraint("ck_party_duplicate_candidates_pair", "primary_party_id <> candidate_party_id");
            t.HasCheckConstraint("ck_party_duplicate_candidates_status", "status IN ('open','confirmed','dismissed')");
        });

        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.TenantId).HasConversion<TenantIdValueConverter>().IsRequired();
        b.Property(x => x.Score).HasPrecision(5, 2).IsRequired();
        b.Property(x => x.ReasonCodes).IsRequired();
        b.Property(x => x.Status).HasConversion(v => v.ToDbValue(), v => PartyEnumExtensions.Parse<PartyDuplicateStatus>(v)).IsRequired();
        b.Property(x => x.CreatedAt).IsRequired();

        b.HasIndex(x => new { x.TenantId, x.PrimaryPartyId, x.CandidatePartyId }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.Status });
    }
}

internal sealed class PartyMergeLogConfiguration : IEntityTypeConfiguration<PartyMergeLog>
{
    public void Configure(EntityTypeBuilder<PartyMergeLog> b)
    {
        b.ToTable("party_merge_log", CoreDbContext.Schema, t =>
        {
            t.HasCheckConstraint("ck_party_merge_log_distinct", "source_party_id <> target_party_id");
            t.HasCheckConstraint("ck_party_merge_log_reassigned", "reassigned_project_count >= 0");
            t.HasCheckConstraint("ck_party_merge_log_reassigned_accounts", "reassigned_bank_account_count >= 0");
            t.HasCheckConstraint("ck_party_merge_log_dismissed", "dismissed_duplicate_candidate_count >= 0");
        });

        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.TenantId).HasConversion<TenantIdValueConverter>().IsRequired();
        b.Property(x => x.SourcePartyNo).IsRequired();
        b.Property(x => x.TargetPartyNo).IsRequired();
        b.Property(x => x.Reason).IsRequired();
        b.Property(x => x.MergedAt).IsRequired();

        b.HasIndex(x => new { x.TenantId, x.SourcePartyId });
        b.HasIndex(x => new { x.TenantId, x.TargetPartyId });
    }
}
