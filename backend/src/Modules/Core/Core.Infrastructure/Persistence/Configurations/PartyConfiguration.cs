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
            t.HasCheckConstraint("ck_parties_name", "name_ar IS NOT NULL OR name_en IS NOT NULL");
            t.HasCheckConstraint("ck_parties_kind", "party_kind IN ('company','individual_business')");
            t.HasCheckConstraint("ck_parties_status", "status IN ('pending_review','active','blocked','inactive','merged')");
            t.HasCheckConstraint("ck_parties_merged_target", "status <> 'merged' OR merged_into_id IS NOT NULL");
            t.HasCheckConstraint("ck_parties_payment_terms", "payment_terms_days IS NULL OR payment_terms_days >= 0");
            t.HasCheckConstraint("ck_parties_credit_limit", "credit_limit_amount IS NULL OR credit_limit_amount >= 0");
            t.HasCheckConstraint("ck_parties_rating", "rating_score IS NULL OR (rating_score >= 0 AND rating_score <= 100)");
            t.HasCheckConstraint("ck_parties_block_state", "(status = 'blocked' AND block_scope IS NOT NULL AND block_reason_code IS NOT NULL AND blocked_at IS NOT NULL AND blocked_by IS NOT NULL) OR (status <> 'blocked' AND block_scope IS NULL AND block_reason_code IS NULL AND blocked_at IS NULL AND blocked_by IS NULL)");
            t.HasCheckConstraint("ck_parties_block_scope", "block_scope IS NULL OR block_scope IN ('new_orders','all')");
            t.HasCheckConstraint("ck_parties_block_reason", "block_reason_code IS NULL OR block_reason_code IN ('poor_performance','legal','fraud_suspected','documents_expired','client_request','other')");
        });
        b.HasKey(x => x.Id); b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.TenantId).HasConversion<TenantIdValueConverter>().IsRequired();
        b.Property(x => x.PartyNo).IsRequired(); b.Property(x => x.PartyKind).HasConversion(v => v.ToDbValue(), v => PartyEnumExtensions.Parse<PartyKind>(v)).IsRequired();
        b.Property(x => x.NameAr); b.Property(x => x.NameEn); b.Property(x => x.LegalName); b.Property(x => x.NormalizedName).IsRequired();
        b.Property(x => x.Status).HasConversion(v => v.ToDbValue(), v => PartyEnumExtensions.Parse<PartyStatus>(v)).IsRequired(); b.Property(x => x.CountryCode).IsRequired();
        b.Property(x => x.BlockScope).HasConversion(v => v.HasValue ? v.Value.ToDbValue() : null, v => v == null ? null : PartyEnumExtensions.Parse<PartyBlockScope>(v));
        b.Property(x => x.BlockReasonCode).HasConversion(v => v.HasValue ? v.Value.ToDbValue() : null, v => v == null ? null : PartyEnumExtensions.Parse<PartyBlockReasonCode>(v));
        b.Property(x => x.CreditLimitAmount).HasPrecision(18,4); b.Property(x => x.RatingScore).HasPrecision(5,2);
        b.Property(x => x.CreatedAt).IsRequired(); b.Property(x => x.UpdatedAt).IsRequired(); b.Property<Guid?>("CreatedBy"); b.Property<Guid?>("UpdatedBy");
        b.HasAlternateKey(x => new { x.TenantId, x.Id }); b.HasIndex(x => new { x.TenantId, x.PartyNo }).IsUnique(); b.HasIndex(x => new { x.TenantId, x.Status }); b.HasIndex(x => new { x.TenantId, x.NormalizedName });
        b.OwnsMany(x=>x.Roles,r=>{r.ToTable("party_roles",CoreDbContext.Schema);r.WithOwner().HasForeignKey(x=>x.PartyId);r.Property(x=>x.TenantId).HasConversion<TenantIdValueConverter>();r.HasKey(x=>x.Id);r.Property(x=>x.Role).HasConversion(v=>v.ToDbValue(),v=>PartyEnumExtensions.Parse<PartyRoleType>(v));r.Property(x=>x.QualificationStatus).HasConversion(v=>v.ToDbValue(),v=>PartyEnumExtensions.Parse<PartyQualificationStatus>(v));r.HasIndex(x=>new{x.TenantId,x.PartyId,x.Role}).IsUnique();});
        b.OwnsMany(x=>x.Identifiers,i=>{i.ToTable("party_identifiers",CoreDbContext.Schema);i.WithOwner().HasForeignKey(x=>x.PartyId);i.Property(x=>x.TenantId).HasConversion<TenantIdValueConverter>();i.HasKey(x=>x.Id);i.Property(x=>x.IdType).HasConversion(v=>v.ToDbValue(),v=>PartyEnumExtensions.Parse<PartyIdentifierType>(v));i.Property(x=>x.Value).IsRequired();i.Property(x=>x.NormalizedValue).IsRequired();i.HasIndex(x=>new{x.TenantId,x.IdType,x.NormalizedValue}).IsUnique();i.HasIndex(x=>new{x.TenantId,x.PartyId});i.HasIndex(x=>x.ValidTo);});
        b.OwnsMany(x=>x.Contacts,c=>{c.ToTable("party_contacts",CoreDbContext.Schema);c.WithOwner().HasForeignKey(x=>x.PartyId);c.Property(x=>x.TenantId).HasConversion<TenantIdValueConverter>();c.HasKey(x=>x.Id);c.Property(x=>x.ContactType).HasConversion(v=>v.ToDbValue(),v=>PartyEnumExtensions.Parse<PartyContactType>(v));c.Property(x=>x.Language).HasConversion(v=>v.ToDbValue(),v=>PartyEnumExtensions.Parse<PartyLanguage>(v));c.HasIndex(x=>new{x.TenantId,x.PartyId});c.HasIndex(x=>new{x.TenantId,x.Email});});
        b.OwnsMany(x=>x.BankAccounts,a=>{a.ToTable("party_bank_accounts",CoreDbContext.Schema);a.WithOwner().HasForeignKey(x=>x.PartyId);a.Property(x=>x.TenantId).HasConversion<TenantIdValueConverter>();a.HasKey(x=>x.Id);a.Property(x=>x.Status).HasConversion(v=>v.ToDbValue(),v=>PartyEnumExtensions.Parse<PartyBankAccountStatus>(v)).IsRequired();a.Property(x=>x.EncryptedIban).IsRequired();a.Property(x=>x.MaskedIban).IsRequired();a.Property(x=>x.IbanHash).IsRequired();a.Property(x=>x.BankName).IsRequired();a.Property(x=>x.AccountName).IsRequired();a.Property(x=>x.Currency).IsRequired();a.HasIndex(x=>new{x.TenantId,x.IbanHash}).IsUnique();a.HasIndex(x=>new{x.TenantId,x.PartyId});a.HasIndex(x=>new{x.TenantId,x.Status});});
        b.Navigation(x=>x.Roles).UsePropertyAccessMode(PropertyAccessMode.Field);b.Navigation(x=>x.Identifiers).UsePropertyAccessMode(PropertyAccessMode.Field);b.Navigation(x=>x.Contacts).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
