using Construction.Cost.Core.Domain.Budgets;
using Construction.Cost.Core.Domain.Contracts;
using Construction.Cost.Core.Domain.EarnedValue;
using Construction.Cost.Core.Domain.Ledger;
using Construction.Cost.Core.Domain.Periods;
using Construction.Kernel.Tenancy;
using Construction.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Construction.Cost.Infrastructure.Persistence;

public sealed class CostDbContext(DbContextOptions<CostDbContext> options, ITenantContext tenantContext)
    : ModuleDbContext(options, Schema, tenantContext)
{
    public const string Schema = "cost";

    public DbSet<CostBudget> Budgets => Set<CostBudget>();
    public DbSet<CostBudgetTransfer> BudgetTransfers => Set<CostBudgetTransfer>();
    public DbSet<CostBudgetLine> BudgetLines => Set<CostBudgetLine>();
    public DbSet<CostPeriod> Periods => Set<CostPeriod>();
    public DbSet<PeriodSnapshot> PeriodSnapshots => Set<PeriodSnapshot>();
    public DbSet<CostSettings> Settings => Set<CostSettings>();

    // CST-202. The ledger is append-only and its suspense table parks postings a closed period refused.
    public DbSet<CostEntry> Entries => Set<CostEntry>();
    public DbSet<PostingSuspense> PostingSuspenses => Set<PostingSuspense>();

    // CST-204. Verified Planning progress and the calculations stored for BR-CST-36.
    public DbSet<VerifiedProgressPoint> VerifiedProgressPoints => Set<VerifiedProgressPoint>();
    public DbSet<EarnedValueSnapshot> EarnedValueSnapshots => Set<EarnedValueSnapshot>();
    public DbSet<WpPlannedCurvePoint> PlannedCurvePoints => Set<WpPlannedCurvePoint>();

    // CST-208b. Contracts lifecycle events: signed contract value, variation revision proposals and
    // certified client revenue allocated by work package.
    public DbSet<CostContractValue> ContractValues => Set<CostContractValue>();
    public DbSet<CostBudgetRevisionProposal> BudgetRevisionProposals => Set<CostBudgetRevisionProposal>();
    public DbSet<CostRevenueCertification> RevenueCertifications => Set<CostRevenueCertification>();
    public DbSet<CostRevenueCertificationLine> RevenueCertificationLines => Set<CostRevenueCertificationLine>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(CostDbContext).Assembly);

        // The outbox table belongs to Platform and is created by its migration. Cost maps it only so
        // the transactional writer can add a row inside the Cost transaction (CST-206): the approval
        // and its event commit together or not at all.
        modelBuilder.Entity<OutboxMessage>(builder =>
        {
            builder.ToTable("outbox", "platform", t => t.ExcludeFromMigrations());
            builder.HasKey(x => x.Id);
            builder.Property(x => x.Id).HasColumnName("id").IsRequired();
            builder.Property(x => x.TenantId).HasColumnName("tenant_id").IsRequired();
            builder.Property(x => x.AggregateType).HasColumnName("aggregate_type").IsRequired();
            builder.Property(x => x.AggregateId).HasColumnName("aggregate_id").IsRequired();
            builder.Property(x => x.AggregateVersion).HasColumnName("aggregate_version").IsRequired();
            builder.Property(x => x.Type).HasColumnName("type").IsRequired();
            builder.Property(x => x.Payload).HasColumnName("payload").HasColumnType("jsonb").IsRequired();
            builder.Property(x => x.OccurredAt).HasColumnName("occurred_at")
                .HasColumnType("timestamp with time zone").IsRequired();
            builder.Property(x => x.Attempts).HasColumnName("attempts").HasDefaultValue(0).IsRequired();
            builder.Property(x => x.NextAttemptAt).HasColumnName("next_attempt_at")
                .HasColumnType("timestamp with time zone").HasDefaultValueSql("now()").IsRequired();
            builder.Property(x => x.LockedBy).HasColumnName("locked_by").IsRequired(false);
            builder.Property(x => x.LockedUntil).HasColumnName("locked_until")
                .HasColumnType("timestamp with time zone").IsRequired(false);
            builder.Property(x => x.DispatchedAt).HasColumnName("dispatched_at")
                .HasColumnType("timestamp with time zone").IsRequired(false);
            builder.Property(x => x.DeadAt).HasColumnName("dead_at")
                .HasColumnType("timestamp with time zone").IsRequired(false);
            builder.Property(x => x.CorrelationId).HasColumnName("correlation_id").IsRequired();
            builder.Property(x => x.CausationId).HasColumnName("causation_id").IsRequired(false);
            builder.Property(x => x.ActorId).HasColumnName("actor_id").IsRequired(false);
            builder.Property(x => x.ProjectId).HasColumnName("project_id").IsRequired(false);
        });
    }
}
