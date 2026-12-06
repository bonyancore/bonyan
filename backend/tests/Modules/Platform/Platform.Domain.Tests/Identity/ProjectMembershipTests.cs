using System.Security.Claims;
using System.Text.Json;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Kernel.Users;
using Construction.Platform.Contracts;
using Construction.Platform.Contracts.Identity;
using Construction.Platform.Core.Domain.Identity;
using Construction.Platform.Core.Domain.Tenancy;
using Construction.Platform.Infrastructure.Identity;
using Construction.Platform.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Construction.Platform.Domain.Tests.Identity;

public sealed class ProjectMembershipTests
{
    private sealed class FixedClock(DateTimeOffset utcNow) : IClock
    {
        public DateTimeOffset UtcNow { get; set; } = utcNow;
    }

    private sealed class FixedUserContext(Guid? userId) : IUserContext
    {
        public Guid? UserId { get; } = userId;
        public bool IsAuthenticated => UserId.HasValue;
    }

    [Fact]
    public void ProjectMember_Create_NormalizesRoleCodesAndLimits()
    {
        var now = new DateTimeOffset(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);
        var member = ProjectMember.Create(
            id: Ids.New(),
            tenantId: TenantId.New(),
            projectId: Ids.New(),
            userId: Ids.New(),
            roleCodes: [" Site_Engineer ", "project_manager", "PROJECT_MANAGER"],
            limitsJson: """{"Procurement.Purchase_Order":{"maxAmount":250000,"currency":"egp"}}""",
            canSeeCosts: true,
            addedBy: Ids.New(),
            nowUtc: now);

        Assert.Equal(["project_manager", "site_engineer"], member.RoleCodes);
        var limits = member.ParseLimits();
        Assert.Single(limits);
        Assert.True(limits.TryGetValue("procurement.purchase_order", out var poLimit));
        Assert.Equal(250000m, poLimit.MaxAmount);
        Assert.Equal("EGP", poLimit.Currency);
    }

    [Theory]
    [InlineData("""{"procurement.po":{"maxAmount":-1,"currency":"EGP"}}""")]
    [InlineData("""{"procurement.po":{"maxAmount":100,"currency":"EG"}}""")]
    [InlineData("[]")]
    public void ProjectMember_Create_InvalidLimits_ThrowsDomainRuleViolation(string badLimits)
    {
        Assert.Throws<DomainRuleViolation>(() => ProjectMember.Create(
            Ids.New(),
            TenantId.New(),
            Ids.New(),
            Ids.New(),
            [],
            badLimits,
            null,
            Ids.New(),
            DateTimeOffset.UtcNow));
    }

    [Fact]
    public void UpdateProjectMemberRequest_JsonDeserialization_DistinguishesOmittedFromExplicitNull()
    {
        var omitted = JsonSerializer.Deserialize<UpdateProjectMemberRequest>("""{"roleCodes":["project_manager"]}""")!;
        Assert.True(omitted.HasRoleCodes);
        Assert.False(omitted.HasEndedOn);
        Assert.False(omitted.HasCanSeeCosts);
        Assert.False(omitted.HasLimits);

        var explicitNull = JsonSerializer.Deserialize<UpdateProjectMemberRequest>("""{"endedOn":null,"canSeeCosts":null}""")!;
        Assert.True(explicitNull.HasEndedOn);
        Assert.Null(explicitNull.EndedOn);
        Assert.True(explicitNull.HasCanSeeCosts);
        Assert.Null(explicitNull.CanSeeCosts);

        var explicitDate = JsonSerializer.Deserialize<UpdateProjectMemberRequest>("""{"endedOn":"2026-12-31","canSeeCosts":false}""")!;
        Assert.True(explicitDate.HasEndedOn);
        Assert.Equal(new DateOnly(2026, 12, 31), explicitDate.EndedOn);
        Assert.True(explicitDate.HasCanSeeCosts);
        Assert.Equal(false, explicitDate.CanSeeCosts);
    }

    [Fact]
    public void TenantTimeZoneHelper_UsesTenantLocalDate_NotUtcDate()
    {
        // 2026-12-03 22:30 UTC == 2026-12-04 00:30 Africa/Cairo (UTC+2)
        var clock = new FixedClock(new DateTimeOffset(2026, 12, 3, 22, 30, 0, TimeSpan.Zero));
        var cairoToday = TenantTimeZoneHelper.GetTenantToday(clock, "Africa/Cairo");

        Assert.Equal(new DateOnly(2026, 12, 3), DateOnly.FromDateTime(clock.UtcNow.UtcDateTime));
        Assert.Equal(new DateOnly(2026, 12, 4), cairoToday);
    }

    [Fact]
    public void ProjectMember_IsActiveOn_EnforcesInclusiveEndDate_AndImmediateYesterdayRevocation()
    {
        var today = new DateOnly(2026, 12, 4);
        var member = ProjectMember.Create(
            Ids.New(), TenantId.New(), Ids.New(), Ids.New(),
            [], null, null, Ids.New(), DateTimeOffset.UtcNow);

        Assert.True(member.IsActiveOn(today));

        member.EndMembership(today, DateTimeOffset.UtcNow);
        Assert.True(member.IsActiveOn(today)); // ended_on == today is still active through end of day

        member.EndMembership(today.AddDays(-1), DateTimeOffset.UtcNow);
        Assert.False(member.IsActiveOn(today)); // immediate DELETE sets ended_on = today - 1 => immediately inactive
    }

    [Fact]
    public async Task ProjectContext_EnforcesMembership_ViewAllReadOnly_AndPerRequestMemoization()
    {
        var tenantId = Ids.New();
        var tenantIdVo = TenantId.From(tenantId);
        var projectA = Ids.New();
        var projectB = Ids.New();
        var projectEnded = Ids.New();
        var userId = Ids.New();
        var viewAllUserId = Ids.New();
        var nowUtc = new DateTimeOffset(2026, 12, 3, 22, 30, 0, TimeSpan.Zero); // Cairo = 2026-12-04
        var clock = new FixedClock(nowUtc);
        var cairoToday = TenantTimeZoneHelper.GetTenantToday(clock, "Africa/Cairo");

        var tenantContext = new AsyncLocalTenantContext();
        tenantContext.SetTenant(tenantIdVo);

        var options = new DbContextOptionsBuilder<PlatformDbContext>()
            .UseInMemoryDatabase("plt108_project_ctx_" + Guid.NewGuid().ToString("N"))
            .Options;

        await using var db = new PlatformDbContext(options, tenantContext);
        SeedTenantAndUsers(db, tenantId, tenantIdVo, nowUtc, userId, viewAllUserId);

        // Give viewAllUserId the platform.project.view_all permission
        var viewAllPerm = Permission.Create(
            Ids.New(), ProjectContext.ProjectViewAllPermission, "platform", "project", "view_all",
            "عرض كل المشاريع", "View all projects", "View all projects",
            false, false, false, "starter", "R1", nowUtc);
        var viewAllRole = Role.CreateSystem(
            Ids.New(), tenantIdVo, "owner_executive", "مالك", "Owner", "Owner",
            Role.AudienceInternal, true, nowUtc);
        db.Permissions.Add(viewAllPerm);
        db.Roles.Add(viewAllRole);
        db.RolePermissions.Add(RolePermission.Create(Ids.New(), tenantIdVo, viewAllRole.Id, viewAllPerm.Id, FieldScope.All, nowUtc));
        db.UserRoles.Add(UserRole.Create(Ids.New(), tenantIdVo, viewAllUserId, viewAllRole.Id, null, null, nowUtc, null));

        // userId is active on projectA, ended yesterday on projectEnded, not a member of projectB
        db.ProjectMembers.Add(ProjectMember.Create(
            Ids.New(), tenantIdVo, projectA, userId, [], null, null, userId, nowUtc, endedOn: null));
        db.ProjectMembers.Add(ProjectMember.Create(
            Ids.New(), tenantIdVo, projectEnded, userId, [], null, null, userId, nowUtc, endedOn: cairoToday.AddDays(-1)));
        await db.SaveChangesAsync();

        using var cache = new MemoryCache(new MemoryCacheOptions());
        var authContext = new AuthorizationContext(db, cache, tenantContext, clock, NullLogger<AuthorizationContext>.Instance);

        // Regular member context
        var regularCtx = new ProjectContext(
            db, authContext, tenantContext, tenantContext,
            new FixedUserContext(userId), new HttpContextAccessor(), clock);

        Assert.True((await regularCtx.EnsureAccessAsync(projectA, isWrite: false)).IsSuccess);
        Assert.True((await regularCtx.EnsureAccessAsync(projectA, isWrite: true)).IsSuccess);

        var nonMemberRead = await regularCtx.EnsureAccessAsync(projectB, isWrite: false);
        Assert.True(nonMemberRead.IsFailure);
        Assert.Equal(PlatformErrorCodes.NotFound, nonMemberRead.Error.Code);

        var endedRead = await regularCtx.EnsureAccessAsync(projectEnded, isWrite: false);
        Assert.True(endedRead.IsFailure);
        Assert.Equal(PlatformErrorCodes.NotFound, endedRead.Error.Code);

        // Memoization check: same instance returned across calls in same request
        var visible1 = await regularCtx.GetVisibleProjectsAsync();
        var visible2 = await regularCtx.GetVisibleProjectsAsync();
        Assert.Same(visible1, visible2);
        Assert.False(visible1.HasViewAll);
        Assert.Equal([projectA], visible1.ProjectIds.ToArray());

        // view_all user context (not a member of projectB): READ allowed, WRITE denied with 404!
        var viewAllCtx = new ProjectContext(
            db, authContext, tenantContext, tenantContext,
            new FixedUserContext(viewAllUserId), new HttpContextAccessor(), clock);

        Assert.True((await viewAllCtx.EnsureAccessAsync(projectB, isWrite: false)).IsSuccess);
        var viewAllWrite = await viewAllCtx.EnsureAccessAsync(projectB, isWrite: true);
        Assert.True(viewAllWrite.IsFailure);
        Assert.Equal(PlatformErrorCodes.NotFound, viewAllWrite.Error.Code);
    }

    [Fact]
    public async Task AuthorizationContext_EnforcesProjectRoleCodes_MultiRoleUnion_AndValidityDates()
    {
        var tenantId = Ids.New();
        var tenantIdVo = TenantId.From(tenantId);
        var userId = Ids.New();
        var projectRestricted = Ids.New();
        var projectAllRoles = Ids.New();
        var projectNonMember = Ids.New();
        var nowUtc = new DateTimeOffset(2026, 12, 4, 10, 0, 0, TimeSpan.Zero);
        var clock = new FixedClock(nowUtc);
        var today = TenantTimeZoneHelper.GetTenantToday(clock, "Africa/Cairo");

        var tenantContext = new AsyncLocalTenantContext();
        tenantContext.SetTenant(tenantIdVo);

        var options = new DbContextOptionsBuilder<PlatformDbContext>()
            .UseInMemoryDatabase("plt108_auth_ctx_" + Guid.NewGuid().ToString("N"))
            .Options;

        await using var db = new PlatformDbContext(options, tenantContext);
        SeedTenantAndUsers(db, tenantId, tenantIdVo, nowUtc, userId);

        var permManage = Permission.Create(Ids.New(), "core.project.manage", "core", "project", "manage",
            "إدارة", "Manage", "Manage", false, isProjectScoped: true, false, "starter", "R1", nowUtc);
        var permZone = Permission.Create(Ids.New(), "core.zone.view", "core", "zone", "view",
            "عرض", "Zone view", "Zone view", false, isProjectScoped: true, false, "starter", "R1", nowUtc);
        var permExpired = Permission.Create(Ids.New(), "core.cost_code.manage", "core", "cost_code", "manage",
            "أكواد", "Cost code", "Cost code", false, isProjectScoped: false, false, "starter", "R1", nowUtc);
        var permFuture = Permission.Create(Ids.New(), "core.unit.manage", "core", "unit", "manage",
            "وحدات", "Unit", "Unit", false, isProjectScoped: false, false, "starter", "R1", nowUtc);
        var permViewAll = Permission.Create(Ids.New(), "platform.project.view_all", "platform", "project", "view_all",
            "الكل", "View all", "View all", false, isProjectScoped: false, false, "starter", "R1", nowUtc);
        db.Permissions.AddRange(permManage, permZone, permExpired, permFuture, permViewAll);

        var pmRole = Role.CreateSystem(Ids.New(), tenantIdVo, "project_manager", "مدير مشروع", "PM", "PM", Role.AudienceInternal, true, nowUtc);
        var seRole = Role.CreateSystem(Ids.New(), tenantIdVo, "site_engineer", "مهندس موقع", "SE", "SE", Role.AudienceInternal, true, nowUtc);
        var expiredRole = Role.CreateSystem(Ids.New(), tenantIdVo, "expired_role", "منتهي", "Expired", "Expired", Role.AudienceInternal, true, nowUtc);
        var futureRole = Role.CreateSystem(Ids.New(), tenantIdVo, "future_role", "مستقبلي", "Future", "Future", Role.AudienceInternal, true, nowUtc);
        db.Roles.AddRange(pmRole, seRole, expiredRole, futureRole);

        db.RolePermissions.AddRange(
            RolePermission.Create(Ids.New(), tenantIdVo, pmRole.Id, permManage.Id, FieldScope.All, nowUtc),
            RolePermission.Create(Ids.New(), tenantIdVo, pmRole.Id, permViewAll.Id, FieldScope.All, nowUtc),
            RolePermission.Create(Ids.New(), tenantIdVo, seRole.Id, permZone.Id, FieldScope.All, nowUtc),
            RolePermission.Create(Ids.New(), tenantIdVo, expiredRole.Id, permExpired.Id, FieldScope.All, nowUtc),
            RolePermission.Create(Ids.New(), tenantIdVo, futureRole.Id, permFuture.Id, FieldScope.All, nowUtc));

        db.UserRoles.AddRange(
            UserRole.Create(Ids.New(), tenantIdVo, userId, pmRole.Id, today.AddDays(-10), null, nowUtc, null),
            UserRole.Create(Ids.New(), tenantIdVo, userId, seRole.Id, null, today.AddDays(10), nowUtc, null),
            UserRole.Create(Ids.New(), tenantIdVo, userId, expiredRole.Id, today.AddDays(-20), today.AddDays(-1), nowUtc, null),
            UserRole.Create(Ids.New(), tenantIdVo, userId, futureRole.Id, today.AddDays(1), today.AddDays(30), nowUtc, null));

        // On projectRestricted: user is narrowed to ONLY site_engineer
        db.ProjectMembers.Add(ProjectMember.Create(
            Ids.New(), tenantIdVo, projectRestricted, userId, ["site_engineer"], null, null, userId, nowUtc));
        // On projectAllRoles: empty role_codes => all active tenant roles apply
        db.ProjectMembers.Add(ProjectMember.Create(
            Ids.New(), tenantIdVo, projectAllRoles, userId, [], null, null, userId, nowUtc));
        await db.SaveChangesAsync();

        using var cache = new MemoryCache(new MemoryCacheOptions());
        var auth = new AuthorizationContext(db, cache, tenantContext, clock, NullLogger<AuthorizationContext>.Instance);

        // Tenant-level: active roles union (pm + se), expired & future excluded
        var tenantSnap = await auth.GetEffectiveAuthorizationAsync(tenantId, userId);
        Assert.Contains("core.project.manage", tenantSnap.Permissions.Keys);
        Assert.Contains("core.zone.view", tenantSnap.Permissions.Keys);
        Assert.DoesNotContain("core.cost_code.manage", tenantSnap.Permissions.Keys);
        Assert.DoesNotContain("core.unit.manage", tenantSnap.Permissions.Keys);

        // projectRestricted: narrowed to site_engineer ONLY => has core.zone.view, NOT core.project.manage
        Assert.True(await auth.HasPermissionAsync(tenantId, userId, "core.zone.view", projectRestricted));
        Assert.False(await auth.HasPermissionAsync(tenantId, userId, "core.project.manage", projectRestricted));

        // projectAllRoles: empty role_codes => union of both active roles
        Assert.True(await auth.HasPermissionAsync(tenantId, userId, "core.zone.view", projectAllRoles));
        Assert.True(await auth.HasPermissionAsync(tenantId, userId, "core.project.manage", projectAllRoles));

        // projectNonMember: project-scoped permissions excluded, non-project-scoped view_all preserved
        Assert.False(await auth.HasPermissionAsync(tenantId, userId, "core.project.manage", projectNonMember));
        Assert.False(await auth.HasPermissionAsync(tenantId, userId, "core.zone.view", projectNonMember));
        Assert.True(await auth.HasPermissionAsync(tenantId, userId, "platform.project.view_all", projectNonMember));
    }

    [Fact]
    public async Task ProjectContext_EnsureAccessWithPermission_EnforcesBrPlt10NarrowingAndViewAllRules()
    {
        var tenantId = Ids.New();
        var tenantIdVo = TenantId.From(tenantId);
        var userId = Ids.New();
        var viewAllUserId = Ids.New();
        var projectA = Ids.New();
        var projectB = Ids.New();
        var nowUtc = new DateTimeOffset(2026, 12, 4, 10, 0, 0, TimeSpan.Zero);
        var clock = new FixedClock(nowUtc);

        var tenantContext = new AsyncLocalTenantContext();
        tenantContext.SetTenant(tenantIdVo);

        var options = new DbContextOptionsBuilder<PlatformDbContext>()
            .UseInMemoryDatabase("plt108_narrowing_" + Guid.NewGuid().ToString("N"))
            .Options;

        await using var db = new PlatformDbContext(options, tenantContext);
        SeedTenantAndUsers(db, tenantId, tenantIdVo, nowUtc, userId, viewAllUserId);

        var permManage = Permission.Create(Ids.New(), "core.project.manage", "core", "project", "manage",
            "إدارة", "Manage", "Manage", false, isProjectScoped: true, false, "starter", "R1", nowUtc);
        var permZone = Permission.Create(Ids.New(), "core.zone.view", "core", "zone", "view",
            "مناطق", "Zone view", "Zone view", false, isProjectScoped: true, false, "starter", "R1", nowUtc);
        var permView = Permission.Create(Ids.New(), "core.project.view", "core", "project", "view",
            "عرض", "View", "View", false, isProjectScoped: true, false, "starter", "R1", nowUtc);
        var permViewAll = Permission.Create(Ids.New(), "platform.project.view_all", "platform", "project", "view_all",
            "الكل", "View all", "View all", false, isProjectScoped: false, false, "starter", "R1", nowUtc);
        db.Permissions.AddRange(permManage, permZone, permView, permViewAll);

        var pmRole = Role.CreateSystem(Ids.New(), tenantIdVo, "project_manager", "مدير مشروع", "PM", "PM", Role.AudienceInternal, true, nowUtc);
        var seRole = Role.CreateSystem(Ids.New(), tenantIdVo, "site_engineer", "مهندس موقع", "SE", "SE", Role.AudienceInternal, true, nowUtc);
        var execRole = Role.CreateSystem(Ids.New(), tenantIdVo, "owner_executive", "مالك", "Owner", "Owner", Role.AudienceInternal, true, nowUtc);
        db.Roles.AddRange(pmRole, seRole, execRole);

        db.RolePermissions.AddRange(
            RolePermission.Create(Ids.New(), tenantIdVo, pmRole.Id, permManage.Id, FieldScope.All, nowUtc),
            RolePermission.Create(Ids.New(), tenantIdVo, seRole.Id, permZone.Id, FieldScope.All, nowUtc),
            RolePermission.Create(Ids.New(), tenantIdVo, execRole.Id, permViewAll.Id, FieldScope.All, nowUtc),
            RolePermission.Create(Ids.New(), tenantIdVo, execRole.Id, permView.Id, FieldScope.All, nowUtc),
            RolePermission.Create(Ids.New(), tenantIdVo, execRole.Id, permManage.Id, FieldScope.All, nowUtc));

        // userId has BOTH project_manager and site_engineer at tenant level
        db.UserRoles.AddRange(
            UserRole.Create(Ids.New(), tenantIdVo, userId, pmRole.Id, null, null, nowUtc, null),
            UserRole.Create(Ids.New(), tenantIdVo, userId, seRole.Id, null, null, nowUtc, null),
            UserRole.Create(Ids.New(), tenantIdVo, viewAllUserId, execRole.Id, null, null, nowUtc, null));

        // Project A: narrowed to site_engineer ONLY; Project B: unrestricted (empty role_codes)
        db.ProjectMembers.AddRange(
            ProjectMember.Create(Ids.New(), tenantIdVo, projectA, userId, ["site_engineer"], null, null, userId, nowUtc),
            ProjectMember.Create(Ids.New(), tenantIdVo, projectB, userId, [], null, null, userId, nowUtc));
        await db.SaveChangesAsync();

        using var cache = new MemoryCache(new MemoryCacheOptions());
        var auth = new AuthorizationContext(db, cache, tenantContext, clock, NullLogger<AuthorizationContext>.Instance);

        var memberCtx = new ProjectContext(
            db, auth, tenantContext, tenantContext,
            new FixedUserContext(userId), new HttpContextAccessor(), clock);

        // 1. On Project A (narrowed to site_engineer): project_manager-only permission is FORBIDDEN (403)
        var projectAManage = await memberCtx.EnsureAccessAsync(projectA, isWrite: true, "core.project.manage");
        Assert.True(projectAManage.IsFailure);
        Assert.Equal(ErrorType.Forbidden, projectAManage.Error.Type);
        Assert.Equal(PlatformErrorCodes.Forbidden, projectAManage.Error.Code);

        // 2. On Project A: site_engineer permission is ALLOWED
        var projectAZone = await memberCtx.EnsureAccessAsync(projectA, isWrite: false, "core.zone.view");
        Assert.True(projectAZone.IsSuccess);

        // 3 & 4. On Project B (unrestricted): both permissions ALLOWED (unaffected by Project A narrowing)
        Assert.True((await memberCtx.EnsureAccessAsync(projectB, isWrite: true, "core.project.manage")).IsSuccess);
        Assert.True((await memberCtx.EnsureAccessAsync(projectB, isWrite: false, "core.zone.view")).IsSuccess);

        // 5. view_all non-member: read ALLOWED, write DENIED with 404 (not bypassed!)
        var viewAllCtx = new ProjectContext(
            db, auth, tenantContext, tenantContext,
            new FixedUserContext(viewAllUserId), new HttpContextAccessor(), clock);

        Assert.True((await viewAllCtx.EnsureAccessAsync(projectA, isWrite: false, "core.project.view")).IsSuccess);
        var viewAllWrite = await viewAllCtx.EnsureAccessAsync(projectA, isWrite: true, "core.project.manage");
        Assert.True(viewAllWrite.IsFailure);
        Assert.Equal(ErrorType.NotFound, viewAllWrite.Error.Type);
        Assert.Equal(PlatformErrorCodes.NotFound, viewAllWrite.Error.Code);
    }

    private static void SeedTenantAndUsers(
        PlatformDbContext db,
        Guid tenantId,
        TenantId tenantIdVo,
        DateTimeOffset nowUtc,
        params Guid[] userIds)
    {
        db.Tenants.Add(Tenant.Create(tenantId, "plt108-" + tenantId.ToString("N")[..6], "شركة", "Test Co", "growth"));
        foreach (var uid in userIds)
        {
            var user = User.Create(uid, tenantIdVo, $"user-{uid:N}@acme.test", "مستخدم", "User");
            user.SetPassword("hashed", nowUtc);
            db.Users.Add(user);
        }
    }
}
