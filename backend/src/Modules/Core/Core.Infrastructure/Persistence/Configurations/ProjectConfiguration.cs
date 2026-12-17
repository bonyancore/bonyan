using Construction.Core.Core.Domain.Projects;
using Construction.Persistence.ValueConverters;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;
using Construction.Kernel.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Core.Infrastructure.Persistence.Configurations;

internal sealed class ProjectConfiguration : IEntityTypeConfiguration<Project>
{
    public void Configure(EntityTypeBuilder<Project> b)
    {
        b.ToTable("projects", CoreDbContext.Schema);

        b.HasKey(p => p.Id);
        b.Property(p => p.Id).ValueGeneratedNever();

        b.Property(p => p.TenantId)
            .HasConversion<TenantIdValueConverter>()
            .IsRequired();

        b.Property(p => p.Code).IsRequired();
        b.Property(p => p.NameAr).IsRequired();
        b.Property(p => p.NameEn);

        b.Property(p => p.Status)
            .IsRequired()
            .HasConversion(v => v.ToDbValue(), v => ProjectEnumExtensions.ParseProjectStatus(v));

        b.Property(p => p.ProjectType)
            .IsRequired()
            .HasConversion(v => v.ToDbValue(), v => ProjectEnumExtensions.ParseProjectType(v));

        b.Property(p => p.ContractCurrency).IsRequired();

        b.Property(p => p.OriginType)
            .IsRequired()
            .HasConversion(v => v.ToDbValue(), v => ProjectEnumExtensions.ParseProjectOriginType(v));

        b.Property(p => p.ClientPartyId);
        b.Property(p => p.PlannedStartDate);
        b.Property(p => p.PlannedEndDate);
        b.Property(p => p.ActualStartDate);
        b.Property(p => p.ActivatedAt);
        b.Property(p => p.ActualEndDate);
        b.Property(p => p.ClosedAt);
        b.Property(p => p.CloseReason);
        b.Property(p => p.HoldReason);
        b.Property(p => p.OriginId);

        // Contract, site and setup details (Spec 02 §4.2.1)
        b.Property(p => p.ConsultantPartyId);
        b.Property(p => p.ContractType)
            .HasConversion(
                v => v == null ? null : v.Value.ToDbValue(),
                v => v == null ? null : ProjectEnumExtensions.ParseContractType(v));
        b.Property(p => p.ContractValueAmount).HasPrecision(18, 4);
        b.Property(p => p.ContractValueSource);
        b.Property(p => p.ContractValueIncludesVat).IsRequired().HasDefaultValue(false);
        b.Property(p => p.VatTaxCodeId);
        b.Property(p => p.Address);
        b.Property(p => p.City);
        b.Property(p => p.Governorate);
        b.Property(p => p.CountryCode).IsRequired().HasDefaultValue(Project.DefaultCountryCode);
        b.Property(p => p.Latitude).HasPrecision(9, 6);
        b.Property(p => p.Longitude).HasPrecision(9, 6);
        b.Property(p => p.SiteTimezone).IsRequired().HasDefaultValue(Project.DefaultSiteTimezone);
        b.Property(p => p.GrossFloorAreaM2).HasPrecision(18, 4);
        b.Property(p => p.TradeTemplateId);
        b.Property(p => p.SiteRolesSeeCosts).IsRequired().HasDefaultValue(false);
        b.Property(p => p.CurrentSetupStep).IsRequired().HasDefaultValue(SetupSteps.Details);
        b.Property(p => p.GoLiveOverrideReason);
        b.Property(p => p.GoLiveOverrideBy);

        b.Property(p => p.CreatedAt).IsRequired();
        b.Property(p => p.UpdatedAt).IsRequired();
        b.Property<Guid?>("CreatedBy");
        b.Property<Guid?>("UpdatedBy");

        var statusValues = "'draft','setup','active','on_hold','closing','closed','cancelled'";
        var typeValues   = "'residential','commercial','infrastructure','fit_out','industrial','mixed'";
        var originValues = "'manual','tender','import'";
        var contractValues = "'lump_sum','remeasurable','cost_plus','design_build','other'";
        var setupValues = string.Join(",", SetupSteps.All.Select(s => $"'{s}'"));

        b.ToTable(t =>
        {
            t.HasCheckConstraint("ck_projects_status",        $"status IN ({statusValues})");
            t.HasCheckConstraint("ck_projects_project_type",  $"project_type IN ({typeValues})");
            t.HasCheckConstraint("ck_projects_origin_type",   $"origin_type IN ({originValues})");
            t.HasCheckConstraint("ck_projects_planned_dates",
                "planned_end_date IS NULL OR planned_start_date IS NULL OR planned_end_date >= planned_start_date");
            t.HasCheckConstraint("ck_projects_contract_value",
                "contract_value_amount IS NULL OR contract_value_amount >= 0");
            t.HasCheckConstraint("ck_projects_origin_id",
                "origin_type <> 'manual' OR origin_id IS NULL");
            t.HasCheckConstraint("ck_projects_contract_type",
                $"contract_type IS NULL OR contract_type IN ({contractValues})");
            t.HasCheckConstraint("ck_projects_current_setup_step",
                $"current_setup_step IN ({setupValues})");
        });

        b.HasIndex(p => new { p.TenantId, p.Id }).IsUnique();
        b.HasIndex(p => new { p.TenantId, p.Code }).IsUnique();
        b.HasIndex(p => new { p.TenantId, p.OriginType, p.OriginId })
            .IsUnique()
            .HasFilter("origin_type <> 'manual'");
        b.HasIndex(p => new { p.TenantId, p.Status, p.PlannedEndDate });
        // The client and consultant must be real parties (COR-103 validates them for a friendly error;
        // the foreign keys keep a bypassing writer from storing a dangling id).
        b.HasOne<Construction.Core.Core.Domain.Parties.Party>().WithMany()
            .HasForeignKey(p => p.ClientPartyId).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_projects_client_party");
        b.HasOne<Construction.Core.Core.Domain.Parties.Party>().WithMany()
            .HasForeignKey(p => p.ConsultantPartyId).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_projects_consultant_party");
        b.HasIndex(p => new { p.TenantId, p.ClientPartyId });
        b.HasIndex(p => new { p.TenantId, p.ConsultantPartyId });
        b.HasIndex(p => new { p.TenantId, p.CreatedAt, p.Id }).IsDescending();
    }
}


