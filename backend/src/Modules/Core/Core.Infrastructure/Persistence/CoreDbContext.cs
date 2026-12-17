using Construction.Core.Core.Domain.CostCodes;
using Construction.Core.Core.Domain.Materials;
using Construction.Core.Core.Domain.Parties;
using Construction.Core.Core.Domain.Projects;
using Construction.Core.Core.Domain.Seeding;
using Construction.Core.Core.Domain.Settings;
using Construction.Core.Core.Domain.Trades;
using Construction.Core.Core.Domain.Units;
using Construction.Core.Core.Domain.WorkPackages;
using Construction.Core.Core.Domain.Zones;
using Construction.Kernel.Tenancy;
using Construction.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Construction.Core.Infrastructure.Persistence;

public sealed class CoreDbContext(DbContextOptions<CoreDbContext> options, ITenantContext tenantContext)
    : ModuleDbContext(options, Schema, tenantContext)
{
    public const string Schema = "core";

    public DbSet<Party> Parties => Set<Party>();
    public DbSet<PartyRole> PartyRoles => Set<PartyRole>();
    public DbSet<PartyIdentifier> PartyIdentifiers => Set<PartyIdentifier>();
    public DbSet<PartyContact> PartyContacts => Set<PartyContact>();
    public DbSet<PartyBankAccount> PartyBankAccounts => Set<PartyBankAccount>();
    public DbSet<PartyDuplicateCandidate> PartyDuplicateCandidates => Set<PartyDuplicateCandidate>();
    public DbSet<MergeLog> MergeLogs => Set<MergeLog>();
    public DbSet<PartyMergeJournal> PartyMergeJournal => Set<PartyMergeJournal>();
    public DbSet<PartyBlockHistory> PartyBlockHistory => Set<PartyBlockHistory>();
    public DbSet<PartyScope> PartyScopes => Set<PartyScope>();
    public DbSet<Project> Projects => Set<Project>();
    public DbSet<WorkPackage> WorkPackages => Set<WorkPackage>();
    public DbSet<ProjectZone> Zones => Set<ProjectZone>();
    public DbSet<Unit> Units => Set<Unit>();
    public DbSet<UnitConversion> UnitConversions => Set<UnitConversion>();
    public DbSet<CostCode> CostCodes => Set<CostCode>();
    public DbSet<Trade> Trades => Set<Trade>();
    public DbSet<TradeDefaultActivity> TradeDefaultActivities => Set<TradeDefaultActivity>();
    public DbSet<TradeTemplate> TradeTemplates => Set<TradeTemplate>();
    public DbSet<TradeTemplateItem> TradeTemplateItems => Set<TradeTemplateItem>();
    public DbSet<ProjectAppliedTemplate> ProjectAppliedTemplates => Set<ProjectAppliedTemplate>();
    public DbSet<ProjectSetupStep> ProjectSetupSteps => Set<ProjectSetupStep>();
    public DbSet<ProjectReadinessCheck> ProjectReadinessChecks => Set<ProjectReadinessCheck>();
    public DbSet<WorkPackageCostCode> WorkPackageCostCodes => Set<WorkPackageCostCode>();
    public DbSet<SeedRun> SeedRuns => Set<SeedRun>();
    public DbSet<MaterialCategory> MaterialCategories => Set<MaterialCategory>();
    public DbSet<CategoryAttributeDefinition> MaterialCategoryAttributes => Set<CategoryAttributeDefinition>();
    public DbSet<Material> Materials => Set<Material>();
    public DbSet<MaterialAlias> MaterialAliases => Set<MaterialAlias>();
    public DbSet<MaterialAlternative> MaterialAlternatives => Set<MaterialAlternative>();
    public DbSet<MaterialMergeJournal> MaterialMergeJournal => Set<MaterialMergeJournal>();
    public DbSet<CompanySettings> CompanySettings => Set<CompanySettings>();
    public DbSet<Currency> Currencies => Set<Currency>();
    public DbSet<TaxCode> TaxCodes => Set<TaxCode>();
    public DbSet<TaxCodeRate> TaxCodeRates => Set<TaxCodeRate>();
    public DbSet<FiscalYear> FiscalYears => Set<FiscalYear>();
    public DbSet<FiscalPeriod> FiscalPeriods => Set<FiscalPeriod>();
    public DbSet<ExchangeRate> ExchangeRates => Set<ExchangeRate>();
    public DbSet<Holiday> Holidays => Set<Holiday>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(CoreDbContext).Assembly);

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
            builder.Property(x => x.OccurredAt).HasColumnName("occurred_at").HasColumnType("timestamp with time zone").IsRequired();
            builder.Property(x => x.Attempts).HasColumnName("attempts").HasDefaultValue(0).IsRequired();
            builder.Property(x => x.NextAttemptAt).HasColumnName("next_attempt_at").HasColumnType("timestamp with time zone").HasDefaultValueSql("now()").IsRequired();
            builder.Property(x => x.LockedBy).HasColumnName("locked_by").IsRequired(false);
            builder.Property(x => x.LockedUntil).HasColumnName("locked_until").HasColumnType("timestamp with time zone").IsRequired(false);
            builder.Property(x => x.DispatchedAt).HasColumnName("dispatched_at").HasColumnType("timestamp with time zone").IsRequired(false);
            builder.Property(x => x.DeadAt).HasColumnName("dead_at").HasColumnType("timestamp with time zone").IsRequired(false);
            builder.Property(x => x.CorrelationId).HasColumnName("correlation_id").IsRequired();
            builder.Property(x => x.CausationId).HasColumnName("causation_id").IsRequired(false);
            builder.Property(x => x.ActorId).HasColumnName("actor_id").IsRequired(false);
            builder.Property(x => x.ProjectId).HasColumnName("project_id").IsRequired(false);
        });
    }
}
