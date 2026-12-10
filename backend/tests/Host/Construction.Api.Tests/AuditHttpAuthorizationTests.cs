using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Construction.Kernel.Audit;
using Construction.Kernel.Identity;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts.Audit;
using Construction.Platform.Core.Application.Audit;
using Construction.Platform.Core.Domain.Identity;
using Construction.Platform.Core.Domain.Tenancy;
using Construction.Platform.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace Construction.Api.Tests;

public sealed class AuditHttpAuthorizationTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _baseFactory;

    public AuditHttpAuthorizationTests(WebApplicationFactory<Program> factory)
    {
        _baseFactory = factory;
    }

    private WebApplicationFactory<Program> CreateTestFactory(
        string dbName,
        FakeAuditQueryService? fakeQueryService = null)
    {
        var queryService = fakeQueryService ?? new FakeAuditQueryService();
        return _baseFactory.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<DbContextOptions<PlatformDbContext>>();
                services.RemoveAll<Microsoft.EntityFrameworkCore.Infrastructure.IDbContextOptionsConfiguration<PlatformDbContext>>();
                services.AddDbContext<PlatformDbContext>((_, options) => options.UseInMemoryDatabase(dbName));

                services.RemoveAll<IAuditQueryService>();
                services.AddScoped<IAuditQueryService>(_ => queryService);
            });
        });
    }

    private static string MintBearerToken(IServiceProvider sp, Guid tenantId, Guid userId)
    {
        using var scope = sp.CreateScope();
        var tokenService = scope.ServiceProvider.GetRequiredService<ITokenService>();
        return tokenService.GenerateAccessToken(
            UserId.From(userId),
            TenantId.From(tenantId),
            "audit-tester@acme.test",
            roles: Array.Empty<string>(),
            permissions: Array.Empty<string>());
    }

    private static async Task<(Guid TenantId, Guid UserId)> SeedUserWithPermissionsAsync(
        IServiceProvider sp,
        params string[] permissionCodes)
    {
        var tenantId = Guid.NewGuid();
        var tenantIdVo = TenantId.From(tenantId);
        var userId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        using var scope = sp.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();

        var tenant = Tenant.Create(tenantId, "t-" + tenantId.ToString("N")[..8], "شركة", "Company", "growth");
        tenant.Activate();
        db.Tenants.Add(tenant);

        var user = User.Create(userId, tenantIdVo, $"u-{userId:N}@acme.test", "مستخدم", "User");
        user.SetPassword("hashed_pw", now);
        db.Users.Add(user);

        if (permissionCodes.Length > 0)
        {
            var role = Role.CreateSystem(
                Guid.NewGuid(), tenantIdVo, "auditor", "مراجع", "Auditor", "Auditor", Role.AudienceInternal, true, now);
            db.Roles.Add(role);

            foreach (var code in permissionCodes)
            {
                var perm = await db.Permissions.FirstOrDefaultAsync(p => p.Code == code);
                if (perm is null)
                {
                    var parts = code.Split('.');
                    perm = Permission.Create(Guid.NewGuid(), code, parts[0], parts[1], parts[2], code, code, code);
                    db.Permissions.Add(perm);
                }

                db.RolePermissions.Add(RolePermission.Create(Guid.NewGuid(), tenantIdVo, role.Id, perm.Id, FieldScope.All, now));
            }

            db.UserRoles.Add(UserRole.Create(Guid.NewGuid(), tenantIdVo, userId, role.Id, null, null, now, null));
        }

        await db.SaveChangesAsync();
        return (tenantId, userId);
    }

    [Fact]
    public async Task AuditEndpoints_RequireAuthentication_Return401()
    {
        using var factory = CreateTestFactory(Guid.NewGuid().ToString());
        using var client = factory.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/platform/audit")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync($"/api/v1/platform/audit/records/user/{Guid.NewGuid()}")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/v1/platform/audit/verify-chain", new AuditVerifyChainRequest())).StatusCode);
    }

    [Fact]
    public async Task SearchAudit_EnforcesPlatformAuditViewPermissionAndReturnsKeysetPage()
    {
        var fakeQuery = new FakeAuditQueryService();
        using var factory = CreateTestFactory(Guid.NewGuid().ToString(), fakeQuery);
        using var client = factory.CreateClient();

        // User without platform.audit.view -> 403
        var (t1, u1) = await SeedUserWithPermissionsAsync(factory.Services, "platform.users.view");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintBearerToken(factory.Services, t1, u1));
        var forbidden = await client.GetAsync("/api/v1/platform/audit");
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);

        // User with platform.audit.view -> 200
        var (t2, u2) = await SeedUserWithPermissionsAsync(factory.Services, "platform.audit.view");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintBearerToken(factory.Services, t2, u2));
        var ok = await client.GetAsync("/api/v1/platform/audit?action=login&limit=25");
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        var page = await ok.Content.ReadFromJsonAsync<AuditSearchPageDto>();
        Assert.NotNull(page);
        Assert.Equal(t2, fakeQuery.LastTenantId);
        Assert.Equal("login", fakeQuery.LastFilter?.Action);
        Assert.Equal(25, fakeQuery.LastFilter?.Limit);
    }

    [Fact]
    public async Task RecordHistory_EnforcesViewRecordPermissionAndFailClosedEntityAccess()
    {
        var fakeQuery = new FakeAuditQueryService();
        using var factory = CreateTestFactory(Guid.NewGuid().ToString(), fakeQuery);
        using var client = factory.CreateClient();
        var recordId = Guid.NewGuid();

        // Has platform.audit.view_record ONLY (no platform.users.view) -> 403
        var (t1, u1) = await SeedUserWithPermissionsAsync(factory.Services, "platform.audit.view_record");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintBearerToken(factory.Services, t1, u1));
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"/api/v1/platform/audit/records/user/{recordId}")).StatusCode);

        // Has platform.audit.view_record + platform.users.view -> 200 for 'user', 403 for unregistered 'unknown_entity'
        var (t2, u2) = await SeedUserWithPermissionsAsync(factory.Services, "platform.audit.view_record", "platform.users.view");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintBearerToken(factory.Services, t2, u2));
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/v1/platform/audit/records/user/{recordId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"/api/v1/platform/audit/records/unknown_entity/{recordId}")).StatusCode);
    }

    [Fact]
    public async Task VerifyChain_EnforcesPlatformAuditVerifyPermission()
    {
        var fakeQuery = new FakeAuditQueryService();
        using var factory = CreateTestFactory(Guid.NewGuid().ToString(), fakeQuery);
        using var client = factory.CreateClient();

        var (t1, u1) = await SeedUserWithPermissionsAsync(factory.Services, "platform.audit.view");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintBearerToken(factory.Services, t1, u1));
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/v1/platform/audit/verify-chain", new AuditVerifyChainRequest())).StatusCode);

        var (t2, u2) = await SeedUserWithPermissionsAsync(factory.Services, "platform.audit.verify");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintBearerToken(factory.Services, t2, u2));
        var ok = await client.PostAsJsonAsync("/api/v1/platform/audit/verify-chain", new AuditVerifyChainRequest());
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        var dto = await ok.Content.ReadFromJsonAsync<AuditChainVerifyResultDto>();
        Assert.NotNull(dto);
        Assert.True(dto.Ok);
        Assert.Equal("full_chain", dto.VerificationScope);
    }

    [Fact]
    public async Task AuditLockContentionException_MapsTo503WithRetryAfter1AndLocalizedArEn()
    {
        var fakeQuery = new FakeAuditQueryService
        {
            ThrowOnSearch = new AuditLockContentionException(Guid.NewGuid(), TimeSpan.FromMilliseconds(250))
        };
        using var factory = CreateTestFactory(Guid.NewGuid().ToString(), fakeQuery);
        using var client = factory.CreateClient();

        var (t, u) = await SeedUserWithPermissionsAsync(factory.Services, "platform.audit.view");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MintBearerToken(factory.Services, t, u));

        // English
        using var enReq = new HttpRequestMessage(HttpMethod.Get, "/api/v1/platform/audit");
        enReq.Headers.AcceptLanguage.Add(new StringWithQualityHeaderValue("en"));
        var enRes = await client.SendAsync(enReq);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, enRes.StatusCode);
        Assert.True(enRes.Headers.TryGetValues("Retry-After", out var retryVals) && retryVals.Contains("1"));
        var enBody = await enRes.Content.ReadAsStringAsync();
        Assert.Contains("platform.audit_lock_busy", enBody);

        // Arabic
        using var arReq = new HttpRequestMessage(HttpMethod.Get, "/api/v1/platform/audit");
        arReq.Headers.AcceptLanguage.Add(new StringWithQualityHeaderValue("ar"));
        var arRes = await client.SendAsync(arReq);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, arRes.StatusCode);
        var arBody = await arRes.Content.ReadAsStringAsync();
        Assert.Contains("platform.audit_lock_busy", arBody);
        Assert.Contains("التدقيق", arBody);
    }

    private sealed class FakeAuditQueryService : IAuditQueryService
    {
        public Guid LastTenantId { get; private set; }
        public AuditSearchFilter? LastFilter { get; private set; }
        public Exception? ThrowOnSearch { get; set; }

        public Task<AuditSearchPageDto> SearchAsync(
            Guid tenantId,
            AuditSearchFilter filter,
            CancellationToken cancellationToken = default)
        {
            if (ThrowOnSearch is not null)
            {
                throw ThrowOnSearch;
            }

            LastTenantId = tenantId;
            LastFilter = filter;
            return Task.FromResult(new AuditSearchPageDto([], false, null, null));
        }

        public Task<AuditSearchPageDto> GetRecordHistoryAsync(
            Guid tenantId,
            string entityType,
            Guid entityId,
            DateTimeOffset? cursorAt,
            Guid? cursorId,
            int limit,
            CancellationToken cancellationToken = default)
        {
            LastTenantId = tenantId;
            return Task.FromResult(new AuditSearchPageDto([], false, null, null));
        }

        public Task<AuditChainVerifyResultDto> VerifyChainAsync(
            Guid tenantId,
            DateTimeOffset? from,
            DateTimeOffset? to,
            CancellationToken cancellationToken = default)
        {
            LastTenantId = tenantId;
            var scope = from.HasValue || to.HasValue ? "bounded_range" : "full_chain";
            return Task.FromResult(new AuditChainVerifyResultDto(true, scope, 1, 5, 5, true, true, null, null));
        }
    }
}

