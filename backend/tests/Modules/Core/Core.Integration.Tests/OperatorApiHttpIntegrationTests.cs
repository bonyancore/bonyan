using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Construction.Core.Infrastructure.Persistence;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts;
using Construction.Platform.Contracts.Entitlements;
using Construction.Platform.Contracts.Operators;
using Construction.Platform.Core.Application.Operators;
using Construction.Platform.Core.Domain.Operators;
using Construction.Platform.Core.Domain.Tenancy;
using Construction.Platform.Infrastructure.Identity;
using Construction.Platform.Infrastructure.Operators;
using Construction.Platform.Infrastructure.Persistence;
using Construction.Procurement.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;

namespace Construction.Core.Integration.Tests;

public sealed class OperatorApiHttpIntegrationTests : IAsyncLifetime
{
    private const string AppPassword = "app_dev_pw";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private sealed class MutableUsageMeterReader : IUsageMeterReader
    {
        public UsageVerificationResult NextResult { get; set; } = UsageVerificationResult.Unavailable();

        public Task<UsageVerificationResult> VerifyPlanLimitsAsync(
            Guid tenantId,
            IReadOnlyDictionary<string, decimal> targetLimits,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(NextResult);
    }

    private PostgreSqlContainer? _container;
    private string _adminConnStr = default!;
    private string _appConnStr = default!;

    public async Task InitializeAsync()
    {
        _container = new PostgreSqlBuilder("postgres:17-alpine")
            .WithDatabase("bonyan_plt111_http")
            .WithUsername("postgres")
            .WithPassword("postgres")
            .Build();

        await _container.StartAsync();
        _adminConnStr = _container.GetConnectionString();

        await using (var conn = new NpgsqlConnection(_adminConnStr))
        {
            await conn.OpenAsync();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = $"""
                CREATE EXTENSION IF NOT EXISTS citext SCHEMA public;
                DO $$
                BEGIN
                    IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = 'app') THEN
                        CREATE ROLE app LOGIN PASSWORD '{AppPassword}' NOSUPERUSER NOBYPASSRLS;
                    END IF;
                END $$;
                GRANT CONNECT ON DATABASE bonyan_plt111_http TO app;
                CREATE SCHEMA IF NOT EXISTS platform;
                CREATE SCHEMA IF NOT EXISTS core;
                CREATE SCHEMA IF NOT EXISTS procurement;
                GRANT USAGE ON SCHEMA platform, core, procurement TO app;
                """;
            await cmd.ExecuteNonQueryAsync();
            NpgsqlConnection.ClearPool(conn);
        }

        _appConnStr = new NpgsqlConnectionStringBuilder(_adminConnStr)
        {
            Username = "app",
            Password = AppPassword
        }.ConnectionString;

        var platformOpts = new DbContextOptionsBuilder<PlatformDbContext>()
            .UseNpgsql(_adminConnStr, n => n.MigrationsHistoryTable("__ef_migrations_history", PlatformDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .Options;
        await using (var pCtx = new PlatformDbContext(platformOpts, new Construction.Persistence.Tenancy.SettableTenantContext()))
        {
            await pCtx.Database.MigrateAsync();
        }

        var coreOpts = new DbContextOptionsBuilder<CoreDbContext>()
            .UseNpgsql(_adminConnStr, n => n.MigrationsHistoryTable("__ef_migrations_history", CoreDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .Options;
        await using (var cCtx = new CoreDbContext(coreOpts, new Construction.Persistence.Tenancy.SettableTenantContext()))
        {
            await cCtx.Database.MigrateAsync();
        }

        var procOpts = new DbContextOptionsBuilder<ProcurementDbContext>()
            .UseNpgsql(_adminConnStr, n => n.MigrationsHistoryTable("__ef_migrations_history", ProcurementDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .Options;
        await using (var prCtx = new ProcurementDbContext(procOpts, new Construction.Persistence.Tenancy.SettableTenantContext()))
        {
            await prCtx.Database.MigrateAsync();
        }

        await using (var conn = new NpgsqlConnection(_adminConnStr))
        {
            await conn.OpenAsync();
            await using var grantCmd = conn.CreateCommand();
            grantCmd.CommandText = """
                GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA platform, core, procurement TO app;
                REVOKE INSERT, UPDATE, DELETE ON TABLE platform.section_catalog, platform.module_catalog FROM app;
                REVOKE DELETE ON TABLE platform.tenant_module_entitlements FROM app;
                REVOKE UPDATE, DELETE ON TABLE platform.entitlement_history FROM app;
                GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA platform, core, procurement TO app;
                """;
            await grantCmd.ExecuteNonQueryAsync();
        }
    }

    public async Task DisposeAsync()
    {
        if (_container is not null)
        {
            await _container.DisposeAsync();
        }
    }

    private WebApplicationFactory<Program> CreateFactory(MutableUsageMeterReader? usageReader = null) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:Default"] = _appConnStr,
                    ["OperatorBootstrap:Email"] = "super@bonyan.example",
                    ["OperatorBootstrap:InitialPassword"] = "SuperSecretPass123!"
                });
            });

            if (usageReader is not null)
            {
                builder.ConfigureServices(services =>
                {
                    services.RemoveAll<IUsageMeterReader>();
                    services.AddSingleton<IUsageMeterReader>(usageReader);
                });
            }
        });

    [Fact]
    public async Task Operator_Auth_Security_PublicPlans_Provisioning_And_TwoPhaseDowngrade_Work_EndToEnd()
    {
        var usageStub = new MutableUsageMeterReader();
        await using var factory = CreateFactory(usageStub);
        using var client = factory.CreateClient();

        // 1. Public plans endpoint is anonymous and returns starter/growth/enterprise ordered by tier_rank
        var publicPlansResp = await client.GetAsync("/api/v1/platform/plans");
        Assert.Equal(HttpStatusCode.OK, publicPlansResp.StatusCode);
        var publicPlans = await publicPlansResp.Content.ReadFromJsonAsync<List<PublicPlanDto>>(JsonOptions);
        Assert.NotNull(publicPlans);
        Assert.Equal(["starter", "growth", "enterprise"], publicPlans!.Select(p => p.Code).ToArray());

        // 2. DevHeader bypass is rejected on /operator/v1/* (must return 401)
        using (var devReq = new HttpRequestMessage(HttpMethod.Get, "/operator/v1/tenants"))
        {
            devReq.Headers.Add("X-Dev-TenantId", Guid.NewGuid().ToString());
            devReq.Headers.Add("X-Dev-UserId", Guid.NewGuid().ToString());
            var devResp = await client.SendAsync(devReq);
            Assert.Equal(HttpStatusCode.Unauthorized, devResp.StatusCode);
        }

        // 3. Enroll + Activate MFA for bootstrapped super_admin, then Login
        var enrollResp = await client.PostAsJsonAsync(
            "/operator/v1/auth/mfa/enroll",
            new OperatorMfaEnrollRequest("super@bonyan.example", "SuperSecretPass123!"));
        Assert.Equal(HttpStatusCode.OK, enrollResp.StatusCode);
        var enrolled = await enrollResp.Content.ReadFromJsonAsync<OperatorMfaEnrollResponse>(JsonOptions);
        Assert.NotNull(enrolled);

        // Read encrypted secret and compute valid TOTP
        byte[] secretBytes;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();
            var op = await db.OperatorUsers.AsNoTracking().FirstAsync(o => o.Id == enrolled!.OperatorId);
            var key = new OperatorMfaOptions().ResolveAes256Key(scope.ServiceProvider.GetRequiredService<IHostEnvironment>());
            secretBytes = TotpService.DecryptSecret(op.MfaSecretEnc!, key);
        }

        var step = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30;
        var activateCode = TotpService.ComputeTotp(secretBytes, step);
        var activateResp = await client.PostAsJsonAsync(
            "/operator/v1/auth/mfa/activate",
            new OperatorMfaActivateRequest("super@bonyan.example", "SuperSecretPass123!", activateCode));
        Assert.Equal(HttpStatusCode.NoContent, activateResp.StatusCode);

        // Use step + 1 for login (to avoid replay of activateCode's step)
        var loginCode = TotpService.ComputeTotp(secretBytes, step + 1);
        var loginResp = await client.PostAsJsonAsync(
            "/operator/v1/auth/login",
            new OperatorLoginRequest("super@bonyan.example", "SuperSecretPass123!", loginCode));
        Assert.Equal(HttpStatusCode.OK, loginResp.StatusCode);
        var loginBody = await loginResp.Content.ReadFromJsonAsync<OperatorLoginResponse>(JsonOptions);
        Assert.NotNull(loginBody);
        var superToken = loginBody!.AccessToken;

        // 4. Create hidden plan (is_available_for_new_subscriptions = false) -> excluded from /api/v1/platform/plans
        using (var createPlanReq = new HttpRequestMessage(HttpMethod.Post, "/operator/v1/plans"))
        {
            createPlanReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", superToken);
            createPlanReq.Headers.Add("Idempotency-Key", "create-hidden-plan-001");
            createPlanReq.Content = JsonContent.Create(new CreatePlanRequest(
                "vip-legacy", "قديم", "VIP Legacy", 4, false, [new PlanModuleInput("planning", true)]));
            var createPlanResp = await client.SendAsync(createPlanReq);
            var createPlanBody = await createPlanResp.Content.ReadAsStringAsync();
            Assert.True(createPlanResp.StatusCode == HttpStatusCode.Created, $"Expected 201 Created, got {(int)createPlanResp.StatusCode}: {createPlanBody}");
        }

        var publicAfter = await client.GetFromJsonAsync<List<PublicPlanDto>>("/api/v1/platform/plans", JsonOptions);
        Assert.DoesNotContain(publicAfter!, p => p.Code == "vip-legacy");

        // 5. Missing Idempotency-Key on POST /operator/v1/tenants -> 400
        using (var missingIdemReq = new HttpRequestMessage(HttpMethod.Post, "/operator/v1/tenants"))
        {
            missingIdemReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", superToken);
            missingIdemReq.Content = JsonContent.Create(new CreateTenantRequest("beta-co", "بيتا", "Beta", "growth", "admin@beta.example"));
            var missingIdemResp = await client.SendAsync(missingIdemReq);
            Assert.Equal(HttpStatusCode.BadRequest, missingIdemResp.StatusCode);
        }

        // 6. Create tenant with Idempotency-Key + replay
        Guid createdTenantId;
        using (var createReq = new HttpRequestMessage(HttpMethod.Post, "/operator/v1/tenants"))
        {
            createReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", superToken);
            createReq.Headers.Add("Idempotency-Key", "create-tenant-beta-001");
            createReq.Content = JsonContent.Create(new CreateTenantRequest("beta-co", "بيتا", "Beta", "growth", "admin@beta.example"));
            var createResp = await client.SendAsync(createReq);
            Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);
            var created = await createResp.Content.ReadFromJsonAsync<CreateTenantResponse>(JsonOptions);
            createdTenantId = created!.TenantId;
        }

        using (var replayReq = new HttpRequestMessage(HttpMethod.Post, "/operator/v1/tenants"))
        {
            replayReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", superToken);
            replayReq.Headers.Add("Idempotency-Key", "create-tenant-beta-001");
            replayReq.Content = JsonContent.Create(new CreateTenantRequest("beta-co", "بيتا", "Beta", "growth", "admin@beta.example"));
            var replayResp = await client.SendAsync(replayReq);
            Assert.Equal(HttpStatusCode.Created, replayResp.StatusCode);
            Assert.True(replayResp.Headers.Contains(Construction.Web.Idempotency.IdempotencyMiddleware.ReplayHeaderName));
        }

        // 7. Tenant JWT cannot call /operator/v1/* (must return 401), and provisioning tenant is blocked on /api/v1/* (403)
        var provTenantId = Ids.New();
        var provUserId = Ids.New();
        string provTenantJwt;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();
            db.Tenants.Add(Tenant.Create(provTenantId, "prov-only", "قيد", "Prov Only", "starter", "EGP", "Africa/Cairo", "ar", "EG"));
            await db.SaveChangesAsync();

            var tokenSvc = scope.ServiceProvider.GetRequiredService<Construction.Platform.Core.Domain.Identity.ITokenService>();
            provTenantJwt = tokenSvc.GenerateAccessToken(
                Construction.Kernel.Identity.UserId.From(provUserId),
                TenantId.From(provTenantId),
                "prov@example.com",
                ["tenant_admin"],
                ["platform.entitlement.read"]);
        }

        using (var tenantToOpReq = new HttpRequestMessage(HttpMethod.Get, "/operator/v1/tenants"))
        {
            tenantToOpReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", provTenantJwt);
            var tenantToOpResp = await client.SendAsync(tenantToOpReq);
            Assert.True(tenantToOpResp.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden);
        }

        using (var provToApiReq = new HttpRequestMessage(HttpMethod.Get, "/api/v1/platform/entitlements/me"))
        {
            provToApiReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", provTenantJwt);
            var provToApiResp = await client.SendAsync(provToApiReq);
            Assert.Equal(HttpStatusCode.Forbidden, provToApiResp.StatusCode);
        }

        // 8. Two-phase downgrade over HTTP
        usageStub.NextResult = UsageVerificationResult.Compatible();
        Guid reviewId;
        using (var p1Req = new HttpRequestMessage(HttpMethod.Post, $"/operator/v1/tenants/{createdTenantId}/plan"))
        {
            p1Req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", superToken);
            p1Req.Headers.Add("Idempotency-Key", "downgrade-p1-001");
            p1Req.Content = JsonContent.Create(new ChangeTenantPlanRequest("starter", "HTTP two-phase test"));
            var p1Resp = await client.SendAsync(p1Req);
            Assert.Equal(HttpStatusCode.Accepted, p1Resp.StatusCode);
            var p1Body = await p1Resp.Content.ReadFromJsonAsync<ChangeTenantPlanResponse>(JsonOptions);
            Assert.False(p1Body!.Applied);
            reviewId = p1Body.ReviewId!.Value;
        }

        using (var p2Req = new HttpRequestMessage(HttpMethod.Post, $"/operator/v1/tenants/{createdTenantId}/plan/confirm-downgrade"))
        {
            p2Req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", superToken);
            p2Req.Headers.Add("Idempotency-Key", "downgrade-p2-001");
            p2Req.Content = JsonContent.Create(new ConfirmPlanDowngradeRequest(reviewId, "Confirm downgrade"));
            var p2Resp = await client.SendAsync(p2Req);
            Assert.Equal(HttpStatusCode.OK, p2Resp.StatusCode);
            var p2Body = await p2Resp.Content.ReadFromJsonAsync<ChangeTenantPlanResponse>(JsonOptions);
            Assert.True(p2Body!.Applied);
            Assert.Equal("starter", p2Body.TargetPlanCode);
        }
    }

    [Fact]
    public async Task OperatorEndpoints_RemainingRoutes_RoleBoundaries_MfaLogin_AndDowngradeEdgeCases()
    {
        var usageReader = new MutableUsageMeterReader
        {
            NextResult = UsageVerificationResult.Unavailable()
        };

        await using var factory = CreateFactory(usageReader);
        using var client = factory.CreateClient();

        // 1. Login before MFA activation returns 403 platform.operator_mfa_not_enrolled
        var preMfaLoginResp = await client.PostAsJsonAsync(
            "/operator/v1/auth/login",
            new OperatorLoginRequest("super@bonyan.example", "SuperSecretPass123!", "000000"));
        Assert.Equal(HttpStatusCode.Forbidden, preMfaLoginResp.StatusCode);
        var preMfaBody = await preMfaLoginResp.Content.ReadAsStringAsync();
        Assert.Contains("platform.operator_mfa_not_enrolled", preMfaBody);

        // Helper to enroll, activate, and log in an operator
        async Task<string> EnrollActivateAndLoginAsync(string email, string password)
        {
            var enrollResp = await client.PostAsJsonAsync(
                "/operator/v1/auth/mfa/enroll",
                new OperatorMfaEnrollRequest(email, password));
            Assert.Equal(HttpStatusCode.OK, enrollResp.StatusCode);
            var enrollBody = (await enrollResp.Content.ReadFromJsonAsync<OperatorMfaEnrollResponse>(JsonOptions))!;

            byte[] secretBytes;
            using (var secretScope = factory.Services.CreateScope())
            {
                var db2 = secretScope.ServiceProvider.GetRequiredService<PlatformDbContext>();
                var op = await db2.OperatorUsers.AsNoTracking().FirstAsync(o => o.Id == enrollBody.OperatorId);
                var key = new OperatorMfaOptions().ResolveAes256Key(secretScope.ServiceProvider.GetRequiredService<IHostEnvironment>());
                secretBytes = TotpService.DecryptSecret(op.MfaSecretEnc!, key);
            }

            var step = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30;
            var activateCode = TotpService.ComputeTotp(secretBytes, step);
            var actResp = await client.PostAsJsonAsync(
                "/operator/v1/auth/mfa/activate",
                new OperatorMfaActivateRequest(email, password, activateCode));
            Assert.Equal(HttpStatusCode.NoContent, actResp.StatusCode);

            var loginCode = TotpService.ComputeTotp(secretBytes, step + 1);
            var loginResp = await client.PostAsJsonAsync(
                "/operator/v1/auth/login",
                new OperatorLoginRequest(email, password, loginCode));
            Assert.Equal(HttpStatusCode.OK, loginResp.StatusCode);
            var loginBody = (await loginResp.Content.ReadFromJsonAsync<OperatorLoginResponse>(JsonOptions))!;
            return loginBody.AccessToken;
        }

        var superToken = await EnrollActivateAndLoginAsync("super@bonyan.example", "SuperSecretPass123!");

        // Seed operator_support and operator_sales operators
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();
            var hasher = scope.ServiceProvider.GetRequiredService<Construction.Platform.Core.Domain.Identity.IPasswordHasher>();
            var now = DateTimeOffset.UtcNow;

            var supportOp = OperatorUser.Create(Guid.NewGuid(), "support@bonyan.example", "دعم", "Support Op", hasher.HashPassword("SupportPass123!"), now);
            var salesOp = OperatorUser.Create(Guid.NewGuid(), "sales@bonyan.example", "مبيعات", "Sales Op", hasher.HashPassword("SalesPass123!"), now);
            db.OperatorUsers.AddRange(supportOp, salesOp);
            db.OperatorRoleAssignments.AddRange(
                OperatorRoleAssignment.Create(supportOp.Id, "operator_support", now),
                OperatorRoleAssignment.Create(salesOp.Id, "operator_sales", now));
            await db.SaveChangesAsync();
        }

        var supportToken = await EnrollActivateAndLoginAsync("support@bonyan.example", "SupportPass123!");
        var salesToken = await EnrollActivateAndLoginAsync("sales@bonyan.example", "SalesPass123!");

        // 2. GET /operator/v1/catalog -> 200
        using (var catReq = new HttpRequestMessage(HttpMethod.Get, "/operator/v1/catalog"))
        {
            catReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", superToken);
            var catResp = await client.SendAsync(catReq);
            Assert.Equal(HttpStatusCode.OK, catResp.StatusCode);
            var catBody = await catResp.Content.ReadFromJsonAsync<OperatorCatalogDto>(JsonOptions);
            Assert.NotNull(catBody);
            Assert.NotEmpty(catBody.Sections);
            Assert.NotEmpty(catBody.Modules);
        }

        // 3. GET /operator/v1/plans -> 200
        using (var plansReq = new HttpRequestMessage(HttpMethod.Get, "/operator/v1/plans"))
        {
            plansReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", superToken);
            var plansResp = await client.SendAsync(plansReq);
            Assert.Equal(HttpStatusCode.OK, plansResp.StatusCode);
            var plans = await plansResp.Content.ReadFromJsonAsync<List<PlanDto>>(JsonOptions);
            Assert.NotNull(plans);
            Assert.Contains(plans, p => p.Code == "starter");
            Assert.Contains(plans, p => p.Code == "growth");
        }

        // 4. PATCH /operator/v1/plans/{code} -> 400 (no key), 403 (support), 404 (missing), 422 (bad module), 200 (valid)
        var patchBody = new UpdatePlanRequest(
            "أساسي محدث",
            "Starter Updated",
            1,
            true,
            [
                new PlanModuleInput("platform", true, new Dictionary<string, decimal> { ["max_users"] = 10 }),
                new PlanModuleInput("core", true, new Dictionary<string, decimal> { ["max_projects"] = 5 })
            ]);

        using (var noKeyPatch = new HttpRequestMessage(HttpMethod.Patch, "/operator/v1/plans/starter"))
        {
            noKeyPatch.Headers.Authorization = new AuthenticationHeaderValue("Bearer", superToken);
            noKeyPatch.Content = JsonContent.Create(patchBody);
            var resp = await client.SendAsync(noKeyPatch);
            Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
        }

        using (var supportPatch = new HttpRequestMessage(HttpMethod.Patch, "/operator/v1/plans/starter"))
        {
            supportPatch.Headers.Authorization = new AuthenticationHeaderValue("Bearer", supportToken);
            supportPatch.Headers.Add("Idempotency-Key", "patch-plan-support");
            supportPatch.Content = JsonContent.Create(patchBody);
            var resp = await client.SendAsync(supportPatch);
            Assert.Equal(HttpStatusCode.Forbidden, resp.StatusCode);
        }

        using (var notFoundPatch = new HttpRequestMessage(HttpMethod.Patch, "/operator/v1/plans/nonexistent"))
        {
            notFoundPatch.Headers.Authorization = new AuthenticationHeaderValue("Bearer", superToken);
            notFoundPatch.Headers.Add("Idempotency-Key", "patch-plan-404");
            notFoundPatch.Content = JsonContent.Create(patchBody);
            var resp = await client.SendAsync(notFoundPatch);
            Assert.Equal(HttpStatusCode.NotFound, resp.StatusCode);
        }

        using (var badModPatch = new HttpRequestMessage(HttpMethod.Patch, "/operator/v1/plans/starter"))
        {
            badModPatch.Headers.Authorization = new AuthenticationHeaderValue("Bearer", superToken);
            badModPatch.Headers.Add("Idempotency-Key", "patch-plan-422");
            badModPatch.Content = JsonContent.Create(patchBody with
            {
                Modules = [new PlanModuleInput("unknown_module_xyz", true)]
            });
            var resp = await client.SendAsync(badModPatch);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, resp.StatusCode);
        }

        using (var okPatch = new HttpRequestMessage(HttpMethod.Patch, "/operator/v1/plans/starter"))
        {
            okPatch.Headers.Authorization = new AuthenticationHeaderValue("Bearer", superToken);
            okPatch.Headers.Add("Idempotency-Key", "patch-plan-200");
            okPatch.Content = JsonContent.Create(patchBody);
            var resp = await client.SendAsync(okPatch);
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            var updated = await resp.Content.ReadFromJsonAsync<PlanDto>(JsonOptions);
            Assert.Equal("Starter Updated", updated!.NameEn);
        }

        // 5. Create tenant, then test GET /tenants and GET /tenants/{id} (200 & 404)
        Guid activeTenantId;
        using (var createReq = new HttpRequestMessage(HttpMethod.Post, "/operator/v1/tenants"))
        {
            createReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", superToken);
            createReq.Headers.Add("Idempotency-Key", "create-tenant-p2-001");
            createReq.Content = JsonContent.Create(new CreateTenantRequest(
                "cov-" + Guid.NewGuid().ToString("N")[..8],
                "شركة التغطية",
                "Coverage Co",
                "growth",
                $"admin-{Guid.NewGuid():N}@cov.test",
                "مدير",
                "Admin"));
            var resp = await client.SendAsync(createReq);
            Assert.Equal(HttpStatusCode.Created, resp.StatusCode);
            activeTenantId = (await resp.Content.ReadFromJsonAsync<CreateTenantResponse>(JsonOptions))!.TenantId;
        }

        using (var listReq = new HttpRequestMessage(HttpMethod.Get, "/operator/v1/tenants"))
        {
            listReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", supportToken);
            var listResp = await client.SendAsync(listReq);
            Assert.Equal(HttpStatusCode.OK, listResp.StatusCode);
            var list = await listResp.Content.ReadFromJsonAsync<List<TenantSummaryDto>>(JsonOptions);
            Assert.Contains(list!, t => t.Id == activeTenantId);
        }

        using (var getReq = new HttpRequestMessage(HttpMethod.Get, $"/operator/v1/tenants/{activeTenantId}"))
        {
            getReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", supportToken);
            var getResp = await client.SendAsync(getReq);
            Assert.Equal(HttpStatusCode.OK, getResp.StatusCode);
            var detail = await getResp.Content.ReadFromJsonAsync<TenantDetailDto>(JsonOptions);
            Assert.Equal(activeTenantId, detail!.Id);
            Assert.NotEmpty(detail.Entitlements);
        }

        using (var get404Req = new HttpRequestMessage(HttpMethod.Get, $"/operator/v1/tenants/{Guid.NewGuid()}"))
        {
            get404Req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", superToken);
            var get404Resp = await client.SendAsync(get404Req);
            Assert.Equal(HttpStatusCode.NotFound, get404Resp.StatusCode);
        }

        // 6. POST /operator/v1/tenants/{id}/retry-provisioning -> 409 (active), 403 (support), 422 (missing email), 200 + replay
        using (var retryActive = new HttpRequestMessage(HttpMethod.Post, $"/operator/v1/tenants/{activeTenantId}/retry-provisioning"))
        {
            retryActive.Headers.Authorization = new AuthenticationHeaderValue("Bearer", superToken);
            retryActive.Headers.Add("Idempotency-Key", "retry-active-409");
            retryActive.Content = JsonContent.Create(new RetryProvisioningRequest());
            var resp = await client.SendAsync(retryActive);
            Assert.Equal(HttpStatusCode.Conflict, resp.StatusCode);
        }

        var stuckTenantId = Guid.NewGuid();
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();
            db.Tenants.Add(Tenant.Create(stuckTenantId, "stuck-" + stuckTenantId.ToString("N")[..8], "عالق", "Stuck Co", "starter"));
            await db.SaveChangesAsync();
        }

        using (var retrySupport = new HttpRequestMessage(HttpMethod.Post, $"/operator/v1/tenants/{stuckTenantId}/retry-provisioning"))
        {
            retrySupport.Headers.Authorization = new AuthenticationHeaderValue("Bearer", supportToken);
            retrySupport.Headers.Add("Idempotency-Key", "retry-support-403");
            retrySupport.Content = JsonContent.Create(new RetryProvisioningRequest("stuck-admin@cov.test"));
            var resp = await client.SendAsync(retrySupport);
            Assert.Equal(HttpStatusCode.Forbidden, resp.StatusCode);
        }

        using (var retry422 = new HttpRequestMessage(HttpMethod.Post, $"/operator/v1/tenants/{stuckTenantId}/retry-provisioning"))
        {
            retry422.Headers.Authorization = new AuthenticationHeaderValue("Bearer", superToken);
            retry422.Headers.Add("Idempotency-Key", "retry-422");
            retry422.Content = JsonContent.Create(new RetryProvisioningRequest());
            var resp = await client.SendAsync(retry422);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, resp.StatusCode);
        }

        var retryEmail = $"stuck-admin-{stuckTenantId:N}@cov.test";
        using (var retry200 = new HttpRequestMessage(HttpMethod.Post, $"/operator/v1/tenants/{stuckTenantId}/retry-provisioning"))
        {
            retry200.Headers.Authorization = new AuthenticationHeaderValue("Bearer", superToken);
            retry200.Headers.Add("Idempotency-Key", "retry-200-key");
            retry200.Content = JsonContent.Create(new RetryProvisioningRequest(retryEmail, "مدير", "Admin"));
            var resp = await client.SendAsync(retry200);
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            var body = await resp.Content.ReadFromJsonAsync<CreateTenantResponse>(JsonOptions);
            Assert.Equal("active", body!.Status);
            Assert.Equal(retryEmail, body.AdminEmail);
        }

        using (var retryReplay = new HttpRequestMessage(HttpMethod.Post, $"/operator/v1/tenants/{stuckTenantId}/retry-provisioning"))
        {
            retryReplay.Headers.Authorization = new AuthenticationHeaderValue("Bearer", superToken);
            retryReplay.Headers.Add("Idempotency-Key", "retry-200-key");
            retryReplay.Content = JsonContent.Create(new RetryProvisioningRequest(retryEmail, "مدير", "Admin"));
            var resp = await client.SendAsync(retryReplay);
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            Assert.True(resp.Headers.TryGetValues("Idempotent-Replay", out var vals) && vals.Contains("true"));
        }

        // 7. POST /operator/v1/tenants/{id}/entitlements -> 400 (no key), 403 (support), 404 (tenant), 422 (module), 200 (ok)
        var grantReqBody = new GrantTenantEntitlementRequest(
            "procurement",
            EntitlementSource.Manual,
            EntitlementStatus.Active,
            Reason: "HTTP test grant");

        using (var noKeyGrant = new HttpRequestMessage(HttpMethod.Post, $"/operator/v1/tenants/{activeTenantId}/entitlements"))
        {
            noKeyGrant.Headers.Authorization = new AuthenticationHeaderValue("Bearer", superToken);
            noKeyGrant.Content = JsonContent.Create(grantReqBody);
            Assert.Equal(HttpStatusCode.BadRequest, (await client.SendAsync(noKeyGrant)).StatusCode);
        }

        using (var supportGrant = new HttpRequestMessage(HttpMethod.Post, $"/operator/v1/tenants/{activeTenantId}/entitlements"))
        {
            supportGrant.Headers.Authorization = new AuthenticationHeaderValue("Bearer", supportToken);
            supportGrant.Headers.Add("Idempotency-Key", "grant-support-403");
            supportGrant.Content = JsonContent.Create(grantReqBody);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.SendAsync(supportGrant)).StatusCode);
        }

        using (var notFoundGrant = new HttpRequestMessage(HttpMethod.Post, $"/operator/v1/tenants/{Guid.NewGuid()}/entitlements"))
        {
            notFoundGrant.Headers.Authorization = new AuthenticationHeaderValue("Bearer", superToken);
            notFoundGrant.Headers.Add("Idempotency-Key", "grant-404");
            notFoundGrant.Content = JsonContent.Create(grantReqBody);
            Assert.Equal(HttpStatusCode.NotFound, (await client.SendAsync(notFoundGrant)).StatusCode);
        }

        using (var badModGrant = new HttpRequestMessage(HttpMethod.Post, $"/operator/v1/tenants/{activeTenantId}/entitlements"))
        {
            badModGrant.Headers.Authorization = new AuthenticationHeaderValue("Bearer", superToken);
            badModGrant.Headers.Add("Idempotency-Key", "grant-422");
            badModGrant.Content = JsonContent.Create(grantReqBody with { ModuleCode = "no_such_module" });
            Assert.Equal(HttpStatusCode.UnprocessableEntity, (await client.SendAsync(badModGrant)).StatusCode);
        }

        using (var okGrant = new HttpRequestMessage(HttpMethod.Post, $"/operator/v1/tenants/{activeTenantId}/entitlements"))
        {
            okGrant.Headers.Authorization = new AuthenticationHeaderValue("Bearer", superToken);
            okGrant.Headers.Add("Idempotency-Key", "grant-200");
            okGrant.Content = JsonContent.Create(grantReqBody);
            var resp = await client.SendAsync(okGrant);
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        }

        // 8. POST /operator/v1/tenants/{id}/entitlements/{moduleCode}/change-plan -> 400, 403, 404, 200
        var subPlanBody = new ChangeModuleSubPlanRequest(
            PlanCode: "enterprise",
            Status: EntitlementStatus.Active,
            Reason: "Upgrade module sub-plan");

        using (var noKeySub = new HttpRequestMessage(HttpMethod.Post, $"/operator/v1/tenants/{activeTenantId}/entitlements/procurement/change-plan"))
        {
            noKeySub.Headers.Authorization = new AuthenticationHeaderValue("Bearer", superToken);
            noKeySub.Content = JsonContent.Create(subPlanBody);
            Assert.Equal(HttpStatusCode.BadRequest, (await client.SendAsync(noKeySub)).StatusCode);
        }

        using (var supportSub = new HttpRequestMessage(HttpMethod.Post, $"/operator/v1/tenants/{activeTenantId}/entitlements/procurement/change-plan"))
        {
            supportSub.Headers.Authorization = new AuthenticationHeaderValue("Bearer", supportToken);
            supportSub.Headers.Add("Idempotency-Key", "sub-support-403");
            supportSub.Content = JsonContent.Create(subPlanBody);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.SendAsync(supportSub)).StatusCode);
        }

        using (var notFoundTenantSub = new HttpRequestMessage(HttpMethod.Post, $"/operator/v1/tenants/{Guid.NewGuid()}/entitlements/procurement/change-plan"))
        {
            notFoundTenantSub.Headers.Authorization = new AuthenticationHeaderValue("Bearer", superToken);
            notFoundTenantSub.Headers.Add("Idempotency-Key", "sub-404-tenant");
            notFoundTenantSub.Content = JsonContent.Create(subPlanBody);
            Assert.Equal(HttpStatusCode.NotFound, (await client.SendAsync(notFoundTenantSub)).StatusCode);
        }

        using (var badModSub = new HttpRequestMessage(HttpMethod.Post, $"/operator/v1/tenants/{activeTenantId}/entitlements/no_such_module/change-plan"))
        {
            badModSub.Headers.Authorization = new AuthenticationHeaderValue("Bearer", superToken);
            badModSub.Headers.Add("Idempotency-Key", "sub-400-mod");
            badModSub.Content = JsonContent.Create(subPlanBody);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, (await client.SendAsync(badModSub)).StatusCode);
        }

        using (var okSub = new HttpRequestMessage(HttpMethod.Post, $"/operator/v1/tenants/{activeTenantId}/entitlements/procurement/change-plan"))
        {
            okSub.Headers.Authorization = new AuthenticationHeaderValue("Bearer", superToken);
            okSub.Headers.Add("Idempotency-Key", "sub-plan-200");
            okSub.Content = JsonContent.Create(subPlanBody);
            var resp = await client.SendAsync(okSub);
            var okSubBody = await resp.Content.ReadAsStringAsync();
            Assert.True(resp.StatusCode == HttpStatusCode.OK, $"Expected 200 OK on change-plan, got {(int)resp.StatusCode}: {okSubBody}");
        }

        // 9. Downgrade edge cases: support role 403 on plan change, sales role 403 on catalog manage, UsageVerificationUnavailable, ExceedsUsage, stale/unavailable Phase 2, expired review
        using (var supportPlanReq = new HttpRequestMessage(HttpMethod.Post, $"/operator/v1/tenants/{activeTenantId}/plan"))
        {
            supportPlanReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", supportToken);
            supportPlanReq.Headers.Add("Idempotency-Key", "plan-support-403");
            supportPlanReq.Content = JsonContent.Create(new ChangeTenantPlanRequest("starter", "Support attempt"));
            Assert.Equal(HttpStatusCode.Forbidden, (await client.SendAsync(supportPlanReq)).StatusCode);
        }

        using (var salesCatalogReq = new HttpRequestMessage(HttpMethod.Patch, "/operator/v1/plans/starter"))
        {
            salesCatalogReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", salesToken);
            salesCatalogReq.Headers.Add("Idempotency-Key", "patch-sales-403");
            salesCatalogReq.Content = JsonContent.Create(patchBody);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.SendAsync(salesCatalogReq)).StatusCode);
        }

        using (var unavailP1 = new HttpRequestMessage(HttpMethod.Post, $"/operator/v1/tenants/{activeTenantId}/plan"))
        {
            unavailP1.Headers.Authorization = new AuthenticationHeaderValue("Bearer", superToken);
            unavailP1.Headers.Add("Idempotency-Key", "plan-unavail-p1");
            unavailP1.Content = JsonContent.Create(new ChangeTenantPlanRequest("starter", "Unavailable usage"));
            var resp = await client.SendAsync(unavailP1);
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            var body = await resp.Content.ReadFromJsonAsync<ChangeTenantPlanResponse>(JsonOptions);
            Assert.False(body!.Applied);
            Assert.Equal(PlanChangeOutcomeStatus.UsageVerificationUnavailable, body.Status);
        }

        usageReader.NextResult = UsageVerificationResult.Exceeds([new UsageViolationDto("max_projects", 999m, 5m)]);

        using (var exceedsP1 = new HttpRequestMessage(HttpMethod.Post, $"/operator/v1/tenants/{activeTenantId}/plan"))
        {
            exceedsP1.Headers.Authorization = new AuthenticationHeaderValue("Bearer", superToken);
            exceedsP1.Headers.Add("Idempotency-Key", "plan-exceeds-p1");
            exceedsP1.Content = JsonContent.Create(new ChangeTenantPlanRequest("starter", "Exceeds usage"));
            var resp = await client.SendAsync(exceedsP1);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, resp.StatusCode);
            var errBody = await resp.Content.ReadAsStringAsync();
            Assert.False(string.IsNullOrWhiteSpace(errBody));
        }

        usageReader.NextResult = UsageVerificationResult.Compatible();

        Guid reviewId;
        using (var okP1 = new HttpRequestMessage(HttpMethod.Post, $"/operator/v1/tenants/{activeTenantId}/plan"))
        {
            okP1.Headers.Authorization = new AuthenticationHeaderValue("Bearer", superToken);
            okP1.Headers.Add("Idempotency-Key", "plan-ok-p1");
            okP1.Content = JsonContent.Create(new ChangeTenantPlanRequest("starter", "Valid review"));
            var resp = await client.SendAsync(okP1);
            Assert.Equal(HttpStatusCode.Accepted, resp.StatusCode);
            var body = await resp.Content.ReadFromJsonAsync<ChangeTenantPlanResponse>(JsonOptions);
            reviewId = body!.ReviewId!.Value;
        }

        // Phase 2 when UsageMeter becomes unavailable -> 422
        usageReader.NextResult = UsageVerificationResult.Unavailable();
        using (var unavailP2 = new HttpRequestMessage(HttpMethod.Post, $"/operator/v1/tenants/{activeTenantId}/plan/confirm-downgrade"))
        {
            unavailP2.Headers.Authorization = new AuthenticationHeaderValue("Bearer", superToken);
            unavailP2.Headers.Add("Idempotency-Key", "plan-unavail-p2");
            unavailP2.Content = JsonContent.Create(new ConfirmPlanDowngradeRequest(reviewId, "Confirm while unavailable"));
            var resp = await client.SendAsync(unavailP2);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, resp.StatusCode);
        }

        // Phase 2 when review has expired -> 409 Conflict
        usageReader.NextResult = UsageVerificationResult.Compatible();
        await using (var conn = new NpgsqlConnection(_adminConnStr))
        {
            await conn.OpenAsync();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE platform.plan_downgrade_reviews SET expires_at = NOW() - INTERVAL '1 hour' WHERE id = @id";
            cmd.Parameters.AddWithValue("id", reviewId);
            await cmd.ExecuteNonQueryAsync();
        }

        using (var expiredP2 = new HttpRequestMessage(HttpMethod.Post, $"/operator/v1/tenants/{activeTenantId}/plan/confirm-downgrade"))
        {
            expiredP2.Headers.Authorization = new AuthenticationHeaderValue("Bearer", superToken);
            expiredP2.Headers.Add("Idempotency-Key", "plan-expired-p2");
            expiredP2.Content = JsonContent.Create(new ConfirmPlanDowngradeRequest(reviewId, "Confirm expired"));
            var resp = await client.SendAsync(expiredP2);
            Assert.Equal(HttpStatusCode.Conflict, resp.StatusCode);
        }
    }
}
