using Construction.Contracts.Core.Domain;
using Construction.Kernel.Tenancy;
using Construction.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Construction.Contracts.Infrastructure.Persistence;

public sealed class ContractsDbContext(
    DbContextOptions<ContractsDbContext> options,
    ITenantContext tenantContext)
    : ModuleDbContext(options, Schema, tenantContext)
{
    public const string Schema = "contracts";

    public DbSet<ClientContract> Contracts => Set<ClientContract>();
    public DbSet<ContractVersion> ContractVersions => Set<ContractVersion>();
    public DbSet<BoqItem> BoqItems => Set<BoqItem>();
    public DbSet<ExecutedQuantityFact> ExecutedQuantityFacts => Set<ExecutedQuantityFact>();
    public DbSet<MeasurementSheet> MeasurementSheets => Set<MeasurementSheet>();
    public DbSet<MeasurementLine> MeasurementLines => Set<MeasurementLine>();
    public DbSet<MeasurementSheetRevision> MeasurementSheetRevisions => Set<MeasurementSheetRevision>();
    public DbSet<PaymentApplication> PaymentApplications => Set<PaymentApplication>();
    public DbSet<PaymentApplicationHistory> PaymentApplicationHistories => Set<PaymentApplicationHistory>();
    public DbSet<PaymentApplicationLine> PaymentApplicationLines => Set<PaymentApplicationLine>();
    public DbSet<PaymentApplicationDeduction> PaymentApplicationDeductions => Set<PaymentApplicationDeduction>();
    public DbSet<Certificate> Certificates => Set<Certificate>();
    public DbSet<CertificateDifference> CertificateDifferences => Set<CertificateDifference>();
    public DbSet<ContractRetentionReleaseRule> ContractRetentionReleaseRules => Set<ContractRetentionReleaseRule>();
    public DbSet<RetentionLedgerEntry> RetentionLedgerEntries => Set<RetentionLedgerEntry>();
    public DbSet<RetentionRelease> RetentionReleases => Set<RetentionRelease>();
    public DbSet<CloseoutGateFact> CloseoutGateFacts => Set<CloseoutGateFact>();
    public DbSet<Guarantee> Guarantees => Set<Guarantee>();
    public DbSet<VariationOrder> VariationOrders => Set<VariationOrder>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ContractsDbContext).Assembly);

        // Outbox table belongs to Platform and is created by Platform migrations.
        // Contracts maps it only so EfOutboxWriter can persist ContractSignedV1 in the same transaction.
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
