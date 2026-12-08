using Construction.Platform.Core.Domain.Entitlements;
using Construction.Platform.Core.Domain.Operators;
using Construction.Platform.Core.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Platform.Infrastructure.Persistence.Configurations;

public sealed class PlatformPlanConfiguration : IEntityTypeConfiguration<PlatformPlan>
{
    public void Configure(EntityTypeBuilder<PlatformPlan> builder)
    {
        builder.ToTable("plans", PlatformDbContext.Schema, t =>
        {
            t.HasCheckConstraint("ck_plans_tier_rank", "tier_rank >= 1");
        });

        builder.HasKey(x => x.Code);
        builder.Property(x => x.Code).HasMaxLength(64).IsRequired();
        builder.Property(x => x.NameAr).HasMaxLength(200).IsRequired();
        builder.Property(x => x.NameEn).HasMaxLength(200).IsRequired();
        builder.Property(x => x.TierRank).IsRequired();
        builder.Property(x => x.IsAvailableForNewSubscriptions).IsRequired().HasDefaultValue(true);
        builder.Property(x => x.CreatedAt).IsRequired();
        builder.Property(x => x.UpdatedAt).IsRequired();

        builder.HasIndex(x => x.TierRank)
            .HasDatabaseName("ix_plans_tier_rank");
    }
}

public sealed class PlanDowngradeReviewConfiguration : IEntityTypeConfiguration<PlanDowngradeReview>
{
    public void Configure(EntityTypeBuilder<PlanDowngradeReview> builder)
    {
        builder.ToTable("plan_downgrade_reviews", PlatformDbContext.Schema);

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.CurrentPlanCode).HasMaxLength(64).IsRequired();
        builder.Property(x => x.TargetPlanCode).HasMaxLength(64).IsRequired();
        builder.Property(x => x.Status)
            .HasMaxLength(40)
            .IsRequired()
            .HasConversion(
                v => v.ToString(),
                v => Enum.Parse<DowngradeReviewStatus>(v));
        builder.Property(x => x.Reason).HasMaxLength(500).IsRequired();
        builder.Property(x => x.RequestedByOperatorId).IsRequired();
        builder.Property(x => x.ConfirmedByOperatorId);
        builder.Property(x => x.CreatedAt).IsRequired();
        builder.Property(x => x.ExpiresAt).IsRequired();
        builder.Property(x => x.AppliedAt);

        builder.HasIndex(x => new { x.TenantId, x.CreatedAt })
            .HasDatabaseName("ix_plan_downgrade_reviews_tenant");

        builder.HasOne<Tenant>()
            .WithMany()
            .HasForeignKey(x => x.TenantId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class OperatorUserConfiguration : IEntityTypeConfiguration<OperatorUser>
{
    public void Configure(EntityTypeBuilder<OperatorUser> builder)
    {
        builder.ToTable("operator_users", PlatformDbContext.Schema, t =>
        {
            t.HasCheckConstraint("ck_operator_users_status", "status IN ('active', 'deactivated', 'locked')");
        });

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Email).HasMaxLength(320).IsRequired();
        builder.HasIndex(x => x.Email).IsUnique().HasDatabaseName("ux_operator_users_email");
        builder.Property(x => x.FullNameAr).HasMaxLength(200);
        builder.Property(x => x.FullNameEn).HasMaxLength(200);
        builder.Property(x => x.PasswordHash).IsRequired();
        builder.Property(x => x.MfaEnabled).IsRequired().HasDefaultValue(false);
        builder.Property(x => x.MfaSecretEnc);
        builder.Property(x => x.MfaLastUsedStep);
        builder.Property(x => x.Status).HasMaxLength(32).IsRequired().HasDefaultValue("active");
        builder.Property(x => x.CreatedAt).IsRequired();
        builder.Property(x => x.UpdatedAt).IsRequired();
    }
}

public sealed class OperatorRoleAssignmentConfiguration : IEntityTypeConfiguration<OperatorRoleAssignment>
{
    public void Configure(EntityTypeBuilder<OperatorRoleAssignment> builder)
    {
        builder.ToTable("operator_role_assignments", PlatformDbContext.Schema, t =>
        {
            t.HasCheckConstraint(
                "ck_operator_role_assignments_role",
                "role_code IN ('super_admin', 'operator_sales', 'operator_support', 'operator_fde', 'operator_finance')");
        });

        builder.HasKey(x => new { x.OperatorUserId, x.RoleCode });
        builder.Property(x => x.OperatorUserId).IsRequired();
        builder.Property(x => x.RoleCode).HasMaxLength(64).IsRequired();
        builder.Property(x => x.CreatedAt).IsRequired();

        builder.HasOne<OperatorUser>()
            .WithMany()
            .HasForeignKey(x => x.OperatorUserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
