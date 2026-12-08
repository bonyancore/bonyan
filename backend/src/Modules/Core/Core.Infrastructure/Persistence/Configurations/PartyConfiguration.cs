using Construction.Core.Core.Domain.Parties;
using Construction.Persistence.ValueConverters;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Core.Infrastructure.Persistence.Configurations;

internal sealed class PartyConfiguration : IEntityTypeConfiguration<Party>
{
    public void Configure(EntityTypeBuilder<Party> b)
    {
        b.ToTable("parties", CoreDbContext.Schema, t =>
        {
            t.HasCheckConstraint("ck_parties_status", "status IN ('pending_review','active','blocked','inactive','merged')");
            t.HasCheckConstraint("ck_parties_payment_terms", "payment_terms_days IS NULL OR payment_terms_days >= 0");
            t.HasCheckConstraint("ck_parties_block_scope_state", "(status = 'blocked') = (block_scope IS NOT NULL)");
            t.HasCheckConstraint("ck_parties_merged_target", "NOT (status = 'merged' AND merged_into_id IS NULL)");
            t.HasCheckConstraint("ck_parties_name", "(name_ar IS NOT NULL OR name_en IS NOT NULL)");
            t.HasCheckConstraint("ck_parties_kind", "party_kind IN ('company','individual_business')");
            t.HasCheckConstraint("ck_parties_block_scope", "block_scope IS NULL OR block_scope IN ('new_orders','all')");
            t.HasCheckConstraint("ck_parties_block_reason", "block_reason_code IS NULL OR block_reason_code IN ('poor_performance','legal','fraud_suspected','documents_expired','client_request','other')");
        });

        b.HasKey(x => x.Id);
        b.Property(x => x.Source).HasDefaultValue("ui").IsRequired();
        b.Property(x => x.ImportBatchId);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.TenantId).HasConversion<TenantIdValueConverter>().IsRequired();
        b.Property(x => x.PartyNo).IsRequired();
        b.Property(x => x.NormalizedName).IsRequired();
        b.Property(x => x.CountryCode).IsRequired();
        b.Property(x => x.PartyKind)
            .HasConversion(v => v.ToDbValue(), v => PartyEnumExtensions.ParsePartyKind(v)).IsRequired();
        b.Property(x => x.Status)
            .HasConversion(v => v.ToDbValue(), v => PartyEnumExtensions.ParsePartyStatus(v)).IsRequired();
        b.Property(x => x.BlockScopeValue).HasColumnName("block_scope")
            .HasConversion(v => v.HasValue ? v.Value.ToDbValue() : null,
                           v => v == null ? (BlockScope?)null : PartyEnumExtensions.ParseBlockScope(v));
        b.Property(x => x.BlockReasonCodeValue).HasColumnName("block_reason_code")
            .HasConversion(v => v.HasValue ? v.Value.ToDbValue() : null,
                           v => v == null ? (BlockReasonCode?)null : PartyEnumExtensions.ParseBlockReasonCode(v));
        b.Property(x => x.CreditLimitAmount).HasPrecision(18, 4);
        b.Property(x => x.RatingScore).HasPrecision(5, 2);
        b.Property(x => x.CreatedAt).IsRequired();
        b.Property(x => x.UpdatedAt).IsRequired();

        b.HasAlternateKey(x => new { x.TenantId, x.Id });
        b.HasIndex(x => new { x.TenantId, x.PartyNo }).IsUnique().HasDatabaseName("ux_parties_tenant_party_no");
        b.HasIndex(x => new { x.TenantId, x.Status });
        b.HasIndex(x => new { x.TenantId, x.NormalizedName });
        b.HasOne<Party>().WithMany().HasForeignKey(x => x.MergedIntoId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class PartyRoleConfiguration : IEntityTypeConfiguration<PartyRole>
{
    public void Configure(EntityTypeBuilder<PartyRole> b)
    {
        b.ToTable("party_roles", CoreDbContext.Schema, t =>
        {
            t.HasCheckConstraint("ck_party_roles_role", "role IN ('supplier','subcontractor','client','bank','consultant')");
            t.HasCheckConstraint("ck_party_roles_qualification", "qualification_status IN ('not_required','pending','approved','conditional','expired')");
        });
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.TenantId).HasConversion<TenantIdValueConverter>().IsRequired();
        b.Property(x => x.Role)
            .HasConversion(v => v.ToDbValue(), v => PartyEnumExtensions.ParsePartyRole(v)).IsRequired();
        b.Property(x => x.QualificationStatus)
            .HasConversion(v => v.ToDbValue(), v => PartyEnumExtensions.ParseQualificationStatus(v)).IsRequired();
        b.Property(x => x.QualifiedUntil).HasColumnType("date");

        b.HasIndex(x => new { x.TenantId, x.PartyId, x.Role }).IsUnique().HasDatabaseName("ux_party_roles_party_role");
        b.HasIndex(x => x.PartyId);
        b.HasIndex(x => new { x.Role, x.QualificationStatus });
        b.HasOne<Party>().WithMany(p => p.Roles)
            .HasForeignKey(x => new { x.TenantId, x.PartyId })
            .HasPrincipalKey(p => new { p.TenantId, p.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class PartyIdentifierConfiguration : IEntityTypeConfiguration<PartyIdentifier>
{
    public void Configure(EntityTypeBuilder<PartyIdentifier> b)
    {
        b.ToTable("party_identifiers", CoreDbContext.Schema, t =>
        {
            t.HasCheckConstraint("ck_party_identifiers_type", "id_type IN ('tax_registration','commercial_register','tax_card','vat_registration','social_insurance','contractor_union','other')");
        });
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.TenantId).HasConversion<TenantIdValueConverter>().IsRequired();
        b.Property(x => x.IdType)
            .HasConversion(v => v.ToDbValue(), v => PartyEnumExtensions.ParseIdentifierType(v)).IsRequired();
        b.Property(x => x.Value).IsRequired();
        b.Property(x => x.NormalizedValue).IsRequired();
        b.Property(x => x.ValidTo).HasColumnType("date");

        b.HasIndex(x => new { x.TenantId, x.IdType, x.NormalizedValue }).IsUnique()
            .HasDatabaseName("ux_party_identifiers_type_normalized");
        b.HasIndex(x => x.PartyId);
        b.HasIndex(x => x.ValidTo);
        b.HasOne<Party>().WithMany(p => p.Identifiers)
            .HasForeignKey(x => new { x.TenantId, x.PartyId })
            .HasPrincipalKey(p => new { p.TenantId, p.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class PartyContactConfiguration : IEntityTypeConfiguration<PartyContact>
{
    public void Configure(EntityTypeBuilder<PartyContact> b)
    {
        b.ToTable("party_contacts", CoreDbContext.Schema, t =>
        {
            t.HasCheckConstraint("ck_party_contacts_type", "contact_type IN ('commercial','technical','accounts','legal','site','management')");
            t.HasCheckConstraint("ck_party_contacts_language", "language IN ('ar','en')");
        });
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.TenantId).HasConversion<TenantIdValueConverter>().IsRequired();
        b.Property(x => x.FullName).IsRequired();
        b.Property(x => x.ContactType)
            .HasConversion(v => v.ToDbValue(), v => PartyEnumExtensions.ParseContactType(v)).IsRequired();
        b.Property(x => x.Language).IsRequired();

        b.HasIndex(x => x.PartyId);
        // (tenant_id, lower(email)) is an expression index: it is added by hand in the migration.
        b.HasOne<Party>().WithMany(p => p.Contacts)
            .HasForeignKey(x => new { x.TenantId, x.PartyId })
            .HasPrincipalKey(p => new { p.TenantId, p.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}

// ---- 107-B ----
internal sealed class PartyBankAccountConfiguration : IEntityTypeConfiguration<PartyBankAccount>
{
    public void Configure(EntityTypeBuilder<PartyBankAccount> b)
    {
        b.ToTable("party_bank_accounts", CoreDbContext.Schema, t =>
        {
            t.HasCheckConstraint("ck_party_bank_accounts_status", "status IN ('pending_verification','verified','rejected','inactive')");
            t.HasCheckConstraint("ck_party_bank_accounts_method", "verification_method IS NULL OR verification_method IN ('call_back','bank_letter','document','portal_confirmation')");
        });
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.TenantId).HasConversion<TenantIdValueConverter>().IsRequired();
        b.Property(x => x.BankName).IsRequired();
        b.Property(x => x.AccountName).IsRequired();
        b.Property(x => x.Currency).IsRequired();
        b.Property(x => x.Status)
            .HasConversion(v => v.ToDbValue(), v => PartyEnumExtensions.ParseBankAccountStatus(v)).IsRequired();
        b.Property(x => x.VerificationMethodValue).HasColumnName("verification_method")
            .HasConversion(v => v.HasValue ? v.Value.ToDbValue() : null,
                           v => v == null ? (VerificationMethod?)null : PartyEnumExtensions.ParseVerificationMethod(v));

        // Unique (tenant_id, party_id, coalesce(iban,''), coalesce(account_no_hash,'')) is an expression
        // index and is added by hand in the migration (plan 107-B).
        b.HasIndex(x => new { x.PartyId, x.Status });
        b.HasOne<Party>().WithMany().HasForeignKey(x => x.PartyId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Party>().WithMany().HasForeignKey(x => x.BankPartyId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<PartyBankAccount>().WithMany().HasForeignKey(x => x.ReplacesId).OnDelete(DeleteBehavior.Restrict);
        // append-only by definition: no IConcurrencyVersioned
    }
}

// ---- 107-C ----
internal sealed class PartyDuplicateCandidateConfiguration : IEntityTypeConfiguration<PartyDuplicateCandidate>
{
    public void Configure(EntityTypeBuilder<PartyDuplicateCandidate> b)
    {
        b.ToTable("party_duplicate_candidates", CoreDbContext.Schema, t =>
        {
            t.HasCheckConstraint("ck_party_duplicate_candidates_order", "party_a_id < party_b_id");
            t.HasCheckConstraint("ck_party_duplicate_candidates_score", "score >= 0 AND score <= 100");
            t.HasCheckConstraint("ck_party_duplicate_candidates_match", "match_type IN ('tax_id','name_exact','name_similar','phone','iban')");
            t.HasCheckConstraint("ck_party_duplicate_candidates_status", "status IN ('open','dismissed','merged')");
        });
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Score).HasPrecision(5, 2).IsRequired();
        b.Property(x => x.MatchType)
            .HasConversion(v => v.ToDbValue(), v => PartyEnumExtensions.ParseDuplicateMatchType(v)).IsRequired();
        b.Property(x => x.Status)
            .HasConversion(v => v.ToDbValue(), v => PartyEnumExtensions.ParseDuplicateCandidateStatus(v)).IsRequired();

        b.HasIndex(x => new { x.TenantId, x.PartyAId, x.PartyBId, x.MatchType }).IsUnique()
            .HasDatabaseName("ux_party_duplicate_candidates_pair");
        b.HasIndex(x => new { x.TenantId, x.Status });
    }
}

internal sealed class PartyBlockHistoryConfiguration : IEntityTypeConfiguration<PartyBlockHistory>
{
    public void Configure(EntityTypeBuilder<PartyBlockHistory> b)
    {
        b.ToTable("party_block_history", CoreDbContext.Schema, t =>
            t.HasCheckConstraint("ck_party_block_history_action", "action IN ('block','unblock','request_block')"));
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.TenantId).HasConversion<TenantIdValueConverter>().IsRequired();
        b.Property(x => x.Action).IsRequired();
        b.HasIndex(x => new { x.TenantId, x.PartyId, x.At });
        b.HasOne<Party>().WithMany().HasForeignKey(x => x.PartyId).OnDelete(DeleteBehavior.Restrict);
        // Append-only: the migration installs a guard trigger.
    }
}

internal sealed class PartyScopeConfiguration : IEntityTypeConfiguration<PartyScope>
{
    public void Configure(EntityTypeBuilder<PartyScope> b)
    {
        b.ToTable("party_scopes", CoreDbContext.Schema, t =>
            t.HasCheckConstraint("ck_party_scopes_one_target", "(trade_id IS NULL) <> (material_category_id IS NULL)"));
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.TenantId).HasConversion<TenantIdValueConverter>().IsRequired();
        b.HasIndex(x => new { x.TenantId, x.PartyId, x.TradeId, x.MaterialCategoryId })
            .IsUnique().AreNullsDistinct(false);
        b.HasOne<Party>().WithMany().HasForeignKey(x => x.PartyId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Construction.Core.Core.Domain.Trades.Trade>().WithMany()
            .HasForeignKey(x => x.TradeId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class MergeLogConfiguration : IEntityTypeConfiguration<MergeLog>
{
    public void Configure(EntityTypeBuilder<MergeLog> b)
    {
        b.ToTable("merge_log", CoreDbContext.Schema, t =>
        {
            t.HasCheckConstraint("ck_merge_log_entity_type", "entity_type IN ('party','material')");
            t.HasCheckConstraint("ck_merge_log_distinct", "from_id <> to_id");
        });
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.EntityType).IsRequired();
        b.Property(x => x.Reason).IsRequired();
        b.Property(x => x.RepointedCounts).HasColumnType("jsonb").IsRequired();
        b.HasIndex(x => new { x.TenantId, x.FromId });
        b.HasIndex(x => new { x.TenantId, x.ToId });
        // Append-only (architecture rule): the migration revokes UPDATE/DELETE and installs a guard trigger.
    }
}
