using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Construction.Core.Contracts;
using Construction.Core.Contracts.Dtos;
using Construction.Core.Infrastructure.Persistence;
using Construction.Kernel;
using Construction.Kernel.Identity;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts;
using Construction.Platform.Contracts.Identity;
using Construction.Platform.Core.Domain.Identity;
using Construction.Platform.Core.Domain.Tenancy;
using Construction.Platform.Infrastructure.Identity;
using Construction.Platform.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;

namespace Construction.Core.Integration.Tests;

/// <summary>
/// End-to-end HTTP integration tests for PLT-108 over real ASP.NET Core pipeline + live PostgreSQL 17:
/// - GET/POST/PATCH/DELETE /api/v1/platform/projects/{projectId}/members
/// - GET /api/v1/platform/me/permissions?projectId=...
/// - Core project-scoped endpoints denying non-members with 404 platform.not_found
/// - BR-PLT-10 project-level role_codes narrowing enforced on actual HTTP requests (403 vs 200)
/// - platform.project.view_all read-only bypass (200 on GET, 404 on write)
/// </summary>
public sealed class ProjectMembershipHttpIntegrationTests : IAsyncLifetime
{
    private const string AppPassword = "app_dev_pw";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private PostgreSqlContainer? _container;
    private string _adminConnStr = default!;
    private string _appConnStr = default!;

    public async Task InitializeAsync()
    {
        _container = new PostgreSqlBuilder("postgres:17-alpine")
            .WithDatabase("bonyan_plt108_http")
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
                GRANT CONNECT ON DATABASE bonyan_plt108_http TO app;
                CREATE SCHEMA IF NOT EXISTS platform;
                CREATE SCHEMA IF NOT EXISTS core;
                GRANT USAGE ON SCHEMA platform, core TO app;
                ALTER DEFAULT PRIVILEGES IN SCHEMA platform GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO app;
                ALTER DEFAULT PRIVILEGES IN SCHEMA platform GRANT USAGE, SELECT ON SEQUENCES TO app;
                ALTER DEFAULT PRIVILEGES IN SCHEMA core GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO app;
                ALTER DEFAULT PRIVILEGES IN SCHEMA core GRANT USAGE, SELECT ON SEQUENCES TO app;
                """;
            await cmd.ExecuteNonQueryAsync();
            NpgsqlConnection.ClearPool(conn);
        }

        _appConnStr = new NpgsqlConnectionStringBuilder(_adminConnStr)
        {
            Username = "app",
            Password = AppPassword
        }.ConnectionString;

        // Migrate Platform FIRST, then Core SECOND to also prove dual-order FK attachment!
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

        await using (var conn = new NpgsqlConnection(_adminConnStr))
        {
            await conn.OpenAsync();
            await using var grantCmd = conn.CreateCommand();
            grantCmd.CommandText = """
                GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA platform, core TO app;
                REVOKE DELETE ON TABLE platform.project_members FROM app;
                GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA platform, core TO app;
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

    private WebApplicationFactory<Program> CreateFactory() =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:Default"] = _appConnStr
                });
            });
        });

    [Fact]
    public async Task HttpEndpoints_FullMembershipLifecycle_Core404Guard_ViewAll_AndBrPlt10RoleNarrowing()
    {
        await using var factory = CreateFactory();

        // Seed tenant, roles (project_manager, site_engineer, owner_executive), 3 users, and 2 projects
        var tenantId = Ids.New();
        var tenantIdVo = TenantId.From(tenantId);
        var managerUserId = Ids.New();
        var dualRoleUserId = Ids.New();
        var viewAllUserId = Ids.New();
        var nowUtc = DateTimeOffset.UtcNow;

        string managerToken;
        string dualRoleToken;
        string viewAllToken;

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();
            var tenantSetter = scope.ServiceProvider.GetRequiredService<ITenantSetter>();
            var tokenService = scope.ServiceProvider.GetRequiredService<ITokenService>();
            using var _ = tenantSetter.BeginScope(tenantIdVo);

            var tenant = Tenant.Create(tenantId, "http108-" + tenantId.ToString("N")[^10..], "شركة", "HTTP Co", "growth");
            tenant.Activate();
            db.Tenants.Add(tenant);
            await db.SaveChangesAsync();

            var managerUser = User.Create(managerUserId, tenantIdVo, $"mgr-{managerUserId:N}@acme.test", "مدير", "Manager");
            managerUser.SetPassword("hashed", nowUtc);
            var dualUser = User.Create(dualRoleUserId, tenantIdVo, $"dual-{dualRoleUserId:N}@acme.test", "مزدوج", "Dual");
            dualUser.SetPassword("hashed", nowUtc);
            var viewAllUser = User.Create(viewAllUserId, tenantIdVo, $"exec-{viewAllUserId:N}@acme.test", "مالك", "Exec");
            viewAllUser.SetPassword("hashed", nowUtc);
            db.Users.AddRange(managerUser, dualUser, viewAllUser);

            var pmRole = Role.CreateSystem(Ids.New(), tenantIdVo, "project_manager", "مدير مشروع", "PM", "PM", Role.AudienceInternal, true, nowUtc);
            var seRole = Role.CreateSystem(Ids.New(), tenantIdVo, "site_engineer", "مهندس موقع", "SE", "SE", Role.AudienceInternal, true, nowUtc);
            var execRole = Role.CreateSystem(Ids.New(), tenantIdVo, "owner_executive", "مالك", "Owner", "Owner", Role.AudienceInternal, true, nowUtc);
            db.Roles.AddRange(pmRole, seRole, execRole);

            async Task GrantAsync(Role role, params string[] codes)
            {
                foreach (var code in codes)
                {
                    var perm = await db.Permissions.SingleAsync(p => p.Code == code);
                    db.RolePermissions.Add(RolePermission.Create(Ids.New(), tenantIdVo, role.Id, perm.Id, FieldScope.All, nowUtc));
                }
            }

            await GrantAsync(pmRole,
                "platform.project_member.manage",
                CorePermissions.ProjectCreate,
                CorePermissions.ProjectView,
                CorePermissions.ProjectManage,
                CorePermissions.ZoneView);
            await GrantAsync(seRole,
                CorePermissions.ProjectView,
                CorePermissions.ZoneView);
            await GrantAsync(execRole,
                "platform.project.view_all",
                CorePermissions.ProjectView,
                CorePermissions.ProjectManage,
                CorePermissions.ZoneView);

            db.UserRoles.AddRange(
                UserRole.Create(Ids.New(), tenantIdVo, managerUserId, pmRole.Id, null, null, nowUtc, null),
                UserRole.Create(Ids.New(), tenantIdVo, dualRoleUserId, pmRole.Id, null, null, nowUtc, null),
                UserRole.Create(Ids.New(), tenantIdVo, dualRoleUserId, seRole.Id, null, null, nowUtc, null),
                UserRole.Create(Ids.New(), tenantIdVo, viewAllUserId, execRole.Id, null, null, nowUtc, null));

            await db.SaveChangesAsync();

            managerToken = tokenService.GenerateAccessToken(UserId.From(managerUserId), tenantIdVo, managerUser.Email, [], []);
            dualRoleToken = tokenService.GenerateAccessToken(UserId.From(dualRoleUserId), tenantIdVo, dualUser.Email, [], []);
            viewAllToken = tokenService.GenerateAccessToken(UserId.From(viewAllUserId), tenantIdVo, viewAllUser.Email, [], []);
        }

        HttpClient ClientFor(string token)
        {
            var client = factory.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return client;
        }

        var mgrClient = ClientFor(managerToken);
        var dualClient = ClientFor(dualRoleToken);
        var viewAllClient = ClientFor(viewAllToken);

        // Create Project A and Project B via Core HTTP endpoint
        var createAResp = await mgrClient.PostAsJsonAsync("/api/v1/core/projects", new CreateProjectRequest(
            NameAr: "مشروع أ", ProjectType: "commercial", ContractCurrency: "EGP",
            NameEn: "Project A", ClientPartyId: null,
            PlannedStartDate: new DateOnly(2026, 1, 1), PlannedEndDate: new DateOnly(2027, 1, 1)));
        Assert.Equal(HttpStatusCode.Created, createAResp.StatusCode);
        var projectA = (await createAResp.Content.ReadFromJsonAsync<ProjectSummary>(JsonOptions))!;
        var projectAETag = createAResp.Headers.ETag!.Tag;

        var createBResp = await mgrClient.PostAsJsonAsync("/api/v1/core/projects", new CreateProjectRequest(
            NameAr: "مشروع ب", ProjectType: "commercial", ContractCurrency: "EGP",
            NameEn: "Project B", ClientPartyId: null,
            PlannedStartDate: new DateOnly(2026, 1, 1), PlannedEndDate: new DateOnly(2027, 1, 1)));
        Assert.Equal(HttpStatusCode.Created, createBResp.StatusCode);
        var projectB = (await createBResp.Content.ReadFromJsonAsync<ProjectSummary>(JsonOptions))!;

        // Seed managerUser as project_manager on Project A and Project B (each in its own DI scope, matching ProjectCreatedMembershipHandler)
        foreach (var pid in new[] { projectA.Id, projectB.Id })
        {
            using var scope = factory.Services.CreateScope();
            var svc = scope.ServiceProvider.GetRequiredService<Construction.Platform.Core.Application.Identity.IProjectMembershipService>();
            await svc.SeedProjectCreatorAsync(tenantId, pid, managerUserId);
        }

        // 1. Core project-scoped endpoint denies non-member with 404 platform.not_found
        var nonMemberCoreGet = await dualClient.GetAsync($"/api/v1/core/projects/{projectA.Id}");
        Assert.Equal(HttpStatusCode.NotFound, nonMemberCoreGet.StatusCode);
        var nonMemberBody = await nonMemberCoreGet.Content.ReadAsStringAsync();
        Assert.Contains(PlatformErrorCodes.NotFound, nonMemberBody, StringComparison.Ordinal);

        // 2. view_all non-member: GET /api/v1/core/projects/{id} -> 200 OK; POST /activate (write) -> 404 NotFound
        var viewAllCoreGet = await viewAllClient.GetAsync($"/api/v1/core/projects/{projectA.Id}");
        Assert.Equal(HttpStatusCode.OK, viewAllCoreGet.StatusCode);

        using (var activateReq = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/core/projects/{projectA.Id}/activate"))
        {
            activateReq.Headers.TryAddWithoutValidation("If-Match", projectAETag);
            activateReq.Content = JsonContent.Create(new ActivateProjectRequest(new DateOnly(2026, 1, 15)));
            var viewAllWrite = await viewAllClient.SendAsync(activateReq);
            Assert.Equal(HttpStatusCode.NotFound, viewAllWrite.StatusCode);
            var viewAllWriteBody = await viewAllWrite.Content.ReadAsStringAsync();
            Assert.Contains(PlatformErrorCodes.NotFound, viewAllWriteBody, StringComparison.Ordinal);
        }

        // 3. POST /api/v1/platform/projects/{projectA}/members -> add dualRoleUser narrowed to ["site_engineer"]
        var addResp = await mgrClient.PostAsJsonAsync(
            $"/api/v1/platform/projects/{projectA.Id}/members",
            new AddProjectMemberRequest(
                UserId: dualRoleUserId,
                RoleCodes: ["site_engineer"],
                Limits: new Dictionary<string, ProjectMemberLimitDto>
                {
                    ["procurement.purchase_order"] = new(100000m, "EGP")
                },
                CanSeeCosts: false));
        Assert.Equal(HttpStatusCode.Created, addResp.StatusCode);

        // Duplicate POST -> 409 Conflict (platform.member_exists)
        var dupResp = await mgrClient.PostAsJsonAsync(
            $"/api/v1/platform/projects/{projectA.Id}/members",
            new AddProjectMemberRequest(dualRoleUserId));
        Assert.Equal(HttpStatusCode.Conflict, dupResp.StatusCode);
        var dupBody = await dupResp.Content.ReadAsStringAsync();
        Assert.Contains(PlatformErrorCodes.MemberExists, dupBody, StringComparison.Ordinal);

        // Add dualRoleUser UNRESTRICTED (roleCodes = []) on Project B
        var addBResp = await mgrClient.PostAsJsonAsync(
            $"/api/v1/platform/projects/{projectB.Id}/members",
            new AddProjectMemberRequest(dualRoleUserId, RoleCodes: []));
        Assert.Equal(HttpStatusCode.Created, addBResp.StatusCode);

        // 4. GET /api/v1/platform/projects/{projectA}/members -> 200 OK for manager
        var listResp = await mgrClient.GetAsync($"/api/v1/platform/projects/{projectA.Id}/members");
        Assert.Equal(HttpStatusCode.OK, listResp.StatusCode);

        // 5. BR-PLT-10 HTTP ROLE NARROWING PROOF:
        // On Project A (narrowed to site_engineer):
        // - GET /api/v1/core/projects/{projectA}/zones (core.zone.view, granted by site_engineer) -> 200 OK
        var narrowZoneGet = await dualClient.GetAsync($"/api/v1/core/projects/{projectA.Id}/zones");
        Assert.Equal(HttpStatusCode.OK, narrowZoneGet.StatusCode);

        // - GET /api/v1/platform/projects/{projectA}/members (platform.project_member.manage, ONLY on project_manager) -> 403 Forbidden (platform.forbidden)!
        var narrowMembersGet = await dualClient.GetAsync($"/api/v1/platform/projects/{projectA.Id}/members");
        Assert.Equal(HttpStatusCode.Forbidden, narrowMembersGet.StatusCode);
        var narrowMembersBody = await narrowMembersGet.Content.ReadAsStringAsync();
        Assert.Contains(PlatformErrorCodes.Forbidden, narrowMembersBody, StringComparison.Ordinal);

        // - POST /api/v1/core/projects/{projectA}/activate (core.project.manage, ONLY on project_manager) -> 403 Forbidden (platform.forbidden)!
        using (var narrowActivate = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/core/projects/{projectA.Id}/activate"))
        {
            narrowActivate.Headers.TryAddWithoutValidation("If-Match", projectAETag);
            narrowActivate.Content = JsonContent.Create(new ActivateProjectRequest(new DateOnly(2026, 1, 15)));
            var narrowActivateResp = await dualClient.SendAsync(narrowActivate);
            Assert.Equal(HttpStatusCode.Forbidden, narrowActivateResp.StatusCode);
            var narrowActivateBody = await narrowActivateResp.Content.ReadAsStringAsync();
            Assert.Contains(PlatformErrorCodes.Forbidden, narrowActivateBody, StringComparison.Ordinal);
        }

        // On Project B (unrestricted): same user CAN access GET /api/v1/platform/projects/{projectB}/members -> 200 OK!
        var unrestrictedMembersGet = await dualClient.GetAsync($"/api/v1/platform/projects/{projectB.Id}/members");
        Assert.Equal(HttpStatusCode.OK, unrestrictedMembersGet.StatusCode);

        // 6. GET /api/v1/platform/me/permissions?projectId={projectA} -> 200 OK with narrowed permissions
        var mePermResp = await dualClient.GetAsync($"/api/v1/platform/me/permissions?projectId={projectA.Id}");
        Assert.Equal(HttpStatusCode.OK, mePermResp.StatusCode);
        var mePerms = (await mePermResp.Content.ReadFromJsonAsync<MePermissionsResponse>(JsonOptions))!;
        Assert.Contains(CorePermissions.ZoneView, mePerms.Permissions);
        Assert.DoesNotContain(CorePermissions.ProjectManage, mePerms.Permissions);
        Assert.Contains(projectA.Id, mePerms.VisibleProjectIds);
        Assert.Contains(projectB.Id, mePerms.VisibleProjectIds);

        // 7. DELETE /api/v1/platform/projects/{projectA}/members/{dualRoleUserId} -> 204 NoContent, immediate revocation!
        var deleteResp = await mgrClient.DeleteAsync($"/api/v1/platform/projects/{projectA.Id}/members/{dualRoleUserId}");
        Assert.Equal(HttpStatusCode.NoContent, deleteResp.StatusCode);

        // Immediately denied on Project A -> 404 NotFound (platform.not_found)
        var postDeleteCoreGet = await dualClient.GetAsync($"/api/v1/core/projects/{projectA.Id}");
        Assert.Equal(HttpStatusCode.NotFound, postDeleteCoreGet.StatusCode);
        var postDeleteCoreBody = await postDeleteCoreGet.Content.ReadAsStringAsync();
        Assert.Contains(PlatformErrorCodes.NotFound, postDeleteCoreBody, StringComparison.Ordinal);

        var postDeleteMePerm = await dualClient.GetAsync($"/api/v1/platform/me/permissions?projectId={projectA.Id}");
        Assert.Equal(HttpStatusCode.NotFound, postDeleteMePerm.StatusCode);
        var postDeleteMeBody = await postDeleteMePerm.Content.ReadAsStringAsync();
        Assert.Contains(PlatformErrorCodes.NotFound, postDeleteMeBody, StringComparison.Ordinal);

        // Idempotent second DELETE -> 204 NoContent
        var deleteAgainResp = await mgrClient.DeleteAsync($"/api/v1/platform/projects/{projectA.Id}/members/{dualRoleUserId}");
        Assert.Equal(HttpStatusCode.NoContent, deleteAgainResp.StatusCode);

        // 8. PATCH with omitted endedOn preserves ended state; PATCH with explicit "endedOn": null reactivates!
        using (var patchOmitted = new StringContent("""{"canSeeCosts":true}""", Encoding.UTF8, "application/json"))
        {
            var resp = await mgrClient.PatchAsync($"/api/v1/platform/projects/{projectA.Id}/members/{dualRoleUserId}", patchOmitted);
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            var body = (await resp.Content.ReadFromJsonAsync<ProjectMemberResponse>(JsonOptions))!;
            Assert.False(body.IsActive);
            Assert.NotNull(body.EndedOn);
            Assert.Equal(true, body.CanSeeCosts);
        }

        using (var patchReactivate = new StringContent("""{"endedOn":null}""", Encoding.UTF8, "application/json"))
        {
            var resp = await mgrClient.PatchAsync($"/api/v1/platform/projects/{projectA.Id}/members/{dualRoleUserId}", patchReactivate);
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            var body = (await resp.Content.ReadFromJsonAsync<ProjectMemberResponse>(JsonOptions))!;
            Assert.True(body.IsActive);
            Assert.Null(body.EndedOn);
        }

        // Reactivated member immediately regains access on Project A -> 200 OK
        var postReactivateGet = await dualClient.GetAsync($"/api/v1/core/projects/{projectA.Id}");
        Assert.Equal(HttpStatusCode.OK, postReactivateGet.StatusCode);
    }
}
