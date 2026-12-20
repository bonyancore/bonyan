using Construction.Cash.Core.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Cash.Infrastructure.Persistence.Configurations;

internal sealed class BankAccountConfiguration : IEntityTypeConfiguration<BankAccount>
{
    public void Configure(EntityTypeBuilder<BankAccount> builder)
    {
        builder.ToTable("bank_accounts", CashDbContext.Schema);
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(x => x.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(x => x.AccountName).HasColumnName("account_name").HasMaxLength(160).IsRequired();
        builder.Property(x => x.BankName).HasColumnName("bank_name").HasMaxLength(160).IsRequired();
        builder.Property(x => x.Currency).HasColumnName("currency").HasMaxLength(3).IsRequired();
        builder.Property(x => x.AccountNumber).HasColumnName("account_number").HasMaxLength(64).IsRequired();
        builder.Property(x => x.Iban).HasColumnName("iban").HasMaxLength(64).IsRequired(false);
        builder.Property(x => x.Branch).HasColumnName("branch").HasMaxLength(160).IsRequired(false);
        builder.Property(x => x.OpeningBalance).HasColumnName("opening_balance").HasPrecision(18, 4).IsRequired();
        builder.Property(x => x.OpeningBalanceDate).HasColumnName("opening_balance_date").HasColumnType("date").IsRequired(false);
        builder.Property(x => x.IsDefault).HasColumnName("is_default").HasDefaultValue(false).IsRequired();
        builder.Property(x => x.IsActive).HasColumnName("is_active").HasDefaultValue(true).IsRequired();
        builder.Property(x => x.Notes).HasColumnName("notes").HasMaxLength(1000).IsRequired(false);
        builder.Property(x => x.CreatedBy).HasColumnName("created_by").IsRequired();
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp with time zone").IsRequired();
        builder.Property(x => x.UpdatedBy).HasColumnName("updated_by").IsRequired();
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamp with time zone").IsRequired();

        builder.HasIndex(x => new { x.TenantId, x.AccountNumber })
            .IsUnique()
            .HasDatabaseName("uq_bank_accounts_number");
    }
}
