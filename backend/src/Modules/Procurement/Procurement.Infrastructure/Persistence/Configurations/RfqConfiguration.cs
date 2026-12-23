using Construction.Procurement.Core.Domain.RequestsForQuotation;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Procurement.Infrastructure.Persistence.Configurations;

public sealed class RfqConfiguration : IEntityTypeConfiguration<Rfq>
{
    public void Configure(EntityTypeBuilder<Rfq> builder)
    {
        builder.ToTable("rfqs", ProcurementDbContext.Schema, table =>
        {
            table.HasCheckConstraint("ck_rfqs_title", "length(trim(title)) > 0");
            table.HasCheckConstraint("ck_rfqs_status", "status IN ('draft', 'sent', 'closed', 'awarded', 'cancelled')");
        });

        builder.HasKey(rfq => new { rfq.TenantId, rfq.Id });
        builder.HasAlternateKey(rfq => new { rfq.TenantId, rfq.RfqNumber })
            .HasName("ak_rfqs_tenant_rfq_number");
        builder.Property(rfq => rfq.Id).ValueGeneratedNever();
        builder.Property(rfq => rfq.TenantId).IsRequired();
        builder.Property(rfq => rfq.RfqNumber).HasMaxLength(64).IsRequired();
        builder.Property(rfq => rfq.ProjectId).IsRequired();
        builder.Property(rfq => rfq.SourcePurchaseRequestId);
        builder.Property(rfq => rfq.Title).HasMaxLength(200).IsRequired();
        builder.Property(rfq => rfq.Status).HasConversion(new EnumToSnakeCaseConverter<RfqStatus>()).HasMaxLength(24).IsRequired();
        builder.Property(rfq => rfq.DeadlineAt).IsRequired();
        builder.Property(rfq => rfq.NeedByDate);
        builder.Property(rfq => rfq.Instructions);
        builder.Property(rfq => rfq.CreatedAt).IsRequired();
        builder.Property(rfq => rfq.CreatedBy);
        builder.Property(rfq => rfq.UpdatedAt);
        builder.Property(rfq => rfq.UpdatedBy);
        builder.Property(rfq => rfq.RowVersion).IsRowVersion();
        builder.HasIndex(rfq => new { rfq.TenantId, rfq.ProjectId, rfq.Status, rfq.DeadlineAt })
            .HasDatabaseName("ix_rfqs_tenant_project_status_deadline");
        builder.HasMany(rfq => rfq.Lines).WithOne().HasForeignKey(line => new { line.TenantId, line.RfqId })
            .HasPrincipalKey(rfq => new { rfq.TenantId, rfq.Id }).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(rfq => rfq.Invitations).WithOne().HasForeignKey(invitation => new { invitation.TenantId, invitation.RfqId })
            .HasPrincipalKey(rfq => new { rfq.TenantId, rfq.Id }).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(rfq => rfq.Quotes).WithOne().HasForeignKey(quote => new { quote.TenantId, quote.RfqId })
            .HasPrincipalKey(rfq => new { rfq.TenantId, rfq.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(rfq => rfq.ComparisonSnapshot).WithOne()
            .HasForeignKey<QuoteComparisonSnapshot>(snapshot => new { snapshot.TenantId, snapshot.RfqId })
            .HasPrincipalKey<Rfq>(rfq => new { rfq.TenantId, rfq.Id }).OnDelete(DeleteBehavior.Cascade);
    }
}
