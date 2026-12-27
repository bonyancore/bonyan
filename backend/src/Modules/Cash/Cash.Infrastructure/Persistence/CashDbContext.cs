using Construction.Cash.Core.Domain;
using Construction.Kernel.Tenancy;
using Construction.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Construction.Cash.Infrastructure.Persistence;

public sealed class CashDbContext(DbContextOptions<CashDbContext> options, ITenantContext tenantContext)
    : ModuleDbContext(options, Schema, tenantContext)
{
    public const string Schema = "cash";

    public DbSet<Receivable> Receivables => Set<Receivable>();
    public DbSet<ReceivableReceipt> ReceivableReceipts => Set<ReceivableReceipt>();
    public DbSet<ReceivableDateOverride> ReceivableDateOverrides => Set<ReceivableDateOverride>();
    public DbSet<ReceivableFollowUp> ReceivableFollowUps => Set<ReceivableFollowUp>();
    public DbSet<ReceivableWriteOff> ReceivableWriteOffs => Set<ReceivableWriteOff>();
    public DbSet<BankStatement> BankStatements => Set<BankStatement>();
    public DbSet<BankStatementLine> BankStatementLines => Set<BankStatementLine>();
    public DbSet<Payable> Payables => Set<Payable>();
    public DbSet<ForecastSetting> ForecastSettings => Set<ForecastSetting>();
    public DbSet<ForecastDirtyState> ForecastDirtyStates => Set<ForecastDirtyState>();
    public DbSet<ForecastSnapshot> ForecastSnapshots => Set<ForecastSnapshot>();
    public DbSet<PayablePlanAudit> PayablePlanAudits => Set<PayablePlanAudit>();
    public DbSet<BankAccount> BankAccounts => Set<BankAccount>();
    public DbSet<Cheque> Cheques => Set<Cheque>();
    public DbSet<Commitment> Commitments => Set<Commitment>();
    public DbSet<PayrollPlan> PayrollPlans => Set<PayrollPlan>();
    public DbSet<PlannedCashItem> PlannedItems => Set<PlannedCashItem>();
    public DbSet<PaymentProposal> PaymentProposals => Set<PaymentProposal>();
    public DbSet<CashScheduledAlertDelivery> ScheduledAlertDeliveries => Set<CashScheduledAlertDelivery>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(CashDbContext).Assembly);

        // The outbox table belongs to Platform and is created by its migration. Cash maps it only so
        // the transactional writer can add a row inside the Cash transaction (CSH-202): the
        // forecast events and their commit point are the same SaveChanges/transaction.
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
