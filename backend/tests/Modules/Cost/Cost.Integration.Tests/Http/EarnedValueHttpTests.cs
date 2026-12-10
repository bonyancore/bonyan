using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Construction.Cost.Contracts.EarnedValue;
using Construction.Cost.Core.Domain.EarnedValue;
using Construction.Cost.Infrastructure;
using Construction.Cost.Infrastructure.Persistence;
using Construction.Core.Core.Domain.CostCodes;
using Construction.Core.Core.Domain.Parties;
using Construction.Core.Core.Domain.Projects;
using Construction.Core.Core.Domain.Units;
using Construction.Core.Core.Domain.WorkPackages;
using Construction.Core.Infrastructure.Persistence;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts.Entitlements;
using Construction.Platform.Contracts.Identity;
using Construction.Platform.Core.Application.Entitlements;
using Construction.Platform.Core.Application.Identity;
using Construction.Platform.Core.Domain.Entitlements;
using Construction.Platform.Core.Domain.Identity;
using Construction.Platform.Core.Domain.Tenancy;
using Construction.Platform.Infrastructure;
using Construction.Platform.Infrastructure.Identity;
using Construction.Platform.Infrastructure.Persistence;
using Construction.Persistence.Tenancy;
using Construction.Kernel.Identity;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Construction.Cost.Integration.Tests.Http;

/// <summary>
/// The earned-value surface at the HTTP boundary on real PostgreSQL: anonymous is 401, a role without
/// <c>cost.budget.view</c> is 403, an unknown snapshot is 404, and another tenant's snapshot is also
/// 404 (never 200, never 403 that reveals existence).
/// </summary>
public sealed class EarnedValueHttpTests(CostPostgresFixture fixture)
    : IClassFixture<CostPostgresFixture>
{
    private WebApplicationFactory<Program> CreateFactory() =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["ConnectionStrings:Default"] = fixture.AppBuilder().ConnectionString
                }));
        });

    [DockerFact]
    public async Task Anonymous_requests_are401()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        var projectId = Guid.NewGuid();

        var routes = new (HttpMethod Method, string Path, HttpContent? Body)[]
        {
            (HttpMethod.Get, $"/api/v1/cost/earned-value?projectId={projectId}", null),
            (HttpMethod.Get, $"/api/v1/cost/earned-value/s-curve?projectId={projectId}", null),
            (HttpMethod.Get, $"/api/v1/cost/earned-value/snapshots?projectId={projectId}", null),
            (HttpMethod.Get, $"/api/v1/cost/earned-value/snapshots/{Guid.NewGuid()}", null),
            (HttpMethod.Post, "/api/v1/cost/earned-value/snapshots",
                JsonContent.Create(new EarnedValueQuery(projectId, new DateOnly(2026, 12, 1))))
        };

        foreach (var (method, path, body) in routes)
        {
            using var request = new HttpRequestMessage(method, path) { Content = body };
            var response = await client.SendAsync(request);

            Assert.True(
                response.StatusCode == HttpStatusCode.Unauthorized,
                $"{method} {path} returned {(int)response.StatusCode}, expected 401");
        }
    }

    [DockerFact]
    public async Task A_role_without_cost_view_is403()
    {
        await using var factory = CreateFactory();

        // The foreman role exists in the product catalogue and holds no cost.budget.view grant.
        var seeded = await SeedWithoutCostViewAsync(factory.Services, "foreman");
        var client = Authorized(factory, seeded.Token);

        var response = await client.GetAsync($"/api/v1/cost/earned-value?projectId={seeded.ProjectId}");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [DockerFact]
    public async Task An_unknown_snapshot_is404()
    {
        await using var factory = CreateFactory();
        var seeded = await SeedWithoutCostViewAsync(factory.Services, Role.TenantAdminCode);
        var client = Authorized(factory, seeded.Token);

        var response = await client.GetAsync($"/api/v1/cost/earned-value/snapshots/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [DockerFact]
    public async Task Another_tenants_snapshot_is404_not_200()
    {
        await using var factory = CreateFactory();
        var owner = await SeedWithoutCostViewAsync(factory.Services, Role.TenantAdminCode);
        var reader = await SeedWithoutCostViewAsync(factory.Services, Role.TenantAdminCode);

        var snapshotId = Guid.CreateVersion7();
        await SeedSnapshotAsync(TenantId.From(reader.TenantId), snapshotId);

        var client = Authorized(factory, reader.Token);
        var own = await client.GetAsync($"/api/v1/cost/earned-value/snapshots/{snapshotId}");
        Assert.Equal(HttpStatusCode.OK, own.StatusCode);

        var foreignClient = Authorized(factory, owner.Token);
        var foreign = await foreignClient.GetAsync($"/api/v1/cost/earned-value/snapshots/{snapshotId}");
        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
    }

    /// <summary>
    /// Provisions a tenant through the product's own services (tenant row, roles, user, entitlement,
    /// activation) and returns a real access token. The role is not given any extra grant.
    /// </summary>
    private async Task<(Guid TenantId, Guid UserId, string Token, Guid ProjectId)> SeedWithoutCostViewAsync(
        IServiceProvider services,
        string roleCode)
    {
        var tenantId = Guid.NewGuid();
        var tenantIdVo = TenantId.From(tenantId);
        var userId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        using (var scope = services.CreateScope())
        {
            var setter = scope.ServiceProvider.GetRequiredService<ITenantSetter>();
            var db = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();

            db.Tenants.Add(Tenant.Create(tenantId, "t-" + tenantId.ToString("N")[..8], "شركة", "Company", "growth"));
            await db.SaveChangesAsync();

            using var tenantScope = setter.BeginScope(tenantIdVo);

            db.TenantModuleEntitlements.Add(TenantModuleEntitlement.Create(
                Guid.NewGuid(),
                tenantIdVo,
                "cost",
                EntitlementSource.Plan,
                "growth",
                EntitlementStatus.Active,
                DateOnly.FromDateTime(now.UtcDateTime),
                endsOn: null,
                now));
            await db.SaveChangesAsync();

            var provisioned = await scope.ServiceProvider
                .GetRequiredService<ITenantRoleProvisioner>()
                .ProvisionTenantAsync(tenantId);
            Assert.NotNull(provisioned);

            var user = User.Create(userId, tenantIdVo, $"u-{userId:N}@acme.test", "مستخدم", "User");
            user.SetPassword("hashed_pw", now);
            db.Users.Add(user);
            await db.SaveChangesAsync();

            var role = await db.Roles.FirstAsync(item => item.TenantId == tenantIdVo && item.Code == roleCode);
            db.UserRoles.Add(UserRole.Create(Guid.NewGuid(), tenantIdVo, userId, role.Id, null, null, now, null));
            await db.SaveChangesAsync();
        }

        using (var entitlementScope = services.CreateScope())
        {
            entitlementScope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenantIdVo);
            var entitlements = entitlementScope.ServiceProvider.GetRequiredService<IEntitlementManagementService>();
            var granted = await entitlements.GrantOrUpdateAsync(new GrantOrUpdateEntitlementCommand(
                tenantId,
                "cost",
                EntitlementSource.Plan,
                "growth",
                EntitlementStatus.Active,
                DateOnly.FromDateTime(now.UtcDateTime),
                null));
            Assert.True(granted.IsSuccess, granted.IsSuccess ? string.Empty : granted.Error.Code);
        }

        using (var activationScope = services.CreateScope())
        {
            var db = activationScope.ServiceProvider.GetRequiredService<PlatformDbContext>();
            var tenant = await db.Tenants.SingleAsync(item => item.Id == tenantId);
            tenant.Activate();
            await db.SaveChangesAsync();
        }

        using var tokenScope = services.CreateScope();
        var token = tokenScope.ServiceProvider.GetRequiredService<ITokenService>().GenerateAccessToken(
            UserId.From(userId), tenantIdVo, $"u-{userId:N}@acme.test",
            roles: Array.Empty<string>(), permissions: Array.Empty<string>());

        var projectId = await SeedProjectAsync(tenantIdVo);

        return (tenantId, userId, token, projectId);
    }

    /// <summary>
    /// Writes one stored calculation for the given tenant with the owner connection, so the row exists
    /// without depending on an approved budget. The HTTP reader is what the test measures.
    /// </summary>
    private async Task SeedSnapshotAsync(TenantId tenant, Guid snapshotId)
    {
        var tenantContext = new SettableTenantContext();
        tenantContext.SetTenant(tenant);

        var options = new DbContextOptionsBuilder<CostDbContext>()
            .UseNpgsql(fixture.AdminConnectionString)
            .UseSnakeCaseNamingConvention()
            .Options;

        await using var db = new CostDbContext(options, tenantContext);
        var projectId = Guid.CreateVersion7();
        var value = EarnedValueProjection.Calculate(10_000m, null, 40m, 4_000m);

        db.EarnedValueSnapshots.Add(EarnedValueSnapshot.Create(
            snapshotId,
            tenant,
            projectId,
            null,
            new DateOnly(2026, 12, 1),
            Guid.CreateVersion7(),
            1,
            10_000m,
            40m,
            4_000m,
            value,
            null,
            null,
            DateTimeOffset.UtcNow,
            null));

        await db.SaveChangesAsync();
    }

    private async Task<Guid> SeedProjectAsync(TenantId tenant)
    {
        var tenantContext = new SettableTenantContext();
        tenantContext.SetTenant(tenant);

        var options = new DbContextOptionsBuilder<CoreDbContext>()
            .UseNpgsql(fixture.AdminConnectionString)
            .UseSnakeCaseNamingConvention()
            .Options;

        await using var db = new CoreDbContext(options, tenantContext);

        var partyId = Guid.CreateVersion7();
        db.Parties.Add(Party.Create(
            partyId,
            tenant,
            "PTY-" + partyId.ToString("N")[^8..],
            PartyKind.Company,
            "client party",
            "EG",
            requiresReview: false,
            nameAr: "طرف عميل",
            nameEn: "Client party"));

        var projectId = Guid.CreateVersion7();
        db.Projects.Add(Project.Create(
            projectId,
            tenant,
            "PRJ-" + projectId.ToString("N")[^8..],
            "مشروع مرجعي",
            ProjectType.Commercial,
            "SAR",
            nameEn: "Reference project",
            clientPartyId: partyId,
            plannedStartDate: new DateOnly(2026, 1, 1),
            plannedEndDate: new DateOnly(2026, 12, 31)));

        await db.SaveChangesAsync();

        return projectId;
    }

    private static HttpClient Authorized(WebApplicationFactory<Program> factory, string token)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }
}
