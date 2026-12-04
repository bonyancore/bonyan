using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Construction.Core.Infrastructure.Persistence;
using Construction.Kernel;
using Construction.Kernel.Identity;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts;
using Construction.Platform.Contracts.Entitlements;
using Construction.Platform.Core.Domain.Entitlements;
using Construction.Platform.Core.Domain.Identity;
using Construction.Platform.Core.Domain.Tenancy;
using Construction.Platform.Infrastructure.Identity;
using Construction.Platform.Infrastructure.Persistence;
using Construction.Procurement.Infrastructure.Persistence;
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
/// End-to-end HTTP integration tests for PLT-110 over the real ASP.NET Core middleware pipeline + PostgreSQL 17:
/// - GET /api/v1/platform/entitlements/me (401 unauthenticated, 200 for any authenticated tenant user)
/// - BR-CTL-06 gate ordering: TenantSuspensionMiddleware (403 tenant_suspended) -> EntitlementGateMiddleware -> Authorization
/// - Missing / suspended non-foundation module -> 403 platform.module_not_enabled
/// - ReadOnly / expired non-foundation module -> GET passes gate, POST blocked with 403 platform.module_read_only
/// - Foundation modules (platform, core) always pass gate
/// </summary>
public sealed class EntitlementGateHttpIntegrationTests : IAsyncLifetime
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
            .WithDatabase("bonyan_plt110_http")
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
                GRANT CONNECT ON DATABASE bonyan_plt110_http TO app;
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
                REVOKE INSERT, UPDATE, DELETE ON TABLE platform.section_catalog, platform.module_catalog, platform.plan_module_defaults FROM app;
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
    public async Task EntitlementGate_EnforcesSnapshot_NotEnabled_ReadOnly_Suspended_AndTenantSuspensionOrder()
    {
        await using var factory = CreateFactory();
        var tenantId = Ids.New();
        var tenantIdVo = TenantId.From(tenantId);
        var userId = Ids.New();
        string bearerToken;

        // Seed active tenant + user (NO procurement entitlement yet!)
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();
            var tenantSetter = scope.ServiceProvider.GetRequiredService<ITenantSetter>();
            var tokenService = scope.ServiceProvider.GetRequiredService<ITokenService>();
            var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();

            var tenant = Tenant.Create(tenantId, "plt110-http", "شركة الاختبار", "PLT110 HTTP Co", "starter");
            typeof(Tenant).GetProperty(nameof(Tenant.Status))!.SetValue(tenant, "active");
            db.Tenants.Add(tenant);
            await db.SaveChangesAsync();

            using (tenantSetter.BeginScope(tenantIdVo))
            {
                var user = User.Create(userId, tenantIdVo, "ent-user@plt110.test", "مستخدم", "Ent User");
                user.SetPassword(hasher.HashPassword("StrongP@ss123!"), DateTimeOffset.UtcNow);
                db.Users.Add(user);
                await db.SaveChangesAsync();

                bearerToken = tokenService.GenerateAccessToken(UserId.From(userId), tenantIdVo, user.Email, [], []);
            }
        }

        using var client = factory.CreateClient();

        // 1. GET /api/v1/platform/entitlements/me -> 401 when unauthenticated
        var unauthMe = await client.GetAsync("/api/v1/platform/entitlements/me");
        Assert.Equal(HttpStatusCode.Unauthorized, unauthMe.StatusCode);

        // 2. GET /api/v1/platform/entitlements/me -> 200 for authenticated user (even with zero roles)
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", bearerToken);
        var authMe = await client.GetAsync("/api/v1/platform/entitlements/me");
        Assert.Equal(HttpStatusCode.OK, authMe.StatusCode);

        var snapshot = await authMe.Content.ReadFromJsonAsync<EntitlementSnapshotDto>(JsonOptions);
        Assert.NotNull(snapshot);
        Assert.Equal(tenantId, snapshot!.TenantId);
        Assert.Equal(6, snapshot.Sections.Count);
        Assert.Contains(snapshot.Modules, m => m.ModuleCode == "platform" && m.EffectiveStatus == EffectiveEntitlementStatus.Active);
        Assert.Contains(snapshot.Modules, m => m.ModuleCode == "core" && m.EffectiveStatus == EffectiveEntitlementStatus.Active);
        Assert.Contains(snapshot.Modules, m => m.ModuleCode == "procurement" && m.EffectiveStatus == EffectiveEntitlementStatus.NotEnabled);

        // 3. Unentitled procurement -> 403 platform.module_not_enabled BEFORE RBAC authorization (BR-CTL-06)
        var samplePrUrl = $"/api/v1/procurement/purchase-requests/{Guid.NewGuid()}";
        var procGetNotEnabled = await client.GetAsync(samplePrUrl);
        Assert.Equal(HttpStatusCode.Forbidden, procGetNotEnabled.StatusCode);
        Assert.Equal(PlatformErrorCodes.ModuleNotEnabled, await ReadErrorCodeAsync(procGetNotEnabled));

        var procPostNotEnabled = await client.PostAsJsonAsync("/api/v1/procurement/purchase-requests", new { });
        Assert.Equal(HttpStatusCode.Forbidden, procPostNotEnabled.StatusCode);
        Assert.Equal(PlatformErrorCodes.ModuleNotEnabled, await ReadErrorCodeAsync(procPostNotEnabled));

        // 4. Set procurement to ReadOnly (via expired ends_on yesterday!) and invalidate cache
        await UpsertProcurementEntitlementAsync(tenantId, "active", DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-10)), DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-2)));
        using (var scope = factory.Services.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<IEntitlementService>().InvalidateTenantCache(tenantId);
        }

        // POST on ReadOnly module -> 403 platform.module_read_only
        var procPostReadOnly = await client.PostAsJsonAsync("/api/v1/procurement/purchase-requests", new { });
        Assert.Equal(HttpStatusCode.Forbidden, procPostReadOnly.StatusCode);
        Assert.Equal(PlatformErrorCodes.ModuleReadOnly, await ReadErrorCodeAsync(procPostReadOnly));

        // GET on ReadOnly module -> passes EntitlementGateMiddleware (reaches RBAC authz, NOT platform.module_read_only/not_enabled)
        var procGetReadOnly = await client.GetAsync(samplePrUrl);
        Assert.NotEqual(PlatformErrorCodes.ModuleReadOnly, await ReadErrorCodeAsync(procGetReadOnly));
        Assert.NotEqual(PlatformErrorCodes.ModuleNotEnabled, await ReadErrorCodeAsync(procGetReadOnly));

        // 5. Set procurement to Suspended -> GET and POST both return 403 platform.module_not_enabled
        await UpsertProcurementEntitlementAsync(tenantId, "suspended", DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-10)), null);
        using (var scope = factory.Services.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<IEntitlementService>().InvalidateTenantCache(tenantId);
        }

        var procGetSuspended = await client.GetAsync(samplePrUrl);
        Assert.Equal(HttpStatusCode.Forbidden, procGetSuspended.StatusCode);
        Assert.Equal(PlatformErrorCodes.ModuleNotEnabled, await ReadErrorCodeAsync(procGetSuspended));

        // 6. Suspend the tenant -> TenantSuspensionMiddleware runs BEFORE EntitlementGateMiddleware (BR-CTL-06)
        await using (var conn = new NpgsqlConnection(_adminConnStr))
        {
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand($"UPDATE platform.tenants SET status = 'suspended' WHERE id = '{tenantId}';", conn);
            await cmd.ExecuteNonQueryAsync();
        }

        var suspendedTenantResp = await client.GetAsync(samplePrUrl);
        Assert.Equal(HttpStatusCode.Forbidden, suspendedTenantResp.StatusCode);
        Assert.Equal("platform.tenant_suspended", await ReadErrorCodeAsync(suspendedTenantResp));
    }

    private async Task UpsertProcurementEntitlementAsync(Guid tenantId, string status, DateOnly startsOn, DateOnly? endsOn)
    {
        await using var conn = new NpgsqlConnection(_adminConnStr);
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO platform.tenant_module_entitlements (
                id, tenant_id, module_code, source, plan_code, status,
                starts_on, ends_on, limits_override, features_add, features_remove,
                created_at, updated_at
            )
            VALUES (
                gen_random_uuid(), @tid, 'procurement', 'plan', 'starter', @status,
                @startsOn, @endsOn, '{}'::jsonb, '{}'::text[], '{}'::text[],
                now(), now()
            )
            ON CONFLICT (tenant_id, module_code) DO UPDATE SET
                status = EXCLUDED.status,
                starts_on = EXCLUDED.starts_on,
                ends_on = EXCLUDED.ends_on,
                updated_at = now();

            UPDATE platform.tenants
            SET entitlements_version = entitlements_version + 1
            WHERE id = @tid;
            """;
        cmd.Parameters.AddWithValue("tid", tenantId);
        cmd.Parameters.AddWithValue("status", status);
        cmd.Parameters.AddWithValue("startsOn", startsOn);
        cmd.Parameters.AddWithValue("endsOn", (object?)endsOn ?? DBNull.Value);
        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task<string?> ReadErrorCodeAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        if (string.IsNullOrWhiteSpace(body))
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("code", out var codeProp))
            {
                return codeProp.GetString();
            }
        }
        catch (JsonException)
        {
        }

        return null;
    }
}
