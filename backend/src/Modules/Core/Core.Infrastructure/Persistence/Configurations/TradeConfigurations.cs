using Construction.Core.Core.Domain.CostCodes;
using Construction.Core.Core.Domain.Projects;
using Construction.Core.Core.Domain.Seeding;
using Construction.Core.Core.Domain.Trades;
using Construction.Core.Core.Domain.Units;
using Construction.Core.Core.Domain.WorkPackages;
using Construction.Persistence.ValueConverters;
using Construction.Kernel.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Core.Infrastructure.Persistence.Configurations;

internal sealed class TradeConfiguration : IEntityTypeConfiguration<Trade>
{
    public void Configure(EntityTypeBuilder<Trade> b)
    {
        b.ToTable("trades", CoreDbContext.Schema, t => t.HasCheckConstraint(
            "ck_trades_progress_method", "default_progress_method IN ('quantity','stage','milestone')"));

        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.TenantId).HasConversion<TenantIdValueConverter>().IsRequired();
        b.Property(x => x.Code).IsRequired();
        b.Property(x => x.NameAr).IsRequired();
        b.Property(x => x.NameEn).IsRequired();
        b.Property(x => x.PrimaryUnitCode).IsRequired();
        b.Property(x => x.DefaultProgressMethod)
            .IsRequired()
            .HasConversion(v => v.ToDbValue(), v => WorkPackageEnumExtensions.ParseProgressMethod(v));
        b.Property<Guid?>("CreatedBy");
        b.Property<Guid?>("UpdatedBy");

        b.HasOne<Unit>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.PrimaryUnitCode })
            .HasPrincipalKey(u => new { u.TenantId, u.Code })
            .OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Unit>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.SecondaryUnitCode })
            .HasPrincipalKey(u => new { u.TenantId, u.Code })
            .OnDelete(DeleteBehavior.Restrict);

        b.HasOne<CostCode>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.DefaultCostCodeId })
            .HasPrincipalKey(c => new { c.TenantId, c.Id })
            .OnDelete(DeleteBehavior.Restrict);

        b.HasIndex(x => new { x.TenantId, x.Code }).IsUnique().HasDatabaseName("ux_trades_tenant_code");
    }
}

internal sealed class TradeDefaultActivityConfiguration : IEntityTypeConfiguration<TradeDefaultActivity>
{
    public void Configure(EntityTypeBuilder<TradeDefaultActivity> b)
    {
        b.ToTable("trade_default_activities", CoreDbContext.Schema, t => t.HasCheckConstraint(
            "ck_trade_default_activities_sort_order", "sort_order > 0"));

        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.TenantId).HasConversion<TenantIdValueConverter>().IsRequired();
        b.Property(x => x.NameAr).IsRequired();
        b.Property(x => x.NameEn).IsRequired();
        b.Property<Guid?>("CreatedBy");
        b.Property<Guid?>("UpdatedBy");

        b.HasOne<Trade>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.TradeId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Cascade);

        b.HasIndex(x => new { x.TenantId, x.TradeId, x.SortOrder }).IsUnique()
            .HasDatabaseName("ux_trade_default_activities_tenant_trade_order");
    }
}

internal sealed class TradeTemplateConfiguration : IEntityTypeConfiguration<TradeTemplate>
{
    public void Configure(EntityTypeBuilder<TradeTemplate> b)
    {
        b.ToTable("trade_templates", CoreDbContext.Schema);

        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.TenantId).HasConversion<TenantIdValueConverter>().IsRequired();
        b.Property(x => x.Code).IsRequired();
        b.Property(x => x.NameAr).IsRequired();
        b.Property(x => x.NameEn).IsRequired();
        b.Property(x => x.ProjectType)
            .HasConversion(v => v!.Value.ToDbValue(), v => ProjectEnumExtensions.ParseProjectType(v));
        b.Property<Guid?>("CreatedBy");
        b.Property<Guid?>("UpdatedBy");

        b.HasIndex(x => new { x.TenantId, x.Code }).IsUnique().HasDatabaseName("ux_trade_templates_tenant_code");
    }
}

internal sealed class TradeTemplateItemConfiguration : IEntityTypeConfiguration<TradeTemplateItem>
{
    public void Configure(EntityTypeBuilder<TradeTemplateItem> b)
    {
        b.ToTable("trade_template_items", CoreDbContext.Schema, t =>
        {
            t.HasCheckConstraint("ck_trade_template_items_scope",
                "scope IN ('project','per_building','per_floor','per_zone_type_area')");
            t.HasCheckConstraint("ck_trade_template_items_cost_code_mode",
                "cost_code_mode IN ('trade_defaults','none')");
            t.HasCheckConstraint("ck_trade_template_items_progress_method",
                "progress_method_override IS NULL OR progress_method_override IN ('quantity','stage','milestone')");
        });

        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.TenantId).HasConversion<TenantIdValueConverter>().IsRequired();
        b.Property(x => x.Scope)
            .IsRequired()
            .HasConversion(v => v.ToDbValue(), v => TradeEnumExtensions.ParseScope(v));
        b.Property(x => x.CostCodeMode)
            .IsRequired()
            .HasConversion(v => v.ToDbValue(), v => TradeEnumExtensions.ParseCostCodeMode(v));
        b.Property(x => x.ProgressMethodOverride)
            .HasConversion(v => v!.Value.ToDbValue(), v => WorkPackageEnumExtensions.ParseProgressMethod(v));
        b.Property<Guid?>("CreatedBy");
        b.Property<Guid?>("UpdatedBy");

        b.HasOne<TradeTemplate>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.TemplateId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Trade>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.TradeId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);

        b.HasIndex(x => new { x.TenantId, x.TemplateId, x.TradeId }).IsUnique()
            .HasDatabaseName("ux_trade_template_items_tenant_template_trade");
    }
}

internal sealed class ProjectAppliedTemplateConfiguration : IEntityTypeConfiguration<ProjectAppliedTemplate>
{
    public void Configure(EntityTypeBuilder<ProjectAppliedTemplate> b)
    {
        b.ToTable("project_applied_templates", CoreDbContext.Schema);

        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.TenantId).HasConversion<TenantIdValueConverter>().IsRequired();

        b.HasOne<Project>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.ProjectId })
            .HasPrincipalKey(p => new { p.TenantId, p.Id })
            .OnDelete(DeleteBehavior.Restrict);
        b.HasOne<TradeTemplate>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.TemplateId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);

        b.HasIndex(x => new { x.TenantId, x.ProjectId, x.AppliedAt });
    }
}

internal sealed class ProjectSetupStepConfiguration : IEntityTypeConfiguration<ProjectSetupStep>
{
    public void Configure(EntityTypeBuilder<ProjectSetupStep> b)
    {
        b.ToTable("project_setup_steps", CoreDbContext.Schema, t =>
        {
            t.HasCheckConstraint("ck_project_setup_steps_key",
                "step_key IN ('details','template','boq_budget','schedule','team','review')");
            t.HasCheckConstraint("ck_project_setup_steps_status",
                "status IN ('not_started','in_progress','complete','skipped')");
            t.HasCheckConstraint("ck_project_setup_steps_skip_reason",
                "status <> 'skipped' OR skip_reason IS NOT NULL");
        });

        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.TenantId).HasConversion<TenantIdValueConverter>().IsRequired();
        b.Property(x => x.StepKey).IsRequired();
        b.Property(x => x.Status).IsRequired();
        b.Property<Guid?>("CreatedBy");
        b.Property<Guid?>("UpdatedBy");

        b.HasOne<Project>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.ProjectId })
            .HasPrincipalKey(p => new { p.TenantId, p.Id })
            .OnDelete(DeleteBehavior.Restrict);

        b.HasIndex(x => new { x.TenantId, x.ProjectId, x.StepKey }).IsUnique()
            .HasDatabaseName("ux_project_setup_steps_tenant_project_step");
    }
}

internal sealed class ProjectReadinessCheckConfiguration : IEntityTypeConfiguration<ProjectReadinessCheck>
{
    public void Configure(EntityTypeBuilder<ProjectReadinessCheck> b)
    {
        b.ToTable("project_readiness_checks", CoreDbContext.Schema, t =>
        {
            t.HasCheckConstraint("ck_project_readiness_checks_severity", "severity IN ('blocker','warning')");
            t.HasCheckConstraint("ck_project_readiness_checks_result", "result IN ('pass','fail','not_applicable')");
        });

        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.TenantId).HasConversion<TenantIdValueConverter>().IsRequired();
        b.Property(x => x.CheckKey).IsRequired();
        b.Property(x => x.Provider).IsRequired();
        b.Property(x => x.StepKey).IsRequired();
        b.Property(x => x.Severity).IsRequired();
        b.Property(x => x.Result).IsRequired();
        b.Property(x => x.MessageCode).IsRequired();
        b.Property(x => x.Params).IsRequired().HasColumnType("jsonb");
        b.Ignore(x => x.IsBlocker);

        b.HasOne<Project>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.ProjectId })
            .HasPrincipalKey(p => new { p.TenantId, p.Id })
            .OnDelete(DeleteBehavior.Restrict);

        b.HasIndex(x => new { x.TenantId, x.ProjectId, x.CheckKey }).IsUnique()
            .HasDatabaseName("ux_project_readiness_checks_tenant_project_key");
    }
}

internal sealed class WorkPackageCostCodeConfiguration : IEntityTypeConfiguration<WorkPackageCostCode>
{
    public void Configure(EntityTypeBuilder<WorkPackageCostCode> b)
    {
        b.ToTable("work_package_cost_codes", CoreDbContext.Schema);

        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.TenantId).HasConversion<TenantIdValueConverter>().IsRequired();

        b.HasOne<WorkPackage>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.WorkPackageId })
            .HasPrincipalKey(w => new { w.TenantId, w.Id })
            .OnDelete(DeleteBehavior.Cascade);
        b.HasOne<CostCode>().WithMany()
            .HasForeignKey(x => new { x.TenantId, x.CostCodeId })
            .HasPrincipalKey(c => new { c.TenantId, c.Id })
            .OnDelete(DeleteBehavior.Restrict);

        b.HasIndex(x => new { x.TenantId, x.WorkPackageId, x.CostCodeId }).IsUnique()
            .HasDatabaseName("ux_work_package_cost_codes_tenant_wp_code");
        b.HasIndex(x => new { x.TenantId, x.WorkPackageId })
            .IsUnique()
            .HasFilter("is_default = true")
            .HasDatabaseName("ux_work_package_cost_codes_tenant_wp_default");
    }
}

internal sealed class SeedRunConfiguration : IEntityTypeConfiguration<SeedRun>
{
    public void Configure(EntityTypeBuilder<SeedRun> b)
    {
        b.ToTable("seed_runs", CoreDbContext.Schema);

        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.TenantId).HasConversion<TenantIdValueConverter>().IsRequired();
        b.Property(x => x.SeedName).IsRequired();
        b.Property(x => x.Summary).IsRequired().HasColumnType("jsonb");

        b.HasIndex(x => new { x.TenantId, x.SeedName, x.SeedVersion });
    }
}
