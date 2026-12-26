using Construction.Kernel.Tenancy;
using Construction.Persistence;
using Construction.Platform.Core.Domain.Entitlements;
using Construction.Platform.Core.Domain.Identity;
using Construction.Platform.Core.Domain.Imports;
using Construction.Platform.Core.Domain.Jobs;
using Construction.Platform.Core.Domain.Messaging;
using Construction.Platform.Core.Domain.Operators;
using Construction.Platform.Core.Domain.SavedViews;
using Construction.Platform.Core.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Construction.Platform.Infrastructure.Persistence;

public sealed class PlatformDbContext(
    DbContextOptions<PlatformDbContext> options,
    ITenantContext tenantContext)
    : ModuleDbContext(options, Schema, tenantContext)
{
    public const string Schema = "platform";

    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<User> Users => Set<User>();
    public DbSet<UserInvitation> UserInvitations => Set<UserInvitation>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<Permission> Permissions => Set<Permission>();
    public DbSet<Role> Roles => Set<Role>();
    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();
    public DbSet<RoleLimit> RoleLimits => Set<RoleLimit>();
    public DbSet<UserRole> UserRoles => Set<UserRole>();
    public DbSet<ProjectMember> ProjectMembers => Set<ProjectMember>();
    public DbSet<SectionCatalogItem> SectionCatalog => Set<SectionCatalogItem>();
    public DbSet<ModuleCatalogItem> ModuleCatalog => Set<ModuleCatalogItem>();
    public DbSet<PlatformPlan> Plans => Set<PlatformPlan>();
    public DbSet<PlanModuleDefault> PlanModuleDefaults => Set<PlanModuleDefault>();
    public DbSet<PlanDowngradeReview> PlanDowngradeReviews => Set<PlanDowngradeReview>();
    public DbSet<TenantModuleEntitlement> TenantModuleEntitlements => Set<TenantModuleEntitlement>();
    public DbSet<EntitlementHistoryEntry> EntitlementHistory => Set<EntitlementHistoryEntry>();
    public DbSet<OperatorUser> OperatorUsers => Set<OperatorUser>();
    public DbSet<OperatorRoleAssignment> OperatorRoleAssignments => Set<OperatorRoleAssignment>();
    public DbSet<ProcessedEvent> ProcessedEvents => Set<ProcessedEvent>();
    public DbSet<OutboxMessage> Outbox => Set<OutboxMessage>();
    public DbSet<JobRun> JobRuns => Set<JobRun>();
    public DbSet<ImportType> ImportTypes => Set<ImportType>();
    public DbSet<ImportBatch> ImportBatches => Set<ImportBatch>();
    public DbSet<ImportRow> ImportRows => Set<ImportRow>();
    public DbSet<ImportRowError> ImportRowErrors => Set<ImportRowError>();
    public DbSet<SavedView> SavedViews => Set<SavedView>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(PlatformDbContext).Assembly);
    }
}
