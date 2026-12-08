using Construction.Procurement.Core.Domain.RequestsForQuotation;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Procurement.Infrastructure.Persistence.Configurations;

public sealed class QuoteConfiguration : IEntityTypeConfiguration<Quote>
{
    public void Configure(EntityTypeBuilder<Quote> builder)
    {
        builder.ToTable("quotes", ProcurementDbContext.Schema, table =>
        {
            table.HasCheckConstraint("ck_quotes_revision", "revision_no > 0");
            table.HasCheckConstraint("ck_quotes_financial_values", "fx_rate > 0 AND credit_days >= 0 AND advance_pct BETWEEN 0 AND 100");
            table.HasCheckConstraint("ck_quotes_status", "status IN ('received', 'rejected', 'selected', 'superseded')");
        });
        builder.HasKey(quote => new { quote.TenantId, quote.Id });
        builder.Property(quote => quote.Id).ValueGeneratedNever();
        builder.Property(quote => quote.TenantId).IsRequired();
        builder.Property(quote => quote.RfqId).IsRequired();
        builder.Property(quote => quote.SupplierId).IsRequired();
        builder.Property(quote => quote.QuoteNumber).HasMaxLength(64).IsRequired();
        builder.Property(quote => quote.SupplierQuoteReference).HasMaxLength(128);
        builder.Property(quote => quote.RevisionNo).IsRequired();
        builder.Property(quote => quote.SupersedesId);
        builder.Property(quote => quote.IsCurrent).IsRequired();
        builder.Property(quote => quote.Status).HasConversion(new EnumToSnakeCaseConverter<QuoteStatus>()).HasMaxLength(24).IsRequired();
        builder.Property(quote => quote.Channel).HasConversion(new EnumToSnakeCaseConverter<QuoteChannel>()).HasMaxLength(24).IsRequired();
        builder.Property(quote => quote.Currency).HasMaxLength(3).IsRequired();
        builder.Property(quote => quote.FxRate).HasPrecision(18, 8).IsRequired();
        builder.Property(quote => quote.CreditDays).IsRequired();
        builder.Property(quote => quote.AdvancePct).HasPrecision(7, 4).IsRequired();
        builder.Property(quote => quote.TransportAmount).HasPrecision(18, 4).IsRequired();
        builder.Property(quote => quote.OtherChargesAmount).HasPrecision(18, 4).IsRequired();
        builder.Property(quote => quote.DiscountAmount).HasPrecision(18, 4).IsRequired();
        builder.Property(quote => quote.MinimumOrderAmount).HasPrecision(18, 4).IsRequired();
        builder.Property(quote => quote.VatIncluded).IsRequired();
        builder.Property(quote => quote.IsLate).IsRequired();
        builder.Property(quote => quote.Detail);
        builder.Property(quote => quote.FileId);
        builder.Property(quote => quote.RejectionReason);
        builder.HasOne<Quote>().WithMany().HasForeignKey(quote => new { quote.TenantId, quote.SupersedesId })
            .HasPrincipalKey(quote => new { quote.TenantId, quote.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(quote => new { quote.TenantId, quote.QuoteNumber }).IsUnique()
            .HasDatabaseName("ux_quotes_tenant_number");
        builder.HasIndex(quote => new { quote.TenantId, quote.RfqId, quote.SupplierId })
            .IsUnique().HasFilter("is_current = true")
            .HasDatabaseName("ux_quotes_current_supplier_rfq");
        builder.HasMany(quote => quote.Lines).WithOne().HasForeignKey(line => new { line.TenantId, line.QuoteId })
            .HasPrincipalKey(quote => new { quote.TenantId, quote.Id }).OnDelete(DeleteBehavior.Cascade);
    }
}
