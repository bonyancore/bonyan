using System.Security.Claims;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Platform.Core.Application.Identity;
using Construction.Platform.Core.Domain.Identity;
using Construction.Platform.Core.Domain.Tenancy;
using Construction.Platform.Infrastructure.Identity;
using Construction.Platform.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace Construction.Platform.Domain.Tests.Identity;

public sealed class RbacDomainAndAuthorizationTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 11, 25, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void PlatformPermissions_HasExactly47OfficialCodes()
    {
        Assert.Equal(47, PlatformPermissions.Catalog.Count);
        Assert.Equal(47, PlatformPermissions.All.Count);
        Assert.Contains("platform.entitlement.read", PlatformPermissions.All);
    }

    [Fact]
    public void MasterRoleTemplates_Has16Roles_AndExternalRolesHaveZeroGrants()
    {
        Assert.Equal(16, MasterRoleTemplates.All.Count);
        Assert.Equal(13, MasterRoleTemplates.All.Count(r => r.Audience == Role.AudienceInternal));
        Assert.Equal(3, MasterRoleTemplates.All.Count(r => r.Audience == Role.AudienceExternal));
        Assert.All(MasterRoleTemplates.All, r => Assert.True(r.IsAssignable));
        Assert.All(
            MasterRoleTemplates.All.Where(r => r.Audience == Role.AudienceExternal),
            r => Assert.Empty(r.Grants));

        // Verify every grant referenced by MasterRoleTemplates exists in PlatformPermissions.All
        foreach (var role in MasterRoleTemplates.All)
        {
            foreach (var grant in role.Grants)
            {
                Assert.Contains(grant.PermissionCode, PlatformPermissions.All);
            }
        }
    }

    [Fact]
    public void Role_SystemRole_CannotBeUpdatedOrDeleted()
    {
        var role = Role.CreateSystem(
            Guid.NewGuid(),
            TenantId.From(Guid.NewGuid()),
            "tenant_admin",
            "مدير النظام",
            "Tenant Admin",
            "Admin",
            Role.AudienceInternal,
            true,
            FixedNow);

        var ex1 = Assert.Throws<DomainRuleViolation>(() => role.UpdateMetadata("جديد", "New", null, FixedNow));
        Assert.Equal("platform.role_system_immutable", ex1.Code);

        var ex2 = Assert.Throws<DomainRuleViolation>(() => role.EnsureDeletable());
        Assert.Equal("platform.role_system_immutable", ex2.Code);
    }

    [Fact]
    public void Role_CustomRole_ValidatesCodeFormatAndUpdatesMetadata()
    {
        var tid = TenantId.From(Guid.NewGuid());
        Assert.Throws<DomainRuleViolation>(() =>
            Role.CreateCustom(Guid.NewGuid(), tid, "invalid_no_prefix", "أ", "A", null, FixedNow));

        var custom = Role.CreateCustom(Guid.NewGuid(), tid, "custom.site_lead", "قائد", "Site Lead", "Desc", FixedNow);
        Assert.Equal(Role.KindCustom, custom.Kind);
        Assert.Equal(Role.AudienceInternal, custom.Audience);
        Assert.False(custom.UpdateMetadata("قائد", "Site Lead", "Desc", FixedNow.AddMinutes(1)));
        Assert.True(custom.UpdateMetadata("قائد موقع", "Site Lead Updated", "Desc 2", FixedNow.AddMinutes(2)));
    }

    [Fact]
    public void RoleLimit_NegativeAmount_ThrowsDomainRuleViolation()
    {
        var tid = TenantId.From(Guid.NewGuid());
        Assert.Throws<DomainRuleViolation>(() =>
            RoleLimit.Create(Guid.NewGuid(), tid, Guid.NewGuid(), "procurement.purchase_order", -1m, false, "EGP"));
    }

    [Fact]
    public void UserRole_TemporalValidity_EnforcesDateOrderingAndActiveCheck()
    {
        var tid = TenantId.From(Guid.NewGuid());
        Assert.Throws<DomainRuleViolation>(() =>
            UserRole.Create(
                Guid.NewGuid(), tid, Guid.NewGuid(), Guid.NewGuid(),
                new DateOnly(2026, 12, 10), new DateOnly(2026, 12, 1), FixedNow, null));

        var ur = UserRole.Create(
            Guid.NewGuid(), tid, Guid.NewGuid(), Guid.NewGuid(),
            new DateOnly(2026, 11, 20), new DateOnly(2026, 11, 30), FixedNow, null);

        Assert.False(ur.IsActiveOn(new DateOnly(2026, 11, 19)));
        Assert.True(ur.IsActiveOn(new DateOnly(2026, 11, 25)));
        Assert.False(ur.IsActiveOn(new DateOnly(2026, 12, 1)));
    }

    [Fact]
    public async Task PolicyProvider_ExplicitPlatformPolicies_CannotOverrideOfficialAliasesOrFailClosedDeny()
    {
        var options = new AuthorizationOptions();
        options.AddPolicy("platform.role.view", b => b.RequireAssertion(_ => true));
        options.AddPolicy("platform.notification.view", b => b.RequireAssertion(_ => false));
        options.AddPolicy("platform.approval.request", b => b.RequireAssertion(_ => true));
        options.AddPolicy("platform.custom.explicit", b => b.RequireAssertion(_ => true));
        options.AddPolicy("other.non_platform", b => b.RequireClaim("custom_flag", "yes"));

        var provider = new PlatformAuthorizationPolicyProvider(Options.Create(options));

        // Official permission code always resolves to DB-backed PermissionRequirement (ignores explicit allow-all)
        var roleView = await provider.GetPolicyAsync("platform.role.view");
        Assert.NotNull(roleView);
        Assert.Contains(roleView!.Requirements, r => r is DenyAnonymousAuthorizationRequirement);
        Assert.Contains(roleView.Requirements, r => r is PermissionRequirement pr && pr.PermissionCode == "platform.role.view");
        Assert.DoesNotContain(roleView.Requirements, r => r is AssertionRequirement);

        // Authentication-only alias remains authentication-only (ignores explicit deny override)
        var notifView = await provider.GetPolicyAsync("platform.notification.view");
        Assert.NotNull(notifView);
        Assert.Contains(notifView!.Requirements, r => r is DenyAnonymousAuthorizationRequirement);
        Assert.DoesNotContain(notifView.Requirements, r => r is PermissionRequirement);
        Assert.DoesNotContain(notifView.Requirements, r => r is AssertionRequirement);

        // Unsupported platform.* names always fail closed (even when explicit allow-all is registered)
        foreach (var unsupported in new[] { "platform.approval.request", "platform.custom.explicit" })
        {
            var denied = await provider.GetPolicyAsync(unsupported);
            Assert.NotNull(denied);
            Assert.Contains(denied!.Requirements, r => r is DenyAnonymousAuthorizationRequirement);
            var assertion = Assert.Single(denied.Requirements.OfType<AssertionRequirement>());
            var evalCtx = new AuthorizationHandlerContext(denied.Requirements, new ClaimsPrincipal(new ClaimsIdentity("test")), null);
            Assert.False(await assertion.Handler(evalCtx));
        }

        // Non-platform explicit policies still resolve untouched through DefaultAuthorizationPolicyProvider
        var nonPlatform = await provider.GetPolicyAsync("other.non_platform");
        Assert.NotNull(nonPlatform);
        Assert.Contains(nonPlatform!.Requirements, r => r is ClaimsAuthorizationRequirement cr && cr.ClaimType == "custom_flag");
    }

    [Fact]
    public async Task PolicyProvider_OfficialCode_Aliases_UnknownDeny_AndNonPlatformFallback()
    {
        var options = new AuthorizationOptions();
        options.AddPolicy("other.non_platform", b => b.RequireAssertion(_ => true));

        var provider = new PlatformAuthorizationPolicyProvider(Options.Create(options));

        // Tier 2: Official code
        var official = await provider.GetPolicyAsync("platform.role.view");
        Assert.NotNull(official);
        Assert.Contains(official!.Requirements, r => r is DenyAnonymousAuthorizationRequirement);
        Assert.Contains(official.Requirements, r => r is PermissionRequirement pr && pr.PermissionCode == "platform.role.view");

        // Tier 3: Aliases
        var fileLink = await provider.GetPolicyAsync("platform.file.link");
        Assert.NotNull(fileLink);
        Assert.Contains(fileLink!.Requirements, r => r is PermissionRequirement pr && pr.PermissionCode == "platform.file.upload");

        var notifInbox = await provider.GetPolicyAsync("platform.notification.view");
        Assert.NotNull(notifInbox);
        Assert.Contains(notifInbox!.Requirements, r => r is DenyAnonymousAuthorizationRequirement);
        Assert.DoesNotContain(notifInbox.Requirements, r => r is PermissionRequirement);

        var notifManage = await provider.GetPolicyAsync("platform.notification.manage");
        Assert.NotNull(notifManage);
        Assert.Contains(notifManage!.Requirements, r => r is PermissionRequirement pr && pr.PermissionCode == "platform.notification.manage_templates");

        // Tier 4: Unknown / unmapped platform.* fails closed with RequireAuthenticatedUser + Assertion(_ => false)
        var unknown = await provider.GetPolicyAsync("platform.approval.request");
        Assert.NotNull(unknown);
        Assert.Contains(unknown!.Requirements, r => r is DenyAnonymousAuthorizationRequirement);
        Assert.Contains(unknown.Requirements, r => r is AssertionRequirement);

        // Tier 5: Non-platform policy delegates untouched to base provider
        var nonPlatform = await provider.GetPolicyAsync("other.non_platform");
        Assert.NotNull(nonPlatform);
        Assert.DoesNotContain(nonPlatform!.Requirements, r => r is DenyAnonymousAuthorizationRequirement);
    }

    [Fact]
    public async Task AuthorizationContext_DoubleKeyCache_FieldScopeUnion_AndVersionInvalidation()
    {
        var dbName = "AuthContextTest_" + Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var tenantIdVo = TenantId.From(tenantId);
        var userId = Guid.NewGuid();

        var tenantContext = new AsyncLocalTenantContext();
        var dbOptions = new DbContextOptionsBuilder<PlatformDbContext>()
            .UseInMemoryDatabase(dbName)
            .Options;

        await using var db = new PlatformDbContext(dbOptions, tenantContext);
        var tenant = Tenant.Create(tenantId, "acme-1", "أكمي", "Acme", "growth");
        db.Tenants.Add(tenant);

        var user = User.Create(userId, tenantIdVo, "admin@acme.test", "أحمد", "Ahmed");
        user.SetPassword("hashed_pw", FixedNow);
        db.Users.Add(user);

        var permView = Permission.Create(Guid.NewGuid(), "platform.role.view", "platform", "role", "view", "عرض", "View", "View");
        var permManage = Permission.Create(Guid.NewGuid(), "platform.role.manage", "platform", "role", "manage", "إدارة", "Manage", "Manage");
        db.Permissions.AddRange(permView, permManage);

        var roleOwn = Role.CreateCustom(Guid.NewGuid(), tenantIdVo, "custom.r1", "د1", "R1", null, FixedNow);
        var roleAll = Role.CreateCustom(Guid.NewGuid(), tenantIdVo, "custom.r2", "د2", "R2", null, FixedNow);
        db.Roles.AddRange(roleOwn, roleAll);

        db.RolePermissions.Add(RolePermission.Create(Guid.NewGuid(), tenantIdVo, roleOwn.Id, permView.Id, FieldScope.Own, FixedNow));
        db.RolePermissions.Add(RolePermission.Create(Guid.NewGuid(), tenantIdVo, roleAll.Id, permView.Id, FieldScope.All, FixedNow));
        db.RolePermissions.Add(RolePermission.Create(Guid.NewGuid(), tenantIdVo, roleOwn.Id, permManage.Id, FieldScope.Own, FixedNow));

        db.UserRoles.Add(UserRole.Create(Guid.NewGuid(), tenantIdVo, userId, roleOwn.Id, null, null, FixedNow, null));
        db.UserRoles.Add(UserRole.Create(Guid.NewGuid(), tenantIdVo, userId, roleAll.Id, null, null, FixedNow, null));
        await db.SaveChangesAsync();

        using var cache = new MemoryCache(new MemoryCacheOptions());
        var clock = new FixedClock(FixedNow);
        var authContext = new AuthorizationContext(db, cache, tenantContext, clock, NullLogger<AuthorizationContext>.Instance);

        // Union of Own + All => All; Own only => Own; Missing => None
        Assert.Equal(EffectivePermissionScope.All, await authContext.GetPermissionScopeAsync(tenantId, userId, "platform.role.view"));
        Assert.Equal(EffectivePermissionScope.Own, await authContext.GetPermissionScopeAsync(tenantId, userId, "platform.role.manage"));
        Assert.Equal(EffectivePermissionScope.None, await authContext.GetPermissionScopeAsync(tenantId, userId, "platform.audit.view"));

        // Revoke roleOwn in DB and invalidate cache + bump permissions_version
        var toRemove = await db.UserRoles.IgnoreQueryFilters().FirstAsync(ur => ur.RoleId == roleOwn.Id);
        db.UserRoles.Remove(toRemove);
        db.Entry(tenant).Property(t => t.PermissionsVersion).CurrentValue = 2;
        await db.SaveChangesAsync();

        authContext.InvalidateTenantCache(tenantId);

        Assert.False(await authContext.HasPermissionAsync(tenantId, userId, "platform.role.manage"));
        Assert.True(await authContext.HasPermissionAsync(tenantId, userId, "platform.role.view"));
    }

    [Fact]
    public async Task AuthorizationContext_DisposedDbContext_FailsClosed()
    {
        var tenantContext = new AsyncLocalTenantContext();
        var dbOptions = new DbContextOptionsBuilder<PlatformDbContext>()
            .UseInMemoryDatabase("DisposedDb_" + Guid.NewGuid())
            .Options;

        var db = new PlatformDbContext(dbOptions, tenantContext);
        await db.DisposeAsync(); // Simulate DB outage/failure

        using var cache = new MemoryCache(new MemoryCacheOptions());
        var authContext = new AuthorizationContext(db, cache, tenantContext, new FixedClock(FixedNow), NullLogger<AuthorizationContext>.Instance);

        var allowed = await authContext.HasPermissionAsync(Guid.NewGuid(), Guid.NewGuid(), "platform.role.view");
        Assert.False(allowed);
    }

    private sealed class FixedClock(DateTimeOffset utcNow) : IClock
    {
        public DateTimeOffset UtcNow => utcNow;
    }
}
