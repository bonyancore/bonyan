using Construction.Cash.Core.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Cash.Infrastructure.Persistence.Configurations;

internal sealed class BankStatementLineConfiguration : IEntityTypeConfiguration<BankStatementLine>
{
    public void Configure(EntityTypeBuilder<BankStatementLine> builder)
    {
        builder.ToTable("bank_statement_lines", CashDbContext.Schema);
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(x => x.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(x => x.StatementId).HasColumnName("statement_id").IsRequired();
        builder.Property(x => x.LineNumber).HasColumnName("line_number").IsRequired();
        builder.Property(x => x.TransactionDate).HasColumnName("transaction_date").HasColumnType("date").IsRequired();
        builder.Property(x => x.Description).HasColumnName("description").HasMaxLength(1000).IsRequired();
        builder.Property(x => x.Reference).HasColumnName("reference").HasMaxLength(200);
        builder.Property(x => x.Amount).HasColumnName("amount").HasPrecision(18, 4).IsRequired();
        builder.Property(x => x.MatchedPayableId).HasColumnName("matched_payable_id");
        builder.Property(x => x.MatchedReceivableId).HasColumnName("matched_receivable_id");
        builder.Property(x => x.MatchType).HasColumnName("match_type").HasMaxLength(20);
        builder.Property(x => x.MatchedAt).HasColumnName("matched_at").HasColumnType("timestamp with time zone");
        builder.Property(x => x.MatchedBy).HasColumnName("matched_by");

        builder.HasIndex(x => new { x.TenantId, x.StatementId, x.LineNumber })
            .IsUnique()
            .HasDatabaseName("ux_bank_statement_lines_statement_number");
        builder.HasIndex(x => new { x.TenantId, x.MatchedPayableId })
            .IsUnique()
            .HasFilter("matched_payable_id IS NOT NULL")
            .HasDatabaseName("ux_bank_statement_lines_payable");
        builder.HasIndex(x => new { x.TenantId, x.MatchedReceivableId })
            .IsUnique()
            .HasFilter("matched_receivable_id IS NOT NULL")
            .HasDatabaseName("ux_bank_statement_lines_receivable");
    }
}
