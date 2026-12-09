using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Construction.Core.Contracts;
using Construction.Core.Contracts.Dtos;
using Construction.Core.Contracts.Queries;
using Construction.Core.Core.Application.Ports;
using Construction.Core.Core.Domain.Projects;
using Construction.Core.Core.Domain.WorkPackages;
using Construction.Core.Core.Domain.Zones;
using Construction.Core.Infrastructure;
using Construction.Core.Infrastructure.Persistence;
using Construction.Kernel;
using Construction.Kernel.Identity;
using Construction.Kernel.Tenancy;
using Construction.Kernel.Users;
using Construction.Persistence.Tenancy;
using Construction.Platform.Core.Domain.Identity;
using Construction.Platform.Core.Domain.Tenancy;
using Construction.Platform.Infrastructure.Identity;
using Construction.Platform.Infrastructure.Persistence;
using Construction.Web.ETag;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;

namespace Construction.Core.Integration.Tests.Persistence;

public sealed class ZonePersistenceTests(CorePostgresFixture fixture)
    : IClassFixture<CorePostgresFixture>
{
    private ServiceProvider BuildAppServiceProvider()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = fixture.AppConnectionString
            })
            .Build();

        var services = new ServiceCollection();
        services.AddScoped<SettableTenantContext>();
        services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<SettableTenantContext>());
        services.AddScoped<ITenantSetter>(sp => sp.GetRequiredService<SettableTenantContext>());
        services.AddScoped<IUserContext>(_ => new FixedUserContext(Guid.NewGuid()));
        services.AddSingleton<IClock, SystemClock>();
        services.AddCoreInfrastructure(config);

        return services.BuildServiceProvider();
    }

    private static async Task<Project> SeedProjectAsync(CoreDbContext db, TenantId tenantId, string code)
    {
        var project = Project.Create(
            Guid.NewGuid(),
            tenantId,
            code,
            $"مشروع {code}",
            ProjectType.Commercial,
            "SAR");
        db.Projects.Add(project);
        await db.SaveChangesAsync();
        return project;
    }

    [DockerFact]
    public async Task Create_And_ReadBack_Zone()
    {
        await using var provider = BuildAppServiceProvider();
        var tenantId = TenantId.New();

        Guid projectId;
        Guid zoneId;
        using (var scope = provider.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenantId);
            var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            var project = await SeedProjectAsync(db, tenantId, "PRJ-ZN-1");
            projectId = project.Id;

            var zone = ProjectZone.Create(
                Guid.NewGuid(), tenantId, projectId,
                "B3", "المبنى B3", ZoneType.Building,
                path: "/B3", depth: 1, sortOrder: 1,
                nameEn: "Building B3", levelNo: 0, grossAreaM2: 1200.5000m);
            db.Zones.Add(zone);
            await db.SaveChangesAsync();
            zoneId = zone.Id;
        }

        using (var scope = provider.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenantId);
            var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            var saved = await db.Zones.SingleAsync(z => z.Id == zoneId);

            Assert.Equal("B3", saved.Code);
            Assert.Equal("المبنى B3", saved.NameAr);
            Assert.Equal("Building B3", saved.NameEn);
            Assert.Equal(ZoneType.Building, saved.ZoneType);
            Assert.Equal(ZoneStatus.Active, saved.Status);
            Assert.Equal("/B3", saved.Path);
            Assert.Equal(1, saved.Depth);
            Assert.Equal(0, saved.LevelNo);
            Assert.Equal(1200.5000m, saved.GrossAreaM2);
            Assert.NotEqual(0u, saved.RowVersion);
        }
    }

    [DockerFact]
    public async Task Create_DuplicateCode_Fails()
    {
        await using var provider = BuildAppServiceProvider();
        var tenantId = TenantId.New();

        using var scope = provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        var project = await SeedProjectAsync(db, tenantId, "PRJ-ZN-DUP");

        db.Zones.Add(ProjectZone.Create(
            Guid.NewGuid(), tenantId, project.Id, "B3", "مبنى 3", ZoneType.Building, "/B3", 1, 1));
        await db.SaveChangesAsync();

        db.Zones.Add(ProjectZone.Create(
            Guid.NewGuid(), tenantId, project.Id, "B3", "مبنى 3 مكرر", ZoneType.Building, "/B3", 1, 2));

        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        var pgEx = Assert.IsType<PostgresException>(ex.InnerException);
        Assert.Equal("23505", pgEx.SqlState);
        Assert.Equal("ux_zones_tenant_project_code", pgEx.ConstraintName);
    }

    [DockerFact]
    public async Task Create_SameCode_DifferentProject_Succeeds()
    {
        await using var provider = BuildAppServiceProvider();
        var tenantId = TenantId.New();

        using var scope = provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        var project1 = await SeedProjectAsync(db, tenantId, "PRJ-ZN-P1");
        var project2 = await SeedProjectAsync(db, tenantId, "PRJ-ZN-P2");

        var z1 = ProjectZone.Create(
            Guid.NewGuid(), tenantId, project1.Id, "B1", "مبنى 1", ZoneType.Building, "/B1", 1, 1);
        var z2 = ProjectZone.Create(
            Guid.NewGuid(), tenantId, project2.Id, "B1", "مبنى 1", ZoneType.Building, "/B1", 1, 1);

        db.Zones.AddRange(z1, z2);
        await db.SaveChangesAsync();

        var count = await db.Zones.CountAsync(z => z.Code == "B1" && (z.ProjectId == project1.Id || z.ProjectId == project2.Id));
        Assert.Equal(2, count);
    }

    [DockerFact]
    public async Task Archive_Zone_And_Verify_Status()
    {
        await using var provider = BuildAppServiceProvider();
        var tenantId = TenantId.New();

        using var scope = provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        var project = await SeedProjectAsync(db, tenantId, "PRJ-ZN-ARC");

        var zone = ProjectZone.Create(
            Guid.NewGuid(), tenantId, project.Id, "Z-ARC", "منطقة", ZoneType.Area, "/Z-ARC", 1, 1);
        db.Zones.Add(zone);
        await db.SaveChangesAsync();

        zone.Archive();
        await db.SaveChangesAsync();

        var reloaded = await db.Zones.AsNoTracking().SingleAsync(z => z.Id == zone.Id);
        Assert.Equal(ZoneStatus.Archived, reloaded.Status);
    }

    [DockerFact]
    public async Task RLS_TenantA_Cannot_See_TenantB_Zones()
    {
        await using var provider = BuildAppServiceProvider();
        var tenantA = TenantId.New();
        var tenantB = TenantId.New();

        using (var scopeA = provider.CreateScope())
        {
            scopeA.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenantA);
            var dbA = scopeA.ServiceProvider.GetRequiredService<CoreDbContext>();
            var projectA = await SeedProjectAsync(dbA, tenantA, "PRJ-RLS-A");
            dbA.Zones.Add(ProjectZone.Create(
                Guid.NewGuid(), tenantA, projectA.Id, "A-B1", "مبنى A", ZoneType.Building, "/A-B1", 1, 1));
            await dbA.SaveChangesAsync();
        }

        using (var scopeB = provider.CreateScope())
        {
            scopeB.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenantB);
            var dbB = scopeB.ServiceProvider.GetRequiredService<CoreDbContext>();
            var projectB = await SeedProjectAsync(dbB, tenantB, "PRJ-RLS-B");
            dbB.Zones.Add(ProjectZone.Create(
                Guid.NewGuid(), tenantB, projectB.Id, "B-B1", "مبنى B", ZoneType.Building, "/B-B1", 1, 1));
            await dbB.SaveChangesAsync();

            var visible = await dbB.Zones.ToListAsync();
            Assert.All(visible, z => Assert.Equal(tenantB, z.TenantId));
            Assert.DoesNotContain(visible, z => z.Code == "A-B1");
        }
    }

    [DockerFact]
    public async Task Migration_AddZones_Applies_And_RLS_Works()
    {
        await using var conn = new NpgsqlConnection(fixture.AdminConnectionString);
        await conn.OpenAsync();

        await using (var rlsCmd = conn.CreateCommand())
        {
            rlsCmd.CommandText = """
                SELECT c.relrowsecurity, c.relforcerowsecurity
                FROM pg_class c
                JOIN pg_namespace n ON n.oid = c.relnamespace
                WHERE n.nspname = 'core' AND c.relname = 'zones';
                """;
            await using var reader = await rlsCmd.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            Assert.True(reader.GetBoolean(0));
            Assert.True(reader.GetBoolean(1));
        }

        await using var provider = BuildAppServiceProvider();
        var tenantId = TenantId.New();

        using var scope = provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        var project = await SeedProjectAsync(db, tenantId, "PRJ-FK-ZN");

        // Assigning non-existent ZoneId on WorkPackage must fail FK constraint fk_work_packages_zones_zone_id
        var invalidWp = WorkPackage.Create(
            Guid.NewGuid(), tenantId, project.Id, ProjectStatus.Setup,
            Guid.NewGuid(), "WP-FK", "بند", "Work Package",
            ProgressMethod.Quantity, false, zoneId: Guid.NewGuid());
        db.WorkPackages.Add(invalidWp);

        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        var pgEx = Assert.IsType<PostgresException>(ex.InnerException);
        Assert.Equal("23503", pgEx.SqlState);
        Assert.Equal("fk_work_packages_zones_zone_id", pgEx.ConstraintName);
    }

    [DockerFact]
    public async Task ZoneService_Hierarchy_Move_Archive_And_ZoneDirectoryAdapter_WorkEndToEnd()
    {
        await using var provider = BuildAppServiceProvider();
        var tenantId = TenantId.New();
        var actorId = Guid.NewGuid();

        using var scope = provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        var service = scope.ServiceProvider.GetRequiredService<IZoneService>();
        var directory = scope.ServiceProvider.GetRequiredService<IZoneDirectory>();

        var project = await SeedProjectAsync(db, tenantId, "PRJ-SVC-ZN");

        // Build hierarchy: PH1 -> B1, PH1 -> B2 -> B2-F1
        var ph1 = (await service.CreateAsync(actorId, new CreateZoneRequest(project.Id, "PH1", "المرحلة 1", "phase", 1))).Value;
        var b1  = (await service.CreateAsync(actorId, new CreateZoneRequest(project.Id, "B1", "المبنى 1", "building", 1, ParentId: ph1.Id))).Value;
        var b2  = (await service.CreateAsync(actorId, new CreateZoneRequest(project.Id, "B2", "المبنى 2", "building", 2, ParentId: ph1.Id))).Value;
        var f1  = (await service.CreateAsync(actorId, new CreateZoneRequest(project.Id, "B2-F1", "الدور 1", "floor", 1, ParentId: b2.Id))).Value;

        Assert.Equal("/PH1/B2/B2-F1", f1.Path);
        Assert.Equal(3, f1.Depth);

        // IZoneDirectory returns true while active, false for another project
        Assert.True(await directory.IsActiveAsync(project.Id, f1.Id));
        Assert.False(await directory.IsActiveAsync(Guid.NewGuid(), f1.Id));

        // Archiving PH1 with active children fails
        var archiveParent = await service.ArchiveAsync(ph1.Id);
        Assert.True(archiveParent.IsFailure);
        Assert.Equal(CoreErrorCodes.ZoneHasActiveChildren, archiveParent.Error.Code);

        // Cycle prevention: moving PH1 under B2-F1 fails
        var cycleResult = await service.MoveAsync(ph1.Id, new MoveZoneRequest(f1.Id, 1));
        Assert.True(cycleResult.IsFailure);
        Assert.Equal(CoreErrorCodes.ZoneCycle, cycleResult.Error.Code);

        // Move B2 (with child B2-F1) under B1 -> updates paths and depths cleanly
        var moveResult = await service.MoveAsync(b2.Id, new MoveZoneRequest(b1.Id, 1));
        Assert.True(moveResult.IsSuccess);
        Assert.Equal("/PH1/B1/B2", moveResult.Value.Path);
        Assert.Equal(3, moveResult.Value.Depth);

        var movedChild = (await service.GetAsync(f1.Id)).Value;
        Assert.Equal("/PH1/B1/B2/B2-F1", movedChild.Path);
        Assert.Equal(4, movedChild.Depth);

        // Depth > 5 blocked: adding depth 5 child succeeds, depth 6 fails
        var a1 = (await service.CreateAsync(actorId, new CreateZoneRequest(project.Id, "A1", "منطقة 1", "area", 1, ParentId: f1.Id))).Value;
        Assert.Equal(5, a1.Depth);
        var tooDeep = await service.CreateAsync(actorId, new CreateZoneRequest(project.Id, "U1", "وحدة 1", "unit", 1, ParentId: a1.Id));
        Assert.True(tooDeep.IsFailure);
        Assert.Equal(CoreErrorCodes.ZoneDepthExceeded, tooDeep.Error.Code);

        // A zone with a live work package can be moved but not archived (BR-COR-18)
        Assert.True((await service.ArchiveAsync(a1.Id)).IsSuccess);
        db.WorkPackages.Add(WorkPackage.Create(
            Guid.NewGuid(), tenantId, project.Id, ProjectStatus.Setup,
            Guid.NewGuid(), "WP-ZN-1", "بند", "Zone WP", ProgressMethod.Quantity, false, zoneId: f1.Id));
        await db.SaveChangesAsync();

        var archiveUsed = await service.ArchiveAsync(f1.Id);
        Assert.True(archiveUsed.IsFailure);
        Assert.Equal(CoreErrorCodes.ZoneInUse, archiveUsed.Error.Code);

        var moveUsed = await service.MoveAsync(f1.Id, new MoveZoneRequest(ph1.Id, 1));
        Assert.True(moveUsed.IsSuccess);
        Assert.Equal("/PH1/B2-F1", moveUsed.Value.Path);

        // Floor generator: one basement, ground + 2 floors, roof; running it twice is refused
        var floors = await service.GenerateFloorsAsync(
            actorId, project.Id, new GenerateFloorsRequest(b1.Id, Basements: 1, Floors: 2, Roof: true));
        Assert.True(floors.IsSuccess);
        Assert.Equal(["B1-B1", "B1-F0", "B1-F1", "B1-F2", "B1-RF"], floors.Value.Select(z => z.Code));
        Assert.Equal([-1, 0, 1, 2, 3], floors.Value.Select(z => z.LevelNo!.Value));
        Assert.All(floors.Value, z => Assert.Equal("/PH1/B1/" + z.Code, z.Path));

        var again = await service.GenerateFloorsAsync(
            actorId, project.Id, new GenerateFloorsRequest(b1.Id, Basements: 0, Floors: 1));
        Assert.Equal(CoreErrorCodes.ZoneCodeDuplicate, again.Error.Code);

        var notABuilding = await service.GenerateFloorsAsync(
            actorId, project.Id, new GenerateFloorsRequest(ph1.Id, Basements: 0, Floors: 1));
        Assert.Equal(CoreErrorCodes.ZoneParentInvalid, notABuilding.Error.Code);
    }

    [DockerFact]
    public async Task ZoneHttpEndpoints_Swagger_Auth_Crud_And_IfMatch_WorkEndToEnd()
    {
        await using var hostFixture = new ZoneHttpPostgresFixture();
        await hostFixture.InitializeAsync();

        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:Default"] = hostFixture.AppConnectionString
                });
            });
        });

        // 1. Verify /openapi/v1.json includes Zone endpoints
        var anonClient = factory.CreateClient();
        var openApiResp = await anonClient.GetAsync("/openapi/v1.json");
        Assert.Equal(HttpStatusCode.OK, openApiResp.StatusCode);
        var openApiJson = await openApiResp.Content.ReadAsStringAsync();
        Assert.Contains("\"/api/v1/core/projects/{id}/zones\"", openApiJson, StringComparison.Ordinal);
        Assert.Contains("\"/api/v1/core/zones/{zid}\"", openApiJson, StringComparison.Ordinal);

        // 2. Seed tenant, project, user with core.zone.view + core.zone.manage
        var tenantId = Guid.NewGuid();
        var tenantIdVo = TenantId.From(tenantId);
        var userId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        Guid projectId;

        using (var scope = factory.Services.CreateScope())
        {
            var platformDb = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();
            var coreDb = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            var tenantSetter = scope.ServiceProvider.GetRequiredService<ITenantSetter>();
            using var _ = tenantSetter.BeginScope(tenantIdVo);

            var tenant = Tenant.Create(tenantId, "zn-" + tenantId.ToString("N")[..8], "شركة", "Zone Co", "growth");
            tenant.Activate();
            platformDb.Tenants.Add(tenant);
            await platformDb.SaveChangesAsync();

            var user = User.Create(userId, tenantIdVo, $"zn-{userId:N}@acme.test", "مستخدم", "Zone User");
            user.SetPassword("hashed_pw", now);
            platformDb.Users.Add(user);

            var role = Role.CreateSystem(
                Guid.NewGuid(), tenantIdVo, "zone_role_" + Guid.NewGuid().ToString("N")[..6],
                "دور", "Zone Role", "Zone tester", Role.AudienceInternal, false, now);
            platformDb.Roles.Add(role);

            foreach (var code in new[] { CorePermissions.ZoneView, CorePermissions.ZoneManage })
            {
                var perm = await platformDb.Permissions.SingleAsync(p => p.Code == code);
                platformDb.RolePermissions.Add(RolePermission.Create(
                    Guid.NewGuid(), tenantIdVo, role.Id, perm.Id, FieldScope.All, now));
            }

            platformDb.UserRoles.Add(UserRole.Create(
                Guid.NewGuid(), tenantIdVo, userId, role.Id, null, null, now, null));
            await platformDb.SaveChangesAsync();

            var project = Project.Create(Guid.NewGuid(), tenantIdVo, "PRJ-HTTP-Z", "مشروع", ProjectType.Commercial, "SAR");
            coreDb.Projects.Add(project);
            await coreDb.SaveChangesAsync();
            projectId = project.Id;

            // The project access gate (BR-PLT-12) only lets a member through, and in production the
            // creator becomes a member when the Worker consumes core.project.created.v1. This test
            // hosts the API alone, so that membership has to be seeded here or every zone call 404s.
            platformDb.ProjectMembers.Add(ProjectMember.Create(
                Guid.NewGuid(), tenantIdVo, projectId, userId,
                Array.Empty<string>(), ProjectMember.EmptyLimitsJson,
                canSeeCosts: null, addedBy: userId, nowUtc: now));
            await platformDb.SaveChangesAsync();
        }

        string token;
        using (var scope = factory.Services.CreateScope())
        {
            var tokenService = scope.ServiceProvider.GetRequiredService<ITokenService>();
            token = tokenService.GenerateAccessToken(
                UserId.From(userId), tenantIdVo, $"zn-{userId:N}@acme.test",
                Array.Empty<string>(), Array.Empty<string>());
        }

        // Unauthenticated -> 401
        var unauthResp = await anonClient.GetAsync($"/api/v1/core/projects/{projectId}/zones");
        Assert.Equal(HttpStatusCode.Unauthorized, unauthResp.StatusCode);

        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // 3. POST create root zone -> 201 Created + ETag
        var createResp = await client.PostAsJsonAsync(
            $"/api/v1/core/projects/{projectId}/zones",
            new CreateZoneRequest(projectId, "B3", "المبنى B3", "building", 1, NameEn: "Building B3"));
        Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);
        var created = await createResp.Content.ReadFromJsonAsync<ZoneSummary>();
        Assert.NotNull(created);
        Assert.Equal("/B3", created.Path);
        var etag = createResp.Headers.ETag?.Tag;
        Assert.Equal(ETagHelper.ToETag(created.RowVersion), etag);

        // 4. GET tree -> 200 OK
        var treeResp = await client.GetAsync($"/api/v1/core/projects/{projectId}/zones");
        Assert.Equal(HttpStatusCode.OK, treeResp.StatusCode);
        var tree = await treeResp.Content.ReadFromJsonAsync<List<ZoneSummary>>();
        Assert.Single(tree!);

        // 5. PATCH rename with stale ETag -> 412; valid ETag -> 200
        var stalePatch = new HttpRequestMessage(HttpMethod.Patch, $"/api/v1/core/zones/{created.Id}");
        stalePatch.Headers.TryAddWithoutValidation("If-Match", "\"999999\"");
        stalePatch.Content = JsonContent.Create(new RenameZoneRequest("برج 3", "Tower 3"));
        var staleResp = await client.SendAsync(stalePatch);
        Assert.Equal(HttpStatusCode.PreconditionFailed, staleResp.StatusCode);

        var validPatch = new HttpRequestMessage(HttpMethod.Patch, $"/api/v1/core/zones/{created.Id}");
        validPatch.Headers.TryAddWithoutValidation("If-Match", etag!);
        validPatch.Content = JsonContent.Create(new RenameZoneRequest("برج 3", "Tower 3"));
        var validPatchResp = await client.SendAsync(validPatch);
        Assert.Equal(HttpStatusCode.OK, validPatchResp.StatusCode);
        var renamed = await validPatchResp.Content.ReadFromJsonAsync<ZoneSummary>();
        Assert.Equal("برج 3", renamed!.NameAr);

        // 6. POST archive -> 200 OK
        var archiveResp = await client.PostAsync($"/api/v1/core/zones/{created.Id}/archive", null);
        Assert.Equal(HttpStatusCode.OK, archiveResp.StatusCode);
        var archived = await archiveResp.Content.ReadFromJsonAsync<ZoneSummary>();
        Assert.Equal("archived", archived!.Status);
    }

    private sealed class FixedUserContext(Guid userId) : IUserContext
    {
        public bool IsAuthenticated => true;
        public Guid? UserId => userId;
    }

    private sealed class ZoneHttpPostgresFixture : IAsyncLifetime
    {
        private const string AppPassword = "app_dev_pw";
        private PostgreSqlContainer? _container;
        public string AdminConnectionString => _container?.GetConnectionString() ?? string.Empty;

        public string AppConnectionString
        {
            get
            {
                var csb = new NpgsqlConnectionStringBuilder(AdminConnectionString)
                {
                    Username = "app",
                    Password = AppPassword
                };
                return csb.ConnectionString;
            }
        }

        public async Task InitializeAsync()
        {
            _container = new PostgreSqlBuilder("postgres:17-alpine")
                .WithDatabase("construction_zone_http_test")
                .WithUsername("postgres")
                .WithPassword("postgres_dev")
                .Build();
            await _container.StartAsync();

            await using (var conn = new NpgsqlConnection(AdminConnectionString))
            {
                await conn.OpenAsync();
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = $"""
                    DO $$
                    BEGIN
                        IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = 'app') THEN
                            CREATE ROLE app LOGIN PASSWORD '{AppPassword}' NOSUPERUSER NOBYPASSRLS;
                        END IF;
                    END $$;
                    GRANT CONNECT ON DATABASE construction_zone_http_test TO app;
                    CREATE SCHEMA IF NOT EXISTS platform;
                    CREATE SCHEMA IF NOT EXISTS core;
                    GRANT USAGE ON SCHEMA platform, core TO app;
                    ALTER DEFAULT PRIVILEGES IN SCHEMA platform GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO app;
                    ALTER DEFAULT PRIVILEGES IN SCHEMA platform GRANT USAGE, SELECT ON SEQUENCES TO app;
                    ALTER DEFAULT PRIVILEGES IN SCHEMA core GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO app;
                    ALTER DEFAULT PRIVILEGES IN SCHEMA core GRANT USAGE, SELECT ON SEQUENCES TO app;
                    """;
                await cmd.ExecuteNonQueryAsync();
            }

            var platformOptions = new DbContextOptionsBuilder<PlatformDbContext>()
                .UseNpgsql(AdminConnectionString, n => n.MigrationsHistoryTable("__ef_migrations_history", PlatformDbContext.Schema))
                .UseSnakeCaseNamingConvention()
                .Options;
            await using (var pCtx = new PlatformDbContext(platformOptions, new SettableTenantContext()))
            {
                await pCtx.Database.MigrateAsync();
            }

            var coreOptions = new DbContextOptionsBuilder<CoreDbContext>()
                .UseNpgsql(AdminConnectionString, n => n.MigrationsHistoryTable("__ef_migrations_history", CoreDbContext.Schema))
                .UseSnakeCaseNamingConvention()
                .Options;
            await using (var cCtx = new CoreDbContext(coreOptions, new SettableTenantContext()))
            {
                await cCtx.Database.MigrateAsync();
            }

            await using (var conn = new NpgsqlConnection(AdminConnectionString))
            {
                await conn.OpenAsync();
                await using var grant = conn.CreateCommand();
                grant.CommandText = """
                    GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA platform, core TO app;
                    GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA platform, core TO app;
                    """;
                await grant.ExecuteNonQueryAsync();
            }
        }

        public async Task DisposeAsync()
        {
            if (_container is not null)
            {
                await _container.DisposeAsync();
            }
        }
    }
}
