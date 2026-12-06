using Construction.Cost.Core.Domain.Budgets;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Cost.Infrastructure.Persistence.Configurations;

internal sealed class BudgetConfiguration : IEntityTypeConfiguration<CostBudget>
{
    public void Configure(EntityTypeBuilder<CostBudget> b)
    {
        b.ToTable("budgets", CostDbContext.Schema);

        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();

        b.Property(x => x.TenantId).IsRequired();
        b.Property(x => x.ProjectId).IsRequired();
        b.Property(x => x.Number);
        b.Property(x => x.Version).IsRequired();
        b.Property(x => x.SupersedesId);
        b.Property(x => x.ChangeReason);

        b.Property(x => x.Status)
            .HasConversion(
                status => status.ToWireName(),
                value => ParseStatus(value))
            .HasMaxLength(20)
            .IsRequired();

        b.Property(x => x.IsCurrent).IsRequired();
        b.Property(x => x.TotalAmount).HasColumnType("numeric(18,4)").IsRequired();
        b.Property(x => x.Currency).HasColumnType("character(3)").IsRequired();
        b.Property(x => x.ApprovalInstanceId);
        b.Property(x => x.SubmittedBy);
        b.Property(x => x.SubmittedAt).HasColumnType("timestamp with time zone");
        b.Property(x => x.ApprovedAt).HasColumnType("timestamp with time zone");
        b.Property(x => x.RejectionReason);

        b.Property(x => x.CreatedAt).HasColumnType("timestamp with time zone").IsRequired();
        b.Property<Guid?>("CreatedBy");
        b.Property(x => x.UpdatedAt).HasColumnType("timestamp with time zone").IsRequired();
        b.Property<Guid?>("UpdatedBy");

        // The (tenant_id, id) pair is the principal key of the lines.
        b.HasIndex(x => new { x.TenantId, x.Id }).IsUnique();

        // The ticket's three unique indexes.
        // NOTE: <c>ux_budget_current</c> is created by the migration's SQL because EF Core merges
        // indexes that cover the same column set (decision D-201-8).
        b.HasIndex(x => new { x.TenantId, x.ProjectId })
            .IsUnique()
            .HasFilter("status = 'draft'")
            .HasDatabaseName("ux_budget_draft");

        b.HasIndex(x => new { x.TenantId, x.ProjectId, x.Version })
            .IsUnique()
            .HasDatabaseName("ux_budget_version");

        b.HasIndex(x => new { x.TenantId, x.Number })
            .IsUnique()
            .HasFilter("number IS NOT NULL")
            .HasDatabaseName("ux_budgets_tenant_number");

        b.HasIndex(x => new { x.TenantId, x.Status, x.CreatedAt })
            .HasDatabaseName("ix_budgets_tenant_status_created");

        b.HasMany(x => x.Lines)
            .WithOne()
            .HasForeignKey(l => new { l.TenantId, l.BudgetId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Cascade);

        b.Navigation(x => x.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);

        b.ToTable(t =>
        {
            t.HasCheckConstraint("ck_budgets_status",
                "status IN ('draft','submitted','approved','rejected','superseded','cancelled')");
            t.HasCheckConstraint("ck_budgets_currency", "char_length(currency) = 3 AND currency = upper(currency)");
            t.HasCheckConstraint("ck_budgets_total_non_negative", "total_amount >= 0");
            t.HasCheckConstraint("ck_budgets_version_positive", "version >= 1");
        });
    }

    private static BudgetStatus ParseStatus(string value) => value switch
    {
        "draft" => BudgetStatus.Draft,
        "submitted" => BudgetStatus.Submitted,
        "approved" => BudgetStatus.Approved,
        "rejected" => BudgetStatus.Rejected,
        "superseded" => BudgetStatus.Superseded,
        "cancelled" => BudgetStatus.Cancelled,
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, "Unknown budget status.")
    };
}
