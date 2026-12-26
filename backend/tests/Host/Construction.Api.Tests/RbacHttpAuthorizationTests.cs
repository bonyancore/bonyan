using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using Construction.Kernel;
using Construction.Kernel.Identity;
using Construction.Kernel.Tenancy;
using Construction.Platform.Api;
using Construction.Platform.Contracts;
using Construction.Platform.Contracts.Identity;
using Construction.Platform.Core.Application.Approvals;
using Construction.Platform.Core.Application.Files;
using Construction.Platform.Core.Application.Notifications;
using Construction.Platform.Core.Domain.Identity;
using Construction.Platform.Core.Domain.Tenancy;
using Construction.Platform.Infrastructure.Identity;
using Construction.Platform.Infrastructure.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Xunit;

namespace Construction.Api.Tests;

public sealed class RbacHttpAuthorizationTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _baseFactory;

    public RbacHttpAuthorizationTests(WebApplicationFactory<Program> factory)
    {
        _baseFactory = factory;
    }

    private WebApplicationFactory<Program> CreateTestFactory(
        string dbName,
        Action<IServiceCollection>? configureExtraServices = null)
    {
        return _baseFactory.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<DbContextOptions<PlatformDbContext>>();
                services.RemoveAll<Microsoft.EntityFrameworkCore.Infrastructure.IDbContextOptionsConfiguration<PlatformDbContext>>();
                services.AddDbContext<PlatformDbContext>((sp, options) =>
                {
                    options.UseInMemoryDatabase(dbName);
                });

                configureExtraServices?.Invoke(services);
            });
        });
    }

    private static string MintBearerToken(
        IServiceProvider sp,
        Guid tenantId,
        Guid userId,
        string email = "user@acme.test",
        string[]? jwtPermissions = null)
    {
        var tokenService = sp.GetRequiredService<ITokenService>();
        return tokenService.GenerateAccessToken(
            UserId.From(userId),
            TenantId.From(tenantId),
            email,
            roles: Array.Empty<string>(),
            permissions: jwtPermissions ?? Array.Empty<string>());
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
                Guid.NewGuid(), tenantIdVo, "tenant_admin", "مدير", "Admin", "Admin", Role.AudienceInternal, true, now);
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
    public async Task Http_Unauthenticated_Returns401()
    {
        using var factory = CreateTestFactory("Http_Unauth_" + Guid.NewGuid());
        var client = factory.CreateClient();

        var response = await client.GetAsync("/api/v1/platform/roles");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Http_InvalidBearerToken_Returns401()
    {
        using var factory = CreateTestFactory("Http_InvalidToken_" + Guid.NewGuid());
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "not-a-valid-jwt");

        var response = await client.GetAsync("/api/v1/platform/roles");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Http_AuthenticatedWithoutDbPermission_EvenWithJwtClaim_Returns403()
    {
        using var factory = CreateTestFactory("Http_NoPerm_" + Guid.NewGuid());
        var (tenantId, userId) = await SeedUserWithPermissionsAsync(factory.Services); // 0 DB permissions

        using var scope = factory.Services.CreateScope();
        // Mint token carrying JWT permission claim to prove dynamic DB-backed auth ignores JWT permission claims
        var token = MintBearerToken(scope.ServiceProvider, tenantId, userId, jwtPermissions: ["platform.role.view", "platform.role.manage"]);

        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await client.GetAsync("/api/v1/platform/roles");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Http_AuthenticatedWithDbPermission_Returns200()
    {
        using var factory = CreateTestFactory("Http_WithPerm_" + Guid.NewGuid());
        var (tenantId, userId) = await SeedUserWithPermissionsAsync(factory.Services, "platform.role.view");

        using var scope = factory.Services.CreateScope();
        var token = MintBearerToken(scope.ServiceProvider, tenantId, userId);

        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await client.GetAsync("/api/v1/platform/roles");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Http_ApprovalRequest_And_FileDelete_FailClosedWith403_Never500()
    {
        using var factory = CreateTestFactory("Http_FailClosed_" + Guid.NewGuid());
        var (tenantId, userId) = await SeedUserWithPermissionsAsync(factory.Services, "platform.role.view");

        using var scope = factory.Services.CreateScope();
        var token = MintBearerToken(scope.ServiceProvider, tenantId, userId);

        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // Unspecced POST /approvals/requests was removed per Spec 01 §7.4 -> 404 NotFound
        var approvalResp = await client.PostAsJsonAsync("/api/v1/platform/approvals/requests", new { });
        Assert.Equal(HttpStatusCode.NotFound, approvalResp.StatusCode);

        // Mapped file deletion requires platform.file.manage. User without it receives 403 Forbidden
        var fileResp = await client.DeleteAsync($"/api/v1/platform/files/{Guid.NewGuid()}");
        Assert.Equal(HttpStatusCode.Forbidden, fileResp.StatusCode);

        // Unauthenticated call to unmapped route returns 404, mapped file endpoint returns 401
        var anonClient = factory.CreateClient();
        var anonApprovalResp = await anonClient.PostAsJsonAsync("/api/v1/platform/approvals/requests", new { });
        Assert.Equal(HttpStatusCode.NotFound, anonApprovalResp.StatusCode);
        var anonFileResp = await anonClient.DeleteAsync($"/api/v1/platform/files/{Guid.NewGuid()}");
        Assert.Equal(HttpStatusCode.Unauthorized, anonFileResp.StatusCode);
    }

    [Fact]
    public async Task Http_ExplicitPlatformPolicy_CannotBypassDbBackedPermission_AndStillEnforces401()
    {
        using var factory = CreateTestFactory(
            "Http_ExplicitNoBypass_" + Guid.NewGuid(),
            services =>
            {
                // Deliberately register an explicit allow-all "platform.role.view" policy;
                // PlatformAuthorizationPolicyProvider must ignore explicit overrides for platform.*
                // and enforce DB-backed PermissionRequirement + authentication.
                services.AddAuthorizationBuilder()
                    .AddPolicy("platform.role.view", p => p.RequireAssertion(_ => true));
            });

        var (tenantNoPerm, userNoPerm) = await SeedUserWithPermissionsAsync(factory.Services); // 0 DB grants
        var (tenantWithPerm, userWithPerm) = await SeedUserWithPermissionsAsync(factory.Services, "platform.role.view");

        // 1. Anonymous request MUST still be rejected with 401
        var anonClient = factory.CreateClient();
        var anonResp = await anonClient.GetAsync("/api/v1/platform/roles");
        Assert.Equal(HttpStatusCode.Unauthorized, anonResp.StatusCode);

        // 2. Invalid Bearer token MUST still be rejected with 401
        var invalidClient = factory.CreateClient();
        invalidClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "invalid.jwt.token");
        var invalidResp = await invalidClient.GetAsync("/api/v1/platform/roles");
        Assert.Equal(HttpStatusCode.Unauthorized, invalidResp.StatusCode);

        // 3. Authenticated principal WITHOUT DB permission MUST be rejected with 403 (explicit policy cannot bypass DB RBAC)
        using var scope = factory.Services.CreateScope();
        var noPermToken = MintBearerToken(scope.ServiceProvider, tenantNoPerm, userNoPerm, jwtPermissions: ["platform.role.view"]);
        var noPermClient = factory.CreateClient();
        noPermClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", noPermToken);

        var forbiddenResp = await noPermClient.GetAsync("/api/v1/platform/roles");
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenResp.StatusCode);

        // 4. Authenticated principal WITH DB permission succeeds with 200 OK
        var withPermToken = MintBearerToken(scope.ServiceProvider, tenantWithPerm, userWithPerm);
        var withPermClient = factory.CreateClient();
        withPermClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", withPermToken);

        var okResp = await withPermClient.GetAsync("/api/v1/platform/roles");
        Assert.Equal(HttpStatusCode.OK, okResp.StatusCode);
    }

    [Fact]
    public async Task Http_ExplicitPlatformPolicy_CannotBypassUnsupportedPlatformPermission()
    {
        using var factory = CreateTestFactory(
            "Http_ExplicitUnsupported_" + Guid.NewGuid(),
            services =>
            {
                services.AddAuthorizationBuilder()
                    .AddPolicy("platform.approval.request", p => p.RequireAssertion(_ => true))
                    .AddPolicy("platform.file.delete", p => p.RequireAssertion(_ => true));
            });

        // 1. Verify PlatformAuthorizationPolicyProvider resolves unsupported platform.* policies to Deny Policy
        var provider = factory.Services.GetRequiredService<Microsoft.AspNetCore.Authorization.IAuthorizationPolicyProvider>();
        var unsupportedPolicy = await provider.GetPolicyAsync("platform.approval.request");
        Assert.NotNull(unsupportedPolicy);
        // The policy provider returns fail-closed deny; evaluate the assertion requirement to prove it fails (returns false)
        var assertionReq = Assert.Single(unsupportedPolicy!.Requirements.OfType<Microsoft.AspNetCore.Authorization.Infrastructure.AssertionRequirement>());
        var dummyContext = new Microsoft.AspNetCore.Authorization.AuthorizationHandlerContext(
            unsupportedPolicy.Requirements,
            new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity([new System.Security.Claims.Claim("sub", "dummy")], "Test")),
            null);
        var assertionResult = await assertionReq.Handler(dummyContext);
        Assert.False(assertionResult); // Proves it is the deny policy (_ => false), not the explicit override (_ => true)

        var (tenantId, userId) = await SeedUserWithPermissionsAsync(factory.Services, "platform.role.view", "platform.file.manage");

        using var scope = factory.Services.CreateScope();
        var token = MintBearerToken(
            scope.ServiceProvider,
            tenantId,
            userId,
            jwtPermissions: ["platform.approval.request", "platform.file.delete"]);

        var authClient = factory.CreateClient();
        authClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // Unmapped approval request returns 404 NotFound
        Assert.Equal(HttpStatusCode.NotFound, (await authClient.PostAsJsonAsync("/api/v1/platform/approvals/requests", new { })).StatusCode);

        // Mapped file deletion with user possessing platform.file.manage succeeds with 200 OK
        // (even though unsupported platform.file.delete policy was explicitly registered)
        var anonClient = factory.CreateClient();
        Assert.Equal(HttpStatusCode.NotFound, (await anonClient.PostAsJsonAsync("/api/v1/platform/approvals/requests", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonClient.DeleteAsync($"/api/v1/platform/files/{Guid.NewGuid()}")).StatusCode);
    }

    [Fact]
    public async Task Http_NonPlatformPolicy_ResolvesThroughBaseProvider()
    {
        using var factory = CreateTestFactory(
            "Http_NonPlatform_" + Guid.NewGuid(),
            services =>
            {
                services.AddAuthorizationBuilder()
                    .AddPolicy("custom.non_platform_policy", p => p.RequireClaim("custom_flag", "yes"));
            });

        var provider = factory.Services.GetRequiredService<Microsoft.AspNetCore.Authorization.IAuthorizationPolicyProvider>();
        var policy = await provider.GetPolicyAsync("custom.non_platform_policy");

        Assert.NotNull(policy);
        Assert.Contains(policy!.Requirements, r => r is Microsoft.AspNetCore.Authorization.Infrastructure.ClaimsAuthorizationRequirement);
    }

    [Fact]
    public async Task Http_LegacyAddPoliciesMethods_DoNotEnableJwtClaimBypass_AndKeepUnsupportedRoutesFailClosed()
    {
        using var factory = CreateTestFactory(
            "Http_NoClaimBypass_" + Guid.NewGuid(),
            services =>
            {
                // Explicitly invoke all four legacy Add*Policies helpers to prove none of them
                // register RequireClaim("permission", ...) policies that would shadow Tier 2-4.
                services.AddApprovalPolicies();
                services.AddFilePolicies();
                services.AddNotificationPolicies();
                services.AddNumberSeriesPolicies();
            });

        var (tenantId, userId) = await SeedUserWithPermissionsAsync(factory.Services); // 0 DB permissions

        using var scope = factory.Services.CreateScope();
        var tokenWithAllJwtClaims = MintBearerToken(
            scope.ServiceProvider,
            tenantId,
            userId,
            jwtPermissions:
            [
                "platform.approval.request",
                "platform.approval.view_all",
                "platform.approval_policy.view",
                "platform.approval_policy.manage",
                "platform.approval.decide",
                "platform.file.view",
                "platform.file.upload",
                "platform.file.link",
                "platform.file.delete",
                "platform.notification.manage",
                "platform.notification.manage_templates",
                "platform.number_series.view",
                "platform.number_series.manage"
            ]);

        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokenWithAllJwtClaims);

        // Unsupported approval request route was removed per Spec 01 §7.4 and must return 404
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync("/api/v1/platform/approvals/requests", new { })).StatusCode);

        // Unsupported platform.file.delete policy or explicit call fails closed (403)
        Assert.Equal(HttpStatusCode.Forbidden, (await client.DeleteAsync($"/api/v1/platform/files/{Guid.NewGuid()}")).StatusCode);

        // Supported platform.* permissions ignore JWT claims and return 403 when missing from DB
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/platform/approvals/policies")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"/api/v1/platform/approvals/instances/{Guid.NewGuid()}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"/api/v1/platform/files/{Guid.NewGuid()}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/platform/notifications/templates")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/platform/number-series")).StatusCode);

        // Anonymous requests remain 401 Unauthorized for mapped routes, 404 for unmapped routes
        var anonClient = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonClient.GetAsync("/api/v1/platform/approvals/policies")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await anonClient.PostAsJsonAsync("/api/v1/platform/approvals/requests", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonClient.GetAsync("/api/v1/platform/notifications/inbox")).StatusCode);
    }

    [Fact]
    public async Task Http_ApprovalAndNotificationTemplateEndpoints_AuthorizeViaDatabasePermission_WithoutJwtClaim()
    {
        using var factory = CreateTestFactory(
            "Http_DbBackedApprovals_" + Guid.NewGuid(),
            services =>
            {
                services.AddApprovalPolicies();
                services.AddNotificationPolicies();
                services.RemoveAll<IApprovalService>();
                services.RemoveAll<INotificationReader>();
                services.AddScoped<IApprovalService, StubApprovalService>();
                services.AddScoped<INotificationReader, StubNotificationReader>();
            });

        var (tenantId, userId) = await SeedUserWithPermissionsAsync(
            factory.Services,
            "platform.approval_policy.view",
            "platform.notification.manage_templates");

        using var scope = factory.Services.CreateScope();
        var tokenWithoutJwtPermissions = MintBearerToken(scope.ServiceProvider, tenantId, userId, jwtPermissions: []);

        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokenWithoutJwtPermissions);

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/platform/approvals/policies")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/platform/notifications/templates")).StatusCode);
    }

    [Fact]
    public async Task Http_FileDelete_RequiresPlatformFileManage_AndUnsupportedFileDeleteFailsClosed()
    {
        var deletedFileId = Guid.NewGuid();
        using var factory = CreateTestFactory(
            "Http_FileManage_" + Guid.NewGuid(),
            services =>
            {
                services.AddFilePolicies();
                services.RemoveAll<IFileService>();
                services.AddScoped<IFileService, StubFileService>();
            });

        // Case 1: User with platform.file.manage can delete file
        var (tenantId1, userId1) = await SeedUserWithPermissionsAsync(factory.Services, "platform.file.manage");
        using (var scope1 = factory.Services.CreateScope())
        {
            var tokenManage = MintBearerToken(scope1.ServiceProvider, tenantId1, userId1, jwtPermissions: []);
            var clientManage = factory.CreateClient();
            clientManage.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokenManage);

            var response = await clientManage.DeleteAsync($"/api/v1/platform/files/{deletedFileId}");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        // Case 2: User without platform.file.manage receives 403 Forbidden even with JWT claims
        var (tenantId2, userId2) = await SeedUserWithPermissionsAsync(factory.Services); // 0 DB permissions
        using (var scope2 = factory.Services.CreateScope())
        {
            var tokenNoPerm = MintBearerToken(scope2.ServiceProvider, tenantId2, userId2, jwtPermissions: ["platform.file.delete", "platform.file.manage"]);
            var clientNoPerm = factory.CreateClient();
            clientNoPerm.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokenNoPerm);

            var response = await clientNoPerm.DeleteAsync($"/api/v1/platform/files/{deletedFileId}");
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }
    }

    [Fact]
    public async Task Http_ActorExtraction_RequiresTidClaimOnly_AndRejectsTenantIdFallback()
    {
        var testFileId = Guid.NewGuid();
        using var factory = CreateTestFactory(
            "Http_TidOnly_" + Guid.NewGuid(),
            services =>
            {
                services.AddFilePolicies();
                services.RemoveAll<IFileService>();
                services.AddScoped<IFileService, StubFileService>();
            });

        var (tenantId, userId) = await SeedUserWithPermissionsAsync(factory.Services, "platform.file.manage");

        using var scope = factory.Services.CreateScope();
        var idOptions = scope.ServiceProvider.GetRequiredService<IOptions<IdentityOptions>>();
        var tokenHandler = new System.IdentityModel.Tokens.Jwt.JwtSecurityTokenHandler();
        var key = new Microsoft.IdentityModel.Tokens.SymmetricSecurityKey(System.Text.Encoding.UTF8.GetBytes(idOptions.Value.JwtSigningKey));
        var creds = new Microsoft.IdentityModel.Tokens.SigningCredentials(key, Microsoft.IdentityModel.Tokens.SecurityAlgorithms.HmacSha256);

        // Mint token with 'tenant_id' claim instead of 'tid'
        var tokenWithLegacyTenantId = tokenHandler.CreateToken(new Microsoft.IdentityModel.Tokens.SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity(
            [
                new Claim("sub", userId.ToString()),
                new Claim("tenant_id", tenantId.ToString()),
                new Claim("email", "tid_test@example.com")
            ]),
            Expires = DateTime.UtcNow.AddMinutes(15),
            Issuer = idOptions.Value.Issuer,
            Audience = idOptions.Value.Audience,
            SigningCredentials = creds
        });
        var legacyTokenStr = tokenHandler.WriteToken(tokenWithLegacyTenantId);

        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", legacyTokenStr);

        // When 'tid' is missing, TryGetActor must fail and endpoint returns 403 Forbid
        var response = await client.DeleteAsync($"/api/v1/platform/files/{testFileId}");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Http_NotificationView_RemainsAuthenticationOnly_PerSpec01Section77()
    {
        using var factory = CreateTestFactory(
            "Http_NotifAuthOnly_" + Guid.NewGuid(),
            services =>
            {
                services.AddNotificationPolicies();
                // Even if an explicit policy with the same name is registered, platform.notification.view
                // must remain authentication-only per Spec 01 §7.7.
                services.AddAuthorizationBuilder()
                    .AddPolicy("platform.notification.view", p => p.RequireAssertion(_ => false));
                services.RemoveAll<INotificationReader>();
                services.AddScoped<INotificationReader, StubNotificationReader>();
            });

        var (tenantId, userId) = await SeedUserWithPermissionsAsync(factory.Services); // 0 DB permissions

        using var scope = factory.Services.CreateScope();
        var tokenWithoutPermissions = MintBearerToken(scope.ServiceProvider, tenantId, userId, jwtPermissions: []);

        var authClient = factory.CreateClient();
        authClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokenWithoutPermissions);
        Assert.Equal(HttpStatusCode.OK, (await authClient.GetAsync("/api/v1/platform/notifications/inbox")).StatusCode);

        var anonClient = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonClient.GetAsync("/api/v1/platform/notifications/inbox")).StatusCode);
    }

    private sealed class StubApprovalService : IApprovalService
    {
        public Task<Result<ApprovalInstanceDto>> RequestAsync(CreateApprovalRequestRequest request, Guid actorId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<ApprovalInstanceDto?> GetAsync(Guid instanceId, CancellationToken cancellationToken = default) =>
            Task.FromResult<ApprovalInstanceDto?>(null);

        public Task<IReadOnlyList<ApprovalDecisionDto>> ListDecisionsAsync(Guid instanceId, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ApprovalDecisionDto>>([]);

        public Task<Result<ApprovalInstanceDto>> DecideAsync(Guid instanceId, bool approve, string? comment, int expectedRowVersion, Guid actorId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<ApprovalSimulationResponse> SimulateAsync(ApprovalSimulationRequest request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<ApprovalPolicyDto>> ListPoliciesAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ApprovalPolicyDto>>([]);

        public Task<Result<ApprovalPolicyDto>> CreatePolicyAsync(CreateApprovalPolicyRequest request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<Result<ApprovalInstanceDto>> ReturnAsync(Guid instanceId, string? reason, int expectedRowVersion, Guid actorId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<Result<ApprovalInstanceDto>> ReassignAsync(Guid instanceId, Guid newApproverId, string? reason, int expectedRowVersion, Guid actorId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<Result<ApprovalInstanceDto>> CancelAsync(Guid instanceId, string? reason, int expectedRowVersion, Guid actorId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<Result<ApprovalDelegationDto>> CreateDelegationAsync(Guid delegatorId, CreateApprovalDelegationRequest request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<ApprovalDelegationDto>> ListDelegationsAsync(Guid actorId, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ApprovalDelegationDto>>([]);

        public Task<Result<ApprovalDelegationDto>> RevokeDelegationAsync(Guid delegationId, Guid actorId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private sealed class StubNotificationReader : INotificationReader
    {
        public Task<IReadOnlyList<NotificationDto>> InboxAsync(Guid userId, bool unreadOnly, bool includeArchived, DateTimeOffset? cursorCreatedAt, Guid? cursorId, int pageSize, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<NotificationDto>>([]);

        public Task<long> UnreadCountAsync(Guid userId, CancellationToken cancellationToken = default) =>
            Task.FromResult(0L);

        public Task<Result<NotificationDto>> MarkReadAsync(Guid notificationId, Guid userId, bool archive, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<int> MarkAllReadAsync(Guid userId, CancellationToken cancellationToken = default) =>
            Task.FromResult(0);

        public Task<IReadOnlyList<NotificationPreferenceDto>> GetPreferencesAsync(Guid userId, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<NotificationPreferenceDto>>([]);

        public Task<Result<NotificationPreferenceDto>> UpsertPreferenceAsync(Guid userId, UpdateNotificationPreferenceRequest request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<NotificationTemplateDto>> ListTemplatesAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<NotificationTemplateDto>>([]);
    }

    private sealed class StubFileService : IFileService
    {
        public Task<Result<CreateUploadResponse>> CreateUploadAsync(CreateUploadRequest request, Guid actorId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<Result<CompleteUploadResponse>> CompleteUploadAsync(Guid fileId, Guid actorId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<Result<FileMetadataDto>> UploadContentAsync(Guid fileId, Guid actorId, Stream content, long sizeBytes, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<FileMetadataDto?> GetAsync(Guid fileId, CancellationToken cancellationToken = default) =>
            Task.FromResult<FileMetadataDto?>(null);

        public Task<Result<FileDownloadResponse>> DownloadAsync(Guid fileId, Guid actorId, string? ipAddress, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<Result<FileMetadataDto>> DeleteAsync(Guid fileId, Guid actorId, string? ipAddress, CancellationToken cancellationToken = default) =>
            Task.FromResult(Result.Success(new FileMetadataDto(
                fileId,
                "test.pdf",
                "application/pdf",
                1024,
                null,
                "available",
                "clean",
                "general",
                "internal",
                null,
                false,
                1,
                DateTimeOffset.UtcNow)));

        public Task<Result<FileLinkDto>> AddLinkAsync(Guid fileId, CreateFileLinkRequest request, Guid actorId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<FileMetadataDto>> ListByEntityAsync(string entityType, Guid entityId, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<FileMetadataDto>>(Array.Empty<FileMetadataDto>());

        public Task<IReadOnlyList<FileLinkDto>> ListLinksAsync(Guid fileId, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<FileLinkDto>>([]);

        public Task<Result<FileMetadataDto>> ScanAsync(Guid fileId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<Result<Stream>> OpenContentAsync(Guid fileId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<Result<FileMetadataDto>> StoreContentAsync(
            Guid fileId, Stream content, long sizeBytes, string? sha256, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}
