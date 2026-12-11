using Construction.Planning.Core.Domain.SiteRequests;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Planning.Infrastructure.Persistence.Configurations;

internal sealed class SiteRequestConfiguration : IEntityTypeConfiguration<SiteRequest>
{
    public void Configure(EntityTypeBuilder<SiteRequest> b)
    {
        b.ToTable("site_requests", PlanningDbContext.Schema);
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.RequestNo).HasMaxLength(64).IsRequired();
        b.Property(x => x.Currency).HasMaxLength(3).IsRequired();
        b.Property(x => x.Status).HasMaxLength(16).IsRequired();
        b.Property(x => x.RequestType).HasMaxLength(16).IsRequired();
        b.Property(x => x.Priority).HasMaxLength(16).IsRequired();
        b.Property(x => x.DecisionNote).HasMaxLength(4000);
        b.Property(x => x.Notes).HasMaxLength(4000);
        b.Property(x => x.ChangesJson).HasColumnType("jsonb").IsRequired();
        b.Ignore(x => x.Changes);
        b.HasAlternateKey(x => new { x.TenantId, x.Id, x.ProjectId });
        b.HasIndex(x => new { x.TenantId, x.ClientRequestId }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.RequestNo }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.ProjectId, x.Status });
        b.HasMany(x => x.Lines).WithOne()
            .HasForeignKey(x => new { x.TenantId, x.SiteRequestId, x.ProjectId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id, x.ProjectId }).OnDelete(DeleteBehavior.Cascade);
        b.Navigation(x => x.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class SiteRequestLineConfiguration : IEntityTypeConfiguration<SiteRequestLine>
{
    public void Configure(EntityTypeBuilder<SiteRequestLine> b)
    {
        b.ToTable("site_request_lines", PlanningDbContext.Schema);
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.ItemDescription).HasMaxLength(500);
        b.Property(x => x.UnitCode).HasMaxLength(32).IsRequired();
        b.Property(x => x.Quantity).HasColumnType("numeric(18,4)");
        b.Property(x => x.EstimatedUnitPrice).HasColumnType("numeric(18,4)");
        b.ToTable(t => t.HasCheckConstraint("ck_site_request_line_quantity",
            "quantity >= 0 AND (estimated_unit_price IS NULL OR estimated_unit_price > 0)"));
        b.HasIndex(x => new { x.TenantId, x.SiteRequestId });
        b.HasIndex(x => new { x.TenantId, x.SiteRequestId, x.LineNo }).IsUnique().HasDatabaseName("ux_site_request_lines_request_number");
    }
}
