using Construction.Procurement.Core.Domain.RequestsForQuotation;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Procurement.Infrastructure.Persistence.Configurations;

public sealed class RfqInvitationConfiguration : IEntityTypeConfiguration<RfqInvitation>
{
    public void Configure(EntityTypeBuilder<RfqInvitation> builder)
    {
        builder.ToTable("rfq_invitations", ProcurementDbContext.Schema, table =>
            table.HasCheckConstraint("ck_rfq_invitations_status", "status IN ('invited', 'viewed', 'quoted', 'declined', 'no_response')"));
        builder.HasKey(invitation => new { invitation.TenantId, invitation.RfqId, invitation.Id });
        builder.Property(invitation => invitation.Id).ValueGeneratedNever();
        builder.Property(invitation => invitation.TenantId).IsRequired();
        builder.Property(invitation => invitation.RfqId).IsRequired();
        builder.Property(invitation => invitation.SupplierId).IsRequired();
        builder.Property(invitation => invitation.Channel).HasMaxLength(32).IsRequired();
        builder.Property(invitation => invitation.Status)
            .HasConversion(new EnumToSnakeCaseConverter<RfqInvitationStatus>()).HasMaxLength(24).IsRequired();
        builder.HasIndex(invitation => new { invitation.TenantId, invitation.RfqId, invitation.SupplierId })
            .IsUnique().HasDatabaseName("ux_rfq_invitations_supplier");
    }
}
