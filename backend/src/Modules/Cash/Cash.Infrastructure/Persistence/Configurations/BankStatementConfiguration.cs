using Construction.Cash.Core.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Cash.Infrastructure.Persistence.Configurations;

internal sealed class BankStatementConfiguration : IEntityTypeConfiguration<BankStatement>
{
    public void Configure(EntityTypeBuilder<BankStatement> builder)
    {
        builder.ToTable("bank_statements", CashDbContext.Schema);
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(x => x.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(x => x.BankAccountId).HasColumnName("bank_account_id").IsRequired();
        builder.Property(x => x.StatementReference).HasColumnName("statement_reference").HasMaxLength(100);
        builder.Property(x => x.FileName).HasColumnName("file_name").HasMaxLength(260);
        builder.Property(x => x.StatementDate).HasColumnName("statement_date").HasColumnType("date").IsRequired();
        builder.Property(x => x.Currency).HasColumnName("currency").HasMaxLength(3).IsRequired();
        builder.Property(x => x.OpeningBalance).HasColumnName("opening_balance").HasPrecision(18, 4).IsRequired();
        builder.Property(x => x.ClosingBalance).HasColumnName("closing_balance").HasPrecision(18, 4).IsRequired();
        builder.Property(x => x.NetAmount).HasColumnName("net_amount").HasPrecision(18, 4).IsRequired();
        builder.Property(x => x.ComputedClosingBalance).HasColumnName("computed_closing_balance").HasPrecision(18, 4).IsRequired();
        builder.Property(x => x.Variance).HasColumnName("variance").HasPrecision(18, 4).IsRequired();
        builder.Property(x => x.IsReconciled).HasColumnName("is_reconciled").IsRequired();
        builder.Property(x => x.LineCount).HasColumnName("line_count").IsRequired();
        builder.Property(x => x.ImportedBy).HasColumnName("imported_by").IsRequired();
        builder.Property(x => x.ImportedAt).HasColumnName("imported_at").HasColumnType("timestamp with time zone").IsRequired();

        builder.HasIndex(x => new { x.TenantId, x.BankAccountId, x.StatementDate })
            .HasDatabaseName("ix_bank_statements_tenant_account_date");
        builder.HasIndex(x => new { x.TenantId, x.StatementReference })
            .HasDatabaseName("ix_bank_statements_tenant_reference");
    }
}
