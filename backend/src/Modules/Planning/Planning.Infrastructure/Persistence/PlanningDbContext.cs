using Construction.Kernel.Tenancy;
using Construction.Persistence;
using Construction.Planning.Core.Domain.Schedules;
using Construction.Planning.Core.Domain.Baselines;
using Construction.Planning.Core.Domain.DailyReports;
using Construction.Planning.Core.Domain.Progress;
using Construction.Planning.Core.Domain.SiteRequests;
using Construction.Planning.Core.Domain.Settings;
using Microsoft.EntityFrameworkCore;

namespace Construction.Planning.Infrastructure.Persistence;

public sealed class PlanningDbContext(DbContextOptions<PlanningDbContext> options, ITenantContext tenantContext)
    : ModuleDbContext(options, Schema, tenantContext)
{
    public const string Schema = "planning";

    public DbSet<Schedule> Schedules => Set<Schedule>();
    public DbSet<ScheduleBaseline> Baselines => Set<ScheduleBaseline>();
    public DbSet<BaselineActivity> BaselineActivities => Set<BaselineActivity>();
    public DbSet<BaselineCurvePoint> BaselineCurvePoints => Set<BaselineCurvePoint>();
    public DbSet<Activity> Activities => Set<Activity>();
    public DbSet<ActivityDependency> ActivityDependencies => Set<ActivityDependency>();
    public DbSet<DailyReport> DailyReports => Set<DailyReport>();
    public DbSet<ProgressEntry> ProgressEntries => Set<ProgressEntry>();
    public DbSet<ProgressSnapshot> ProgressSnapshots => Set<ProgressSnapshot>();
    public DbSet<WorkPackageStage> WorkPackageStages => Set<WorkPackageStage>();
    public DbSet<SiteRequest> SiteRequests => Set<SiteRequest>();
    public DbSet<PlanningSettings> Settings => Set<PlanningSettings>();
    public DbSet<SiteRequestLine> SiteRequestLines => Set<SiteRequestLine>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(PlanningDbContext).Assembly);
        modelBuilder.Entity<OutboxMessage>(builder =>
        {
            builder.ToTable("outbox", "platform", t => t.ExcludeFromMigrations());
            builder.HasKey(x => x.Id);
            builder.Property(x => x.Payload).HasColumnType("jsonb").IsRequired();
            builder.Property(x => x.OccurredAt).HasColumnType("timestamp with time zone").IsRequired();
            builder.Property(x => x.Attempts).HasDefaultValue(0).IsRequired();
            builder.Property(x => x.NextAttemptAt).HasColumnType("timestamp with time zone").HasDefaultValueSql("now()").IsRequired();
        });
    }
}
