using Construction.Cash.Core.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Cash.Infrastructure.Persistence.Configurations;

internal sealed class ChequeConfiguration : IEntityTypeConfiguration<Cheque>
{
    public void Configure(EntityTypeBuilder<Cheque> builder)
    {
        builder.ToTable("cheques", CashDbContext.Schema, t =>
        {
            t.HasCheckConstraint("ck_cheques_direction", "direction IN ('issued','received')");
            t.HasCheckConstraint("ck_cheques_status", "status IN ('pending','deposited','cleared','bounced','cancelled')");
            t.HasCheckConstraint("ck_cheques_amount", "amount > 0");
            t.HasCheckConstraint("ck_cheques_dates", "due_date >= issue_date");
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(x => x.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(x => x.ProjectId).HasColumnName("project_id").IsRequired(false);
        builder.Property(x => x.BankAccountId).HasColumnName("bank_account_id").IsRequired(false);
        builder.Property(x => x.Direction).HasColumnName("direction").HasMaxLength(16).IsRequired();
        builder.Property(x => x.ChequeNumber).HasColumnName("cheque_number").HasMaxLength(64).IsRequired();
        builder.Property(x => x.BankName).HasColumnName("bank_name").HasMaxLength(160).IsRequired();
        builder.Property(x => x.CounterpartyName).HasColumnName("counterparty_name").HasMaxLength(200).IsRequired();
        builder.Property(x => x.CounterpartyPartyId).HasColumnName("counterparty_party_id").IsRequired(false);
        builder.Property(x => x.Amount).HasColumnName("amount").HasPrecision(18, 4).IsRequired();
        builder.Property(x => x.Currency).HasColumnName("currency").HasMaxLength(3).IsRequired();
        builder.Property(x => x.IssueDate).HasColumnName("issue_date").HasColumnType("date").IsRequired();
        builder.Property(x => x.DueDate).HasColumnName("due_date").HasColumnType("date").IsRequired();
        builder.Property(x => x.Status).HasColumnName("status").HasMaxLength(16).IsRequired();
        builder.Property(x => x.StatusDate).HasColumnName("status_date").HasColumnType("date").IsRequired(false);
        builder.Property(x => x.SourceType).HasColumnName("source_type").HasMaxLength(64).IsRequired(false);
        builder.Property(x => x.SourceId).HasColumnName("source_id").IsRequired(false);
        builder.Property(x => x.Notes).HasColumnName("notes").HasMaxLength(1000).IsRequired(false);
        builder.Property(x => x.CreatedBy).HasColumnName("created_by").IsRequired();
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp with time zone").IsRequired();
        builder.Property(x => x.UpdatedBy).HasColumnName("updated_by").IsRequired();
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamp with time zone").IsRequired();

        builder.HasOne<BankAccount>()
            .WithMany()
            .HasForeignKey(x => x.BankAccountId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.TenantId, x.Direction, x.BankName, x.ChequeNumber })
            .IsUnique()
            .HasDatabaseName("uq_cheques_number");

        builder.HasIndex(x => new { x.TenantId, x.Status, x.DueDate })
            .HasDatabaseName("ix_cheques_status_due");
    }
}
