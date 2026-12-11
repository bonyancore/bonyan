using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Construction.Core.Infrastructure.Persistence;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts;
using Construction.Platform.Contracts.Entitlements;
using Construction.Platform.Contracts.Identity;
using Construction.Platform.Contracts.Operators;
using Construction.Platform.Core.Application.Notifications;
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

    private sealed class CapturingEmailSender : IEmailSender
    {
        public bool ShouldFail { get; set; }
        public System.Collections.Concurrent.ConcurrentQueue<EmailMessage> Sent { get; } = new();

        public Task<EmailSendResult> SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
        {
            if (ShouldFail)
            {
                return Task.FromResult(new EmailSendResult(false, null, "simulated_resend_failure"));
            }

            Sent.Enqueue(message);
            return Task.FromResult(new EmailSendResult(true, "re_msg_" + Guid.NewGuid().ToString("N")[..8], null));
        }
    }

    private WebApplicationFactory<Program> CreateFactory(
        MutableUsageMeterReader? usageReader = null,
        CapturingEmailSender? emailSender = null) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:Default"] = _appConnStr,
                    ["OperatorBootstrap:Email"] = "super@bonyan.example",
                    ["OperatorBootstrap:InitialPassword"] = "SuperSecretPass123!",
                    ["Platform:Invitations:FrontendBaseUrl"] = "https://demo.bonyan.example"
                });
            });

            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IEmailSender>();
                services.AddSingleton<IEmailSender>(emailSender ?? new CapturingEmailSender());

                if (usageReader is not null)
                {
                    services.RemoveAll<IUsageMeterReader>();
                    services.AddSingleton<IUsageMeterReader>(usageReader);
                }
            });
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
                new PlanModuleInput("platform", true),
                new PlanModuleInput("core", true)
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

        // 7 & 8. Removed endpoints POST /operator/v1/tenants/{id}/entitlements and .../change-plan -> 404 Not Found
        using (var removedGrant = new HttpRequestMessage(HttpMethod.Post, $"/operator/v1/tenants/{activeTenantId}/entitlements"))
        {
            removedGrant.Headers.Authorization = new AuthenticationHeaderValue("Bearer", superToken);
            removedGrant.Headers.Add("Idempotency-Key", "removed-grant-404");
            removedGrant.Content = JsonContent.Create(new { moduleCode = "procurement" });
            Assert.Equal(HttpStatusCode.NotFound, (await client.SendAsync(removedGrant)).StatusCode);
        }

        using (var removedSub = new HttpRequestMessage(HttpMethod.Post, $"/operator/v1/tenants/{activeTenantId}/entitlements/procurement/change-plan"))
        {
            removedSub.Headers.Authorization = new AuthenticationHeaderValue("Bearer", superToken);
            removedSub.Headers.Add("Idempotency-Key", "removed-sub-404");
            removedSub.Content = JsonContent.Create(new { planCode = "enterprise" });
            Assert.Equal(HttpStatusCode.NotFound, (await client.SendAsync(removedSub)).StatusCode);
        }

        // Foundation module cannot be excluded via PATCH /operator/v1/plans/{code} -> 422
        using (var dropFoundation = new HttpRequestMessage(HttpMethod.Patch, "/operator/v1/plans/starter"))
        {
            dropFoundation.Headers.Authorization = new AuthenticationHeaderValue("Bearer", superToken);
            dropFoundation.Headers.Add("Idempotency-Key", "drop-foundation-422");
            dropFoundation.Content = JsonContent.Create(new UpdatePlanRequest(
                "أساسي",
                "Starter",
                1,
                true,
                [new PlanModuleInput("core", false)]));
            Assert.Equal(HttpStatusCode.UnprocessableEntity, (await client.SendAsync(dropFoundation)).StatusCode);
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

    [Fact]
    public async Task InvitationLifecycle_EmailFragment_Accept_Concurrency_Retry_And_NoTokenLeakage_WorkEndToEnd()
    {
        var emailSender = new CapturingEmailSender();
        await using var factory = CreateFactory(emailSender: emailSender);
        using var client = factory.CreateClient();

        // Enroll/activate or login super_admin
        var superEmail = "inv-op-" + Guid.NewGuid().ToString("N")[..6] + "@bonyan.example";
        var superPassword = "SuperOpPassword123!";
        await using (var conn = new NpgsqlConnection(_adminConnStr))
        {
            await conn.OpenAsync();
            using var hashScope = factory.Services.CreateScope();
            var hasher = hashScope.ServiceProvider.GetRequiredService<Construction.Platform.Core.Domain.Identity.IPasswordHasher>();
            var opId = Guid.CreateVersion7();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                INSERT INTO platform.operator_users (id, email, full_name_en, password_hash, mfa_enabled, status, created_at, updated_at)
                VALUES (@id, @email, 'Inv Op', @hash, false, 'active', NOW(), NOW());
                INSERT INTO platform.operator_role_assignments (operator_user_id, role_code, created_at)
                VALUES (@id, 'super_admin', NOW());
                """;
            cmd.Parameters.AddWithValue("id", opId);
            cmd.Parameters.AddWithValue("email", superEmail);
            cmd.Parameters.AddWithValue("hash", hasher.HashPassword(superPassword));
            await cmd.ExecuteNonQueryAsync();
        }

        var enrollResp = await client.PostAsJsonAsync("/operator/v1/auth/mfa/enroll", new OperatorMfaEnrollRequest(superEmail, superPassword));
        Assert.Equal(HttpStatusCode.OK, enrollResp.StatusCode);
        var enrolled = await enrollResp.Content.ReadFromJsonAsync<OperatorMfaEnrollResponse>(JsonOptions);
        byte[] secretBytes;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();
            var op = await db.OperatorUsers.AsNoTracking().FirstAsync(o => o.Id == enrolled!.OperatorId);
            var key = new OperatorMfaOptions().ResolveAes256Key(scope.ServiceProvider.GetRequiredService<IHostEnvironment>());
            secretBytes = TotpService.DecryptSecret(op.MfaSecretEnc!, key);
        }

        var step = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30;
        var actResp = await client.PostAsJsonAsync("/operator/v1/auth/mfa/activate", new OperatorMfaActivateRequest(superEmail, superPassword, TotpService.ComputeTotp(secretBytes, step)));
        Assert.Equal(HttpStatusCode.NoContent, actResp.StatusCode);
        var loginResp = await client.PostAsJsonAsync("/operator/v1/auth/login", new OperatorLoginRequest(superEmail, superPassword, TotpService.ComputeTotp(secretBytes, step + 1)));
        Assert.Equal(HttpStatusCode.OK, loginResp.StatusCode);
        var superToken = (await loginResp.Content.ReadFromJsonAsync<OperatorLoginResponse>(JsonOptions))!.AccessToken;

        // 1. Create tenant -> invitation email sent with #token= fragment (never ?token=)
        var tenantCode = "inv-" + Guid.NewGuid().ToString("N")[..8];
        var adminEmail = $"admin@{tenantCode}.example";
        Guid tenantId;
        using (var createReq = new HttpRequestMessage(HttpMethod.Post, "/operator/v1/tenants"))
        {
            createReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", superToken);
            createReq.Headers.Add("Idempotency-Key", "inv-create-" + tenantCode);
            createReq.Content = JsonContent.Create(new CreateTenantRequest(tenantCode, "شركة دعوة", "Invite Co", "starter", adminEmail));
            var resp = await client.SendAsync(createReq);
            Assert.Equal(HttpStatusCode.Created, resp.StatusCode);
            var body = await resp.Content.ReadFromJsonAsync<CreateTenantResponse>(JsonOptions);
            tenantId = body!.TenantId;
        }

        Assert.True(emailSender.Sent.TryDequeue(out var sentEmail));
        Assert.Equal(adminEmail, sentEmail.To);
        Assert.Contains("#token=", sentEmail.PlainTextBody);
        Assert.DoesNotContain("?token=", sentEmail.PlainTextBody);

        var markerIdx = sentEmail.PlainTextBody!.IndexOf("#token=", StringComparison.Ordinal);
        var rawToken = Uri.UnescapeDataString(sentEmail.PlainTextBody[(markerIdx + "#token=".Length)..].Trim());
        Assert.True(rawToken.Length >= 32);

        // Verify raw token is NOT in platform.user_invitations, platform.outbox_messages, or platform.audit_log
        await using (var conn = new NpgsqlConnection(_adminConnStr))
        {
            await conn.OpenAsync();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                SELECT
                    (SELECT COUNT(*) FROM platform.user_invitations WHERE token_hash = @raw OR provider_message_id = @raw),
                    (SELECT COUNT(*) FROM platform.outbox WHERE payload::text LIKE '%' || @raw || '%'),
                    (SELECT COUNT(*) FROM platform.audit_log WHERE COALESCE(after::text, '') LIKE '%' || @raw || '%' OR COALESCE(before::text, '') LIKE '%' || @raw || '%');
                """;
            cmd.Parameters.AddWithValue("raw", rawToken);
            await using var reader = await cmd.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            Assert.Equal(0L, reader.GetInt64(0));
            Assert.Equal(0L, reader.GetInt64(1));
            Assert.Equal(0L, reader.GetInt64(2));
        }

        // 2. Accept invitation via POST /api/v1/platform/invitations/accept (JSON body token)
        var acceptResp = await client.PostAsJsonAsync(
            "/api/v1/platform/invitations/accept",
            new AcceptInvitationRequest(rawToken, "Strong-Bonyan-Pass-9x!2", "مدير", "Admin User"));
        Assert.Equal(HttpStatusCode.OK, acceptResp.StatusCode);
        var tokens = await acceptResp.Content.ReadFromJsonAsync<AuthTokenResponse>(JsonOptions);
        Assert.NotNull(tokens);
        Assert.False(string.IsNullOrWhiteSpace(tokens.AccessToken));
        Assert.Equal("active", tokens.User!.Status);

        // 3. Reusing the accepted token fails with 400 and never echoes rawToken
        var reuseResp = await client.PostAsJsonAsync(
            "/api/v1/platform/invitations/accept",
            new AcceptInvitationRequest(rawToken, "Strong-Bonyan-Pass-9x!2"));
        Assert.Equal(HttpStatusCode.BadRequest, reuseResp.StatusCode);
        var reuseBody = await reuseResp.Content.ReadAsStringAsync();
        Assert.DoesNotContain(rawToken, reuseBody);

        // 4. Authenticated /me succeeds with issued token
        using (var meReq = new HttpRequestMessage(HttpMethod.Get, "/api/v1/platform/auth/me"))
        {
            meReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokens.AccessToken);
            var meResp = await client.SendAsync(meReq);
            Assert.Equal(HttpStatusCode.OK, meResp.StatusCode);
        }

        // 5. Concurrent double acceptance on a new tenant: exactly one 200 OK and one 400 Bad Request
        var concCode = "cnc-" + Guid.NewGuid().ToString("N")[..8];
        using (var createConc = new HttpRequestMessage(HttpMethod.Post, "/operator/v1/tenants"))
        {
            createConc.Headers.Authorization = new AuthenticationHeaderValue("Bearer", superToken);
            createConc.Headers.Add("Idempotency-Key", "inv-conc-" + concCode);
            createConc.Content = JsonContent.Create(new CreateTenantRequest(concCode, "تزامن", "Conc Co", "starter", $"admin@{concCode}.example"));
            Assert.Equal(HttpStatusCode.Created, (await client.SendAsync(createConc)).StatusCode);
        }

        Assert.True(emailSender.Sent.TryDequeue(out var concEmail));
        var concPlain = concEmail.PlainTextBody!;
        var concToken = Uri.UnescapeDataString(concPlain[(concPlain.IndexOf("#token=", StringComparison.Ordinal) + 7)..].Trim());
        var acceptTasks = new[]
        {
            client.PostAsJsonAsync("/api/v1/platform/invitations/accept", new AcceptInvitationRequest(concToken, "Strong-Conc-Pass-9x!2")),
            client.PostAsJsonAsync("/api/v1/platform/invitations/accept", new AcceptInvitationRequest(concToken, "Strong-Conc-Pass-9x!2"))
        };
        var concResults = await Task.WhenAll(acceptTasks);
        Assert.Equal(1, concResults.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Equal(1, concResults.Count(r => r.StatusCode == HttpStatusCode.BadRequest));

        // 6. Email delivery failure leaves tenant in "provisioning", and RetryProvisioning recovers cleanly
        emailSender.ShouldFail = true;
        var failCode = "fl-" + Guid.NewGuid().ToString("N")[..8];
        var failEmail = $"admin@{failCode}.example";
        using (var failCreate = new HttpRequestMessage(HttpMethod.Post, "/operator/v1/tenants"))
        {
            failCreate.Headers.Authorization = new AuthenticationHeaderValue("Bearer", superToken);
            failCreate.Headers.Add("Idempotency-Key", "inv-fail-" + failCode);
            failCreate.Content = JsonContent.Create(new CreateTenantRequest(failCode, "فشل بريد", "Fail Mail Co", "starter", failEmail));
            var resp = await client.SendAsync(failCreate);
            Assert.Equal(HttpStatusCode.InternalServerError, resp.StatusCode);
        }

        Guid failedTenantId;
        await using (var conn = new NpgsqlConnection(_adminConnStr))
        {
            await conn.OpenAsync();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT id, status FROM platform.tenants WHERE code = @code";
            cmd.Parameters.AddWithValue("code", failCode);
            await using var reader = await cmd.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            failedTenantId = reader.GetGuid(0);
            Assert.Equal("provisioning", reader.GetString(1));
        }

        emailSender.ShouldFail = false;
        using (var retryReq = new HttpRequestMessage(HttpMethod.Post, $"/operator/v1/tenants/{failedTenantId}/retry-provisioning"))
        {
            retryReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", superToken);
            retryReq.Headers.Add("Idempotency-Key", "inv-retry-" + failCode);
            retryReq.Content = JsonContent.Create(new RetryProvisioningRequest(failEmail));
            var resp = await client.SendAsync(retryReq);
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            var body = await resp.Content.ReadFromJsonAsync<CreateTenantResponse>(JsonOptions);
            Assert.Equal("active", body!.Status);
        }

        Assert.True(emailSender.Sent.TryDequeue(out var retriedEmail));
        Assert.Equal(failEmail, retriedEmail.To);
    }

    [Fact]
    public async Task AcceptInvitation_Enforces_PasswordPolicy_LeavesStateUnchanged_And_AllowsSubsequentValidAcceptance()
    {
        var emailSender = new CapturingEmailSender();
        await using var factory = CreateFactory(emailSender: emailSender);
        using var client = factory.CreateClient();

        // Provision a super_admin operator and authenticate with TOTP MFA
        var superEmail = "pwpol-op-" + Guid.NewGuid().ToString("N")[..6] + "@bonyan.example";
        const string superPassword = "SuperOpPassword123!";
        await using (var conn = new NpgsqlConnection(_adminConnStr))
        {
            await conn.OpenAsync();
            using var hashScope = factory.Services.CreateScope();
            var hasher = hashScope.ServiceProvider.GetRequiredService<Construction.Platform.Core.Domain.Identity.IPasswordHasher>();
            var opId = Guid.CreateVersion7();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                INSERT INTO platform.operator_users (id, email, full_name_en, password_hash, mfa_enabled, status, created_at, updated_at)
                VALUES (@id, @email, 'PwPol Op', @hash, false, 'active', NOW(), NOW());
                INSERT INTO platform.operator_role_assignments (operator_user_id, role_code, created_at)
                VALUES (@id, 'super_admin', NOW());
                """;
            cmd.Parameters.AddWithValue("id", opId);
            cmd.Parameters.AddWithValue("email", superEmail);
            cmd.Parameters.AddWithValue("hash", hasher.HashPassword(superPassword));
            await cmd.ExecuteNonQueryAsync();
        }

        var enrollResp = await client.PostAsJsonAsync("/operator/v1/auth/mfa/enroll", new OperatorMfaEnrollRequest(superEmail, superPassword));
        Assert.Equal(HttpStatusCode.OK, enrollResp.StatusCode);
        var enrolled = await enrollResp.Content.ReadFromJsonAsync<OperatorMfaEnrollResponse>(JsonOptions);
        byte[] secretBytes;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();
            var op = await db.OperatorUsers.AsNoTracking().FirstAsync(o => o.Id == enrolled!.OperatorId);
            var key = new OperatorMfaOptions().ResolveAes256Key(scope.ServiceProvider.GetRequiredService<IHostEnvironment>());
            secretBytes = TotpService.DecryptSecret(op.MfaSecretEnc!, key);
        }

        var step = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30;
        var actResp = await client.PostAsJsonAsync("/operator/v1/auth/mfa/activate", new OperatorMfaActivateRequest(superEmail, superPassword, TotpService.ComputeTotp(secretBytes, step)));
        Assert.Equal(HttpStatusCode.NoContent, actResp.StatusCode);
        var loginResp = await client.PostAsJsonAsync("/operator/v1/auth/login", new OperatorLoginRequest(superEmail, superPassword, TotpService.ComputeTotp(secretBytes, step + 1)));
        Assert.Equal(HttpStatusCode.OK, loginResp.StatusCode);
        var superToken = (await loginResp.Content.ReadFromJsonAsync<OperatorLoginResponse>(JsonOptions))!.AccessToken;

        // Create tenant with an invited tenant_admin having Arabic and English names
        var tenantCode = "pwp-" + Guid.NewGuid().ToString("N")[..8];
        var adminEmail = $"admin@{tenantCode}.example";
        const string adminNameAr = "أحمد محمد علي";
        const string adminNameEn = "Ahmed Mohamed Ali";
        Guid adminUserId;
        using (var createReq = new HttpRequestMessage(HttpMethod.Post, "/operator/v1/tenants"))
        {
            createReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", superToken);
            createReq.Headers.Add("Idempotency-Key", "pwp-create-" + tenantCode);
            createReq.Content = JsonContent.Create(new CreateTenantRequest(
                tenantCode,
                "شركة سياسة المرور",
                "Password Policy Co",
                "starter",
                adminEmail,
                AdminFullNameAr: adminNameAr,
                AdminFullNameEn: adminNameEn));
            var resp = await client.SendAsync(createReq);
            Assert.Equal(HttpStatusCode.Created, resp.StatusCode);
            var body = await resp.Content.ReadFromJsonAsync<CreateTenantResponse>(JsonOptions);
            adminUserId = body!.AdminUserId;
        }

        Assert.True(emailSender.Sent.TryDequeue(out var sentEmail));
        var plainBody = sentEmail.PlainTextBody!;
        var rawToken = Uri.UnescapeDataString(plainBody[(plainBody.IndexOf("#token=", StringComparison.Ordinal) + "#token=".Length)..].Trim());

        var rejectedCases = new (string Label, AcceptInvitationRequest Request)[]
        {
            ("Below min length (8 ASCII)", new AcceptInvitationRequest(rawToken, "Short1!a")),
            ("Below min length in runes (5 emojis = 10 UTF-16)", new AcceptInvitationRequest(rawToken, "🔐🔑🚀🎉🔥")),
            ("Matches user email (case-insensitive & trimmed)", new AcceptInvitationRequest(rawToken, $"  {adminEmail.ToUpperInvariant()}  ")),
            ("Matches stored Arabic full name", new AcceptInvitationRequest(rawToken, $"  {adminNameAr}  ")),
            ("Matches stored English full name (case-insensitive)", new AcceptInvitationRequest(rawToken, "  ahmed mohamed ali  ")),
            ("Matches request-supplied English full name override", new AcceptInvitationRequest(rawToken, "  Custom Full Name Override  ", FullNameEn: "Custom Full Name Override")),
            ("HIBP top-10k breached password (1234567890)", new AcceptInvitationRequest(rawToken, "1234567890")),
            ("HIBP top-10k breached password (password123)", new AcceptInvitationRequest(rawToken, "password123"))
        };

        foreach (var (label, badRequest) in rejectedCases)
        {
            var resp = await client.PostAsJsonAsync("/api/v1/platform/invitations/accept", badRequest);
            Assert.True(
                resp.StatusCode == HttpStatusCode.UnprocessableEntity,
                $"Case '{label}': expected 422, got {(int)resp.StatusCode}");

            var bodyText = await resp.Content.ReadAsStringAsync();
            using var doc = System.Text.Json.JsonDocument.Parse(bodyText);
            Assert.Equal(PlatformErrorCodes.PasswordPolicy, doc.RootElement.GetProperty("code").GetString());
            Assert.False(doc.RootElement.TryGetProperty("accessToken", out _));
            Assert.False(doc.RootElement.TryGetProperty("refreshToken", out _));

            // Verify PostgreSQL state is completely unchanged after each rejected attempt
            await using var conn = new NpgsqlConnection(_adminConnStr);
            await conn.OpenAsync();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                SELECT
                    (SELECT status FROM platform.users WHERE id = @uid),
                    (SELECT password_hash IS NULL FROM platform.users WHERE id = @uid),
                    (SELECT accepted_at IS NULL FROM platform.user_invitations WHERE user_id = @uid),
                    (SELECT COUNT(*) FROM platform.refresh_tokens WHERE user_id = @uid);
                """;
            cmd.Parameters.AddWithValue("uid", adminUserId);
            await using var reader = await cmd.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            Assert.Equal("invited", reader.GetString(0));
            Assert.True(reader.GetBoolean(1));
            Assert.True(reader.GetBoolean(2));
            Assert.Equal(0L, reader.GetInt64(3));
        }

        // Subsequent attempt with a valid password must still accept the exact same invitation
        var acceptResp = await client.PostAsJsonAsync(
            "/api/v1/platform/invitations/accept",
            new AcceptInvitationRequest(rawToken, "Bonyan-Invite-Strong-9x!4mQ"));
        Assert.Equal(HttpStatusCode.OK, acceptResp.StatusCode);

        var tokens = await acceptResp.Content.ReadFromJsonAsync<AuthTokenResponse>(JsonOptions);
        Assert.NotNull(tokens);
        Assert.False(string.IsNullOrWhiteSpace(tokens!.AccessToken));
        Assert.False(string.IsNullOrWhiteSpace(tokens.RefreshToken));
        Assert.Equal("active", tokens.User!.Status);

        await using (var conn = new NpgsqlConnection(_adminConnStr))
        {
            await conn.OpenAsync();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                SELECT
                    (SELECT status FROM platform.users WHERE id = @uid),
                    (SELECT password_hash IS NOT NULL FROM platform.users WHERE id = @uid),
                    (SELECT accepted_at IS NOT NULL FROM platform.user_invitations WHERE user_id = @uid),
                    (SELECT COUNT(*) FROM platform.refresh_tokens WHERE user_id = @uid);
                """;
            cmd.Parameters.AddWithValue("uid", adminUserId);
            await using var reader = await cmd.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            Assert.Equal("active", reader.GetString(0));
            Assert.True(reader.GetBoolean(1));
            Assert.True(reader.GetBoolean(2));
            Assert.Equal(1L, reader.GetInt64(3));
        }
    }

    [Fact]
    public async Task TenantAdmin_EmployeeInvitation_Accept_Roles_And_CrossTenantIsolation_WorkEndToEnd()
    {
        var emailSender = new CapturingEmailSender();
        await using var factory = CreateFactory(emailSender: emailSender);
        using var client = factory.CreateClient();

        // 1. Authenticate super_admin operator
        var superEmail = "emp-op-" + Guid.NewGuid().ToString("N")[..6] + "@bonyan.example";
        const string superPassword = "SuperOpPassword123!";
        await using (var conn = new NpgsqlConnection(_adminConnStr))
        {
            await conn.OpenAsync();
            using var hashScope = factory.Services.CreateScope();
            var hasher = hashScope.ServiceProvider.GetRequiredService<Construction.Platform.Core.Domain.Identity.IPasswordHasher>();
            var opId = Guid.CreateVersion7();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                INSERT INTO platform.operator_users (id, email, full_name_en, password_hash, mfa_enabled, status, created_at, updated_at)
                VALUES (@id, @email, 'Emp Op', @hash, false, 'active', NOW(), NOW());
                INSERT INTO platform.operator_role_assignments (operator_user_id, role_code, created_at)
                VALUES (@id, 'super_admin', NOW());
                """;
            cmd.Parameters.AddWithValue("id", opId);
            cmd.Parameters.AddWithValue("email", superEmail);
            cmd.Parameters.AddWithValue("hash", hasher.HashPassword(superPassword));
            await cmd.ExecuteNonQueryAsync();
        }

        var enrollResp = await client.PostAsJsonAsync("/operator/v1/auth/mfa/enroll", new OperatorMfaEnrollRequest(superEmail, superPassword));
        Assert.Equal(HttpStatusCode.OK, enrollResp.StatusCode);
        var enrolled = await enrollResp.Content.ReadFromJsonAsync<OperatorMfaEnrollResponse>(JsonOptions);
        byte[] secretBytes;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();
            var op = await db.OperatorUsers.AsNoTracking().FirstAsync(o => o.Id == enrolled!.OperatorId);
            var key = new OperatorMfaOptions().ResolveAes256Key(scope.ServiceProvider.GetRequiredService<IHostEnvironment>());
            secretBytes = TotpService.DecryptSecret(op.MfaSecretEnc!, key);
        }

        var step = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30;
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync("/operator/v1/auth/mfa/activate", new OperatorMfaActivateRequest(superEmail, superPassword, TotpService.ComputeTotp(secretBytes, step)))).StatusCode);
        var loginResp = await client.PostAsJsonAsync("/operator/v1/auth/login", new OperatorLoginRequest(superEmail, superPassword, TotpService.ComputeTotp(secretBytes, step + 1)));
        Assert.Equal(HttpStatusCode.OK, loginResp.StatusCode);
        var superToken = (await loginResp.Content.ReadFromJsonAsync<OperatorLoginResponse>(JsonOptions))!.AccessToken;

        async Task<(Guid TenantId, string AdminToken)> ProvisionAndActivateAdminAsync(string prefix)
        {
            var tCode = prefix + "-" + Guid.NewGuid().ToString("N")[..8];
            var aEmail = $"admin@{tCode}.example";
            using var createReq = new HttpRequestMessage(HttpMethod.Post, "/operator/v1/tenants");
            createReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", superToken);
            createReq.Headers.Add("Idempotency-Key", "emp-t-" + tCode);
            createReq.Content = JsonContent.Create(new CreateTenantRequest(tCode, "شركة", "Co " + tCode, "starter", aEmail));
            var createResp = await client.SendAsync(createReq);
            Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);
            var created = await createResp.Content.ReadFromJsonAsync<CreateTenantResponse>(JsonOptions);

            // Verify initial tenant_admin starts in 'invited' status
            await using (var conn = new NpgsqlConnection(_adminConnStr))
            {
                await conn.OpenAsync();
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT status FROM platform.users WHERE id = @uid";
                cmd.Parameters.AddWithValue("uid", created!.AdminUserId);
                Assert.Equal("invited", (string?)await cmd.ExecuteScalarAsync());
            }

            Assert.True(emailSender.Sent.TryDequeue(out var adminMail));
            var plain = adminMail.PlainTextBody!;
            var tok = Uri.UnescapeDataString(plain[(plain.IndexOf("#token=", StringComparison.Ordinal) + 7)..].Trim());
            var accResp = await client.PostAsJsonAsync("/api/v1/platform/invitations/accept", new AcceptInvitationRequest(tok, "Strong-Admin-Pass-9x!2"));
            Assert.Equal(HttpStatusCode.OK, accResp.StatusCode);
            var accBody = await accResp.Content.ReadFromJsonAsync<AuthTokenResponse>(JsonOptions);
            Assert.Equal("active", accBody!.User!.Status);
            return (created.TenantId, accBody.AccessToken);
        }

        // 2. Provision Tenant A and Tenant B, and activate both initial tenant_admins
        var (tenantAId, adminAToken) = await ProvisionAndActivateAdminAsync("empa");
        var (tenantBId, adminBToken) = await ProvisionAndActivateAdminAsync("empb");

        // 3. Unauthenticated caller cannot invite -> 401
        Assert.Equal(
            HttpStatusCode.Unauthorized,
            (await client.PostAsJsonAsync("/api/v1/platform/users", new InviteUserRequest("unauth@example.com", FullNameEn: "No Auth", RoleCodes: ["project_manager"]))).StatusCode);

        // 4. Tenant A admin invites employee with role 'project_manager'
        var empEmail = $"emp-{Guid.NewGuid():N}@empa.example";
        Guid empUserId;
        using (var invReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/platform/users"))
        {
            invReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminAToken);
            invReq.Content = JsonContent.Create(new InviteUserRequest(
                Email: empEmail,
                FullNameAr: "مهندس مشروع",
                FullNameEn: "Project Engineer",
                JobTitle: "PM",
                Locale: "en",
                RoleCodes: ["project_manager"]));
            var invResp = await client.SendAsync(invReq);
            Assert.Equal(HttpStatusCode.Created, invResp.StatusCode);
            var empProfile = await invResp.Content.ReadFromJsonAsync<UserProfileResponse>(JsonOptions);
            Assert.NotNull(empProfile);
            Assert.Equal(tenantAId, empProfile!.TenantId);
            Assert.Equal("invited", empProfile.Status);
            Assert.Contains("project_manager", empProfile.Roles!);
            empUserId = empProfile.Id;
        }

        Assert.True(emailSender.Sent.TryDequeue(out var empMail1));
        Assert.Equal(empEmail, empMail1.To);
        var empPlain1 = empMail1.PlainTextBody!;
        var empToken1 = Uri.UnescapeDataString(empPlain1[(empPlain1.IndexOf("#token=", StringComparison.Ordinal) + 7)..].Trim());

        // 5. Duplicate email (even from Tenant B admin!) is rejected with 409 platform.user_email_taken
        using (var dupReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/platform/users"))
        {
            dupReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminBToken);
            dupReq.Content = JsonContent.Create(new InviteUserRequest(empEmail, FullNameEn: "Cross Tenant Dup", RoleCodes: ["project_manager"]));
            var dupResp = await client.SendAsync(dupReq);
            Assert.Equal(HttpStatusCode.Conflict, dupResp.StatusCode);
        }

        // 6. Cross-tenant isolation: Tenant B admin cannot see Tenant A's employee or resend their invitation
        using (var listBReq = new HttpRequestMessage(HttpMethod.Get, "/api/v1/platform/users"))
        {
            listBReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminBToken);
            var listBResp = await client.SendAsync(listBReq);
            Assert.Equal(HttpStatusCode.OK, listBResp.StatusCode);
            var listBBody = await listBResp.Content.ReadAsStringAsync();
            Assert.DoesNotContain(empEmail, listBBody, StringComparison.OrdinalIgnoreCase);
        }

        using (var resendBReq = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/platform/users/{empUserId}/resend-invitation"))
        {
            resendBReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminBToken);
            var resendBResp = await client.SendAsync(resendBReq);
            Assert.Equal(HttpStatusCode.NotFound, resendBResp.StatusCode);
        }

        // 7. Tenant A admin resends invitation -> revokes empToken1 and issues empToken2
        using (var resendAReq = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/platform/users/{empUserId}/resend-invitation"))
        {
            resendAReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminAToken);
            Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(resendAReq)).StatusCode);
        }

        Assert.True(emailSender.Sent.TryDequeue(out var empMail2));
        var empPlain2 = empMail2.PlainTextBody!;
        var empToken2 = Uri.UnescapeDataString(empPlain2[(empPlain2.IndexOf("#token=", StringComparison.Ordinal) + 7)..].Trim());
        Assert.NotEqual(empToken1, empToken2);

        // Revoked token (empToken1) and unknown token must be rejected with 400 platform.token_invalid
        Assert.Equal(
            HttpStatusCode.BadRequest,
            (await client.PostAsJsonAsync("/api/v1/platform/invitations/accept", new AcceptInvitationRequest(empToken1, "Strong-Emp-Pass-9x!2"))).StatusCode);
        Assert.Equal(
            HttpStatusCode.BadRequest,
            (await client.PostAsJsonAsync("/api/v1/platform/invitations/accept", new AcceptInvitationRequest("non-existent-token-xyz", "Strong-Emp-Pass-9x!2"))).StatusCode);

        // 8. Expired invitation token must be rejected with 400 and leave user 'invited'
        var expiredRawToken = Construction.Platform.Core.Domain.Identity.UserInvitation.GenerateRawToken();
        var expiredHash = Construction.Platform.Core.Domain.Identity.UserInvitation.HashToken(expiredRawToken);
        await using (var conn = new NpgsqlConnection(_adminConnStr))
        {
            await conn.OpenAsync();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                INSERT INTO platform.user_invitations (id, tenant_id, user_id, token_hash, channel, expires_at, sent_count, created_at)
                VALUES (@id, @tid, @uid, @hash, 'email', NOW() - INTERVAL '1 hour', 3, NOW() - INTERVAL '8 days');
                """;
            cmd.Parameters.AddWithValue("id", Guid.CreateVersion7());
            cmd.Parameters.AddWithValue("tid", tenantAId);
            cmd.Parameters.AddWithValue("uid", empUserId);
            cmd.Parameters.AddWithValue("hash", expiredHash);
            await cmd.ExecuteNonQueryAsync();
        }

        Assert.Equal(
            HttpStatusCode.BadRequest,
            (await client.PostAsJsonAsync("/api/v1/platform/invitations/accept", new AcceptInvitationRequest(expiredRawToken, "Strong-Emp-Pass-9x!2"))).StatusCode);

        // 9. Password policy enforced on employee acceptance (422 platform.password_policy)
        var weakEmpResp = await client.PostAsJsonAsync(
            "/api/v1/platform/invitations/accept",
            new AcceptInvitationRequest(empToken2, "1234567890"));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, weakEmpResp.StatusCode);

        // 10. Valid password accepts invitation -> Active user, single-use replay blocked
        var empAcceptResp = await client.PostAsJsonAsync(
            "/api/v1/platform/invitations/accept",
            new AcceptInvitationRequest(empToken2, "Strong-Emp-Pass-9x!2"));
        Assert.Equal(HttpStatusCode.OK, empAcceptResp.StatusCode);
        var empTokens = await empAcceptResp.Content.ReadFromJsonAsync<AuthTokenResponse>(JsonOptions);
        Assert.Equal("active", empTokens!.User!.Status);

        Assert.Equal(
            HttpStatusCode.BadRequest,
            (await client.PostAsJsonAsync("/api/v1/platform/invitations/accept", new AcceptInvitationRequest(empToken2, "Strong-Emp-Pass-9x!2"))).StatusCode);

        // 11. Employee authenticates via /auth/login, sees Tenant A role & permissions, and is denied platform.user.manage (403)
        var empLoginResp = await client.PostAsJsonAsync("/api/v1/platform/auth/login", new LoginRequest(empEmail, "Strong-Emp-Pass-9x!2"));
        Assert.Equal(HttpStatusCode.OK, empLoginResp.StatusCode);
        var empLoginTokens = await empLoginResp.Content.ReadFromJsonAsync<AuthTokenResponse>(JsonOptions);

        using (var permsReq = new HttpRequestMessage(HttpMethod.Get, "/api/v1/platform/me/permissions"))
        {
            permsReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", empLoginTokens!.AccessToken);
            var permsResp = await client.SendAsync(permsReq);
            Assert.Equal(HttpStatusCode.OK, permsResp.StatusCode);
            var permsBody = await permsResp.Content.ReadFromJsonAsync<MePermissionsResponse>(JsonOptions);
            Assert.Equal(tenantAId, permsBody!.TenantId);
            Assert.Contains("project_manager", permsBody.Roles);
        }

        using (var unauthInviteReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/platform/users"))
        {
            unauthInviteReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", empLoginTokens!.AccessToken);
            unauthInviteReq.Content = JsonContent.Create(new InviteUserRequest("another@empa.example", FullNameEn: "Unauth", RoleCodes: ["project_manager"]));
            Assert.Equal(HttpStatusCode.Forbidden, (await client.SendAsync(unauthInviteReq)).StatusCode);
        }
    }
}
