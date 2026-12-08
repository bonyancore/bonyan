using Construction.Procurement.Core.Domain.RequestsForQuotation;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Procurement.Infrastructure.Persistence.Configurations;

public sealed class QuoteLineConfiguration : IEntityTypeConfiguration<QuoteLine>
{
    public void Configure(EntityTypeBuilder<QuoteLine> builder)
    {
        builder.ToTable("quote_lines", ProcurementDbContext.Schema, table =>
        {
            table.HasCheckConstraint("ck_quote_lines_values", "quantity > 0 AND unit_price >= 0 AND discount_pct BETWEEN 0 AND 100 AND vat_rate_pct BETWEEN 0 AND 100 AND lead_time_days >= 0");
            table.HasCheckConstraint("ck_quote_lines_spec_match", "spec_match IN ('match', 'partial', 'no_match')");
        });
        builder.HasKey(line => new { line.TenantId, line.QuoteId, line.Id });
        builder.Property(line => line.Id).ValueGeneratedNever();
        builder.Property(line => line.TenantId).IsRequired();
        builder.Property(line => line.QuoteId).IsRequired();
        builder.Property(line => line.RfqId).IsRequired();
        builder.Property(line => line.RfqLineId).IsRequired();
        builder.Property(line => line.Quantity).HasPrecision(18, 4).IsRequired();
        builder.Property(line => line.UnitPrice).HasPrecision(18, 4).IsRequired();
        builder.Property(line => line.DiscountPct).HasPrecision(7, 4).IsRequired();
        builder.Property(line => line.VatRatePct).HasPrecision(7, 4).IsRequired();
        builder.Property(line => line.SpecMatch).HasConversion(new EnumToSnakeCaseConverter<QuoteSpecMatch>()).HasMaxLength(16).IsRequired();
        builder.Property(line => line.LeadTimeDays).IsRequired();
        builder.HasIndex(line => new { line.TenantId, line.QuoteId, line.RfqLineId }).IsUnique()
            .HasDatabaseName("ux_quote_lines_rfq_line");
        builder.HasOne<RfqLine>().WithMany().HasForeignKey(line => new { line.TenantId, line.RfqId, line.RfqLineId })
            .HasPrincipalKey(line => new { line.TenantId, line.RfqId, line.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
