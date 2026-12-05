using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Construction.Core.Contracts;
using Construction.Core.Contracts.Dtos;
using Construction.Core.Contracts.Events;
using Construction.Core.Infrastructure.Persistence;
using Construction.Kernel;
using Construction.Kernel.Identity;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Persistence;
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

namespace Construction.Core.Integration.Tests;

public sealed class CoreHttpPostgresFixture : IAsyncLifetime
{
    public const string AppPassword = "app_dev_pw";

    public PostgreSqlContainer? Container { get; private set; }
    public string AdminConnectionString => Container?.GetConnectionString() ?? string.Empty;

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
        if (!string.Equals(
                Environment.GetEnvironmentVariable("INTEGRATION_TESTS_ENABLED"),
                "true",
                StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        Container = new PostgreSqlBuilder("postgres:17-alpine")
            .WithDatabase("construction_core_e2e_test")
            .WithUsername("postgres")
            .WithPassword("postgres_dev")
            .Build();

        await Container.StartAsync();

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

                GRANT CONNECT ON DATABASE construction_core_e2e_test TO app;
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

        // Apply Platform and Core migrations
        var platformOptions = new DbContextOptionsBuilder<PlatformDbContext>()
            .UseNpgsql(
                AdminConnectionString,
                n => n.MigrationsHistoryTable("__ef_migrations_history", PlatformDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .Options;

        await using (var platformCtx = new PlatformDbContext(platformOptions, new Construction.Persistence.Tenancy.SettableTenantContext()))
        {
            await platformCtx.Database.MigrateAsync();
        }

        var coreOptions = new DbContextOptionsBuilder<CoreDbContext>()
            .UseNpgsql(
                AdminConnectionString,
                n => n.MigrationsHistoryTable("__ef_migrations_history", CoreDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .Options;

        await using (var coreCtx = new CoreDbContext(coreOptions, new Construction.Persistence.Tenancy.SettableTenantContext()))
        {
            await coreCtx.Database.MigrateAsync();
        }

        await using (var conn = new NpgsqlConnection(AdminConnectionString))
        {
            await conn.OpenAsync();
            await using var grantCmd = conn.CreateCommand();
            grantCmd.CommandText = """
                GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA platform, core TO app;
                GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA platform, core TO app;
                """;
            await grantCmd.ExecuteNonQueryAsync();
        }
    }

    public async Task DisposeAsync()
    {
        if (Container is not null)
        {
            await Container.DisposeAsync();
        }
    }
}

[Trait("Category", "Integration")]
public sealed class CoreEndToEndHttpTests(CoreHttpPostgresFixture fixture)
    : IClassFixture<CoreHttpPostgresFixture>
{
    private WebApplicationFactory<Program> CreateFactory()
    {
        return new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:Default"] = fixture.AppConnectionString,
                    // Bank account fingerprints require a provisioned key; the protector fails closed without it.
                    ["Core:Parties:BankAccountFingerprintKey"] = "integration-test-fingerprint-key-0123456789abcdef"
                });
            });
        });
    }

    internal static async Task<(Guid TenantId, Guid UserId, string Token)> SeedTenantUserAsync(
        IServiceProvider sp,
        params string[] permissionCodes)
    {
        var tenantId = Guid.NewGuid();
        var tenantIdVo = TenantId.From(tenantId);
        var userId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        using var scope = sp.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();
        var tenantSetter = scope.ServiceProvider.GetRequiredService<ITenantSetter>();
        using var _ = tenantSetter.BeginScope(tenantIdVo);

        var tenant = Tenant.Create(
            tenantId,
            "core-e2e-" + tenantId.ToString("N")[..8],
            "شركة اختبار",
            "E2E Construction Co",
            "growth");
        db.Tenants.Add(tenant);
        await db.SaveChangesAsync();

        var user = User.Create(
            userId,
            tenantIdVo,
            $"core-e2e-{userId:N}@acme.test",
            "مستخدم اختبار",
            "E2E User");
        user.SetPassword("hashed_pw", now);
        db.Users.Add(user);

        if (permissionCodes.Length > 0)
        {
            var role = Role.CreateSystem(
                Guid.NewGuid(),
                tenantIdVo,
                "custom_core_e2e_" + Guid.NewGuid().ToString("N")[..6],
                "دور",
                "Core E2E Role",
                "E2E role",
                Role.AudienceInternal,
                false,
                now);
            db.Roles.Add(role);

            foreach (var code in permissionCodes)
            {
                var perm = await db.Permissions.SingleAsync(p => p.Code == code);
                db.RolePermissions.Add(RolePermission.Create(
                    Guid.NewGuid(), tenantIdVo, role.Id, perm.Id, FieldScope.All, now));
            }

            db.UserRoles.Add(UserRole.Create(
                Guid.NewGuid(), tenantIdVo, userId, role.Id, null, null, now, null));
        }

        await db.SaveChangesAsync();

        var tokenService = scope.ServiceProvider.GetRequiredService<ITokenService>();
        var token = tokenService.GenerateAccessToken(
            UserId.From(userId),
            tenantIdVo,
            user.Email,
            roles: Array.Empty<string>(),
            permissions: Array.Empty<string>());

        return (tenantId, userId, token);
    }

    /// <summary>
    /// Seeds an additional user inside an existing tenant, with the given permissions.
    /// Needed wherever separation of duties is enforced: the verifier must not be the creator,
    /// so a test that verifies an account has to act as somebody other than the person who added it.
    /// </summary>
    internal static async Task<(Guid UserId, string Token)> SeedSecondUserAsync(
        IServiceProvider sp,
        Guid tenantId,
        params string[] permissionCodes)
    {
        var tenantIdVo = TenantId.From(tenantId);
        var userId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        using var scope = sp.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();
        var tenantSetter = scope.ServiceProvider.GetRequiredService<ITenantSetter>();
        using var _ = tenantSetter.BeginScope(tenantIdVo);

        var user = User.Create(
            userId,
            tenantIdVo,
            $"core-e2e-verifier-{userId:N}@acme.test",
            "مستخدم تحقق",
            "E2E Verifier");
        user.SetPassword("hashed_pw", now);
        db.Users.Add(user);

        if (permissionCodes.Length > 0)
        {
            var role = Role.CreateSystem(
                Guid.NewGuid(),
                tenantIdVo,
                "custom_core_e2e_verifier_" + Guid.NewGuid().ToString("N")[..6],
                "دور",
                "Core E2E Verifier Role",
                "E2E verifier role",
                Role.AudienceInternal,
                false,
                now);
            db.Roles.Add(role);

            foreach (var code in permissionCodes)
            {
                var perm = await db.Permissions.SingleAsync(p => p.Code == code);
                db.RolePermissions.Add(RolePermission.Create(
                    Guid.NewGuid(), tenantIdVo, role.Id, perm.Id, FieldScope.All, now));
            }

            db.UserRoles.Add(UserRole.Create(
                Guid.NewGuid(), tenantIdVo, userId, role.Id, null, null, now, null));
        }

        await db.SaveChangesAsync();

        var tokenService = scope.ServiceProvider.GetRequiredService<ITokenService>();
        var token = tokenService.GenerateAccessToken(
            UserId.From(userId),
            tenantIdVo,
            user.Email,
            roles: Array.Empty<string>(),
            permissions: Array.Empty<string>());

        return (userId, token);
    }

    /// <summary>
    /// Makes a user an active member of a project. The project access gate (BR-PLT-12) only admits
    /// members, and in production the creator becomes one when the Worker consumes
    /// <c>core.project.created.v1</c>. Tests that host the API alone must seed it explicitly.
    ///
    /// <para>
    /// The membership carries no role codes on purpose. BR-PLT-10 narrows a member's tenant roles to
    /// their project role codes when that list is non-empty, and these tests grant permissions through
    /// a generated tenant role. An empty list keeps the membership to what it is here: project access,
    /// with the tenant role still deciding the permissions.
    /// </para>
    /// </summary>
    internal static async Task SeedProjectMemberAsync(
        IServiceProvider sp, Guid tenantId, Guid projectId, Guid userId)
    {
        var tenantIdVo = TenantId.From(tenantId);
        var now = DateTimeOffset.UtcNow;

        using var scope = sp.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();
        var tenantSetter = scope.ServiceProvider.GetRequiredService<ITenantSetter>();
        using var _ = tenantSetter.BeginScope(tenantIdVo);

        db.ProjectMembers.Add(ProjectMember.Create(
            Guid.NewGuid(), tenantIdVo, projectId, userId,
            Array.Empty<string>(), ProjectMember.EmptyLimitsJson,
            canSeeCosts: null, addedBy: userId, nowUtc: now));

        await db.SaveChangesAsync();
    }

    [DockerFact]
    public async Task OpenApi_IncludesCoreRoutes_And_OutboxEventTypesAreRegistered()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();

        var response = await client.GetAsync("/openapi/v1.json");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var json = await response.Content.ReadAsStringAsync();
        Assert.Contains("\"/api/v1/core/projects\"", json, StringComparison.Ordinal);
        Assert.Contains("\"/api/v1/core/projects/{id}\"", json, StringComparison.Ordinal);
        Assert.Contains("\"/api/v1/core/projects/{id}/activate\"", json, StringComparison.Ordinal);
        Assert.Contains("\"/api/v1/core/work-packages\"", json, StringComparison.Ordinal);
        Assert.Contains("\"/api/v1/core/work-packages/{id}/activate\"", json, StringComparison.Ordinal);

        // DoD: the party surface must be discoverable in Swagger, including the endpoints added
        // for the merge audit trail and identifier removal.
        Assert.Contains("\"/api/v1/core/parties\"", json, StringComparison.Ordinal);
        Assert.Contains("\"/api/v1/core/parties/{id}\"", json, StringComparison.Ordinal);
        Assert.Contains("\"/api/v1/core/parties/{id}/block\"", json, StringComparison.Ordinal);
        Assert.Contains("\"/api/v1/core/parties/{id}/bank-accounts\"", json, StringComparison.Ordinal);
        Assert.Contains("\"/api/v1/core/parties/{id}/merge\"", json, StringComparison.Ordinal);
        Assert.Contains("\"/api/v1/core/parties/merge-log\"", json, StringComparison.Ordinal);
        Assert.Contains("\"/api/v1/core/parties/{id}/identifiers/{identifierId}\"", json, StringComparison.Ordinal);

        var registrations = factory.Services.GetServices<IOutboxEventTypeRegistration>();
        var testRegistrar = new TestRegistrar();
        foreach (var registration in registrations)
        {
            registration.RegisterEventTypes(testRegistrar);
        }

        Assert.Equal(typeof(ProjectCreatedV1), testRegistrar.Types["core.project.created.v1"]);
        Assert.Equal(typeof(WorkPackageCreatedV1), testRegistrar.Types["core.work_package.created.v1"]);
    }

    [DockerFact]
    public async Task FraudUnblock_RequiresOwnerExecutivePermission_AndPartyEventsAreTransactional()
    {
        await using var factory = CreateFactory();
        var (tenantId, userId, token) = await SeedTenantUserAsync(
            factory.Services,
            CorePermissions.PartyCreate,
            CorePermissions.PartyView,
            CorePermissions.PartyApprove,
            CorePermissions.PartyBlock,
            CorePermissions.PartyUnblock);

        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var createdResponse = await client.PostAsJsonAsync(
            "/api/v1/core/parties",
            new CreatePartyRequest("company", "SA", NameEn: "Fraud Hold Test", InitialStatus: "active"));
        Assert.Equal(HttpStatusCode.Created, createdResponse.StatusCode);
        var created = await createdResponse.Content.ReadFromJsonAsync<PartySummary>();
        Assert.NotNull(created);
        Assert.Equal("active", created.Status);
        var initialEtag = createdResponse.Headers.ETag?.Tag;
        Assert.NotNull(initialEtag);

        var blockRequest = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/core/parties/{created.Id}/block")
        {
            Content = JsonContent.Create(new BlockPartyRequest("all", "fraud_suspected"))
        };
        blockRequest.Headers.TryAddWithoutValidation("If-Match", initialEtag);
        var blockedResponse = await client.SendAsync(blockRequest);
        Assert.Equal(HttpStatusCode.OK, blockedResponse.StatusCode);
        var blockedEtag = blockedResponse.Headers.ETag?.Tag;
        Assert.NotNull(blockedEtag);

        var unblockRequest = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/core/parties/{created.Id}/unblock")
        {
            Content = JsonContent.Create(new PartyReasonRequest("reviewed"))
        };
        unblockRequest.Headers.TryAddWithoutValidation("If-Match", blockedEtag);
        var denied = await client.SendAsync(unblockRequest);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);

        await using var conn = new NpgsqlConnection(fixture.AdminConnectionString);
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT type, actor_id FROM platform.outbox WHERE tenant_id = @tenant AND type IN ('core.party.created.v1', 'core.party.blocked.v1') ORDER BY occurred_at";
        cmd.Parameters.AddWithValue("tenant", tenantId);
        await using var reader = await cmd.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal("core.party.created.v1", reader.GetString(0));
        Assert.Equal(userId, reader.GetGuid(1));
        Assert.True(await reader.ReadAsync());
        Assert.Equal("core.party.blocked.v1", reader.GetString(0));
        Assert.Equal(userId, reader.GetGuid(1));
        Assert.False(await reader.ReadAsync());
    }

    [DockerFact]
    public async Task PartyBankAccounts_Store_Ciphertext_Only_And_Reject_Invalid_Iban()
    {
        await using var factory = CreateFactory();
        var (tenantId, _, token) = await SeedTenantUserAsync(
            factory.Services,
            CorePermissions.PartyCreate,
            CorePermissions.PartyView,
            CorePermissions.PartyBankAccountManage,
            CorePermissions.PartyBankAccountVerify);

        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var createdResponse = await client.PostAsJsonAsync(
            "/api/v1/core/parties",
            new CreatePartyRequest("company", "SA", NameEn: "Bank Account Test", InitialStatus: "active"));
        Assert.Equal(HttpStatusCode.Created, createdResponse.StatusCode);
        var created = await createdResponse.Content.ReadFromJsonAsync<PartySummary>();
        Assert.NotNull(created);

        // A wrong check digit must be rejected before anything is stored.
        // The project maps ErrorType.Validation to 422, so that is the expected status here.
        var invalid = await client.PostAsJsonAsync(
            $"/api/v1/core/parties/{created.Id}/bank-accounts",
            new AddPartyBankAccountRequest("Bank", "Acme", "SA0380000000608010167510", "SAR"));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, invalid.StatusCode);

        // Build a valid IBAN that is unique per run, so a shared test database cannot collide.
        static string NewValidIban()
        {
            // 12 random digits: wide enough that repeated runs against a shared database cannot collide.
            var body = "8000000060801016" + Random.Shared.Next(100000, 999999).ToString(CultureInfo.InvariantCulture);
            var rearranged = body + "SA00";
            var digits = new System.Text.StringBuilder();
            foreach (var c in rearranged)
            {
                digits.Append(c >= 'A'
                    ? (c - 'A' + 10).ToString(CultureInfo.InvariantCulture)
                    : c.ToString());
            }
            var remainder = 0;
            foreach (var ch in digits.ToString()) remainder = (remainder * 10 + (ch - '0')) % 97;
            return "SA" + (98 - remainder).ToString("00", CultureInfo.InvariantCulture) + body;
        }

        var iban = NewValidIban();
        var valid = await client.PostAsJsonAsync(
            $"/api/v1/core/parties/{created.Id}/bank-accounts",
            new AddPartyBankAccountRequest("Bank", "Acme", iban, "SAR"));
        var validBody = await valid.Content.ReadAsStringAsync();
        Assert.True(valid.StatusCode == HttpStatusCode.Created,
            $"Expected 201 Created but got {(int)valid.StatusCode}: {validBody}");
        var account = await valid.Content.ReadFromJsonAsync<PartyBankAccountSummary>();
        Assert.NotNull(account);
        Assert.Equal("pending_verification", account.Status);

        // The response must never carry the clear IBAN.
        Assert.DoesNotContain(iban, await valid.Content.ReadAsStringAsync());

        // The stored column must be ciphertext, not the account number.
        await using var conn = new NpgsqlConnection(fixture.AdminConnectionString);
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT encrypted_iban, masked_iban, iban_hash FROM core.party_bank_accounts WHERE tenant_id = @tenant AND id = @id";
        cmd.Parameters.AddWithValue("tenant", tenantId);
        cmd.Parameters.AddWithValue("id", account.Id);
        await using var reader = await cmd.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        var encrypted = reader.GetString(0);
        var masked = reader.GetString(1);
        Assert.NotEqual(iban, encrypted);
        Assert.DoesNotContain(iban, encrypted);
        Assert.StartsWith("****", masked);
        Assert.EndsWith(iban[^4..], masked);
        Assert.False(reader.IsDBNull(2));
    }

    [DockerFact]
    public async Task PartyBankAccount_Cannot_Be_Verified_By_The_User_Who_Added_It()
    {
        await using var factory = CreateFactory();
        var (tenantId, _, token) = await SeedTenantUserAsync(
            factory.Services,
            CorePermissions.PartyCreate,
            CorePermissions.PartyView,
            CorePermissions.PartyBankAccountManage,
            CorePermissions.PartyBankAccountVerify);

        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var createdResponse = await client.PostAsJsonAsync(
            "/api/v1/core/parties",
            new CreatePartyRequest("company", "SA", NameEn: "Self Verify Guard", InitialStatus: "active"));
        Assert.Equal(HttpStatusCode.Created, createdResponse.StatusCode);
        var created = (await createdResponse.Content.ReadFromJsonAsync<PartySummary>())!;

        static string NewValidIban()
        {
            var body = "8000000060801016" + Random.Shared.Next(100000, 999999).ToString(CultureInfo.InvariantCulture);
            var digits = new System.Text.StringBuilder();
            foreach (var c in body + "SA00")
                digits.Append(c >= 'A' ? (c - 'A' + 10).ToString(CultureInfo.InvariantCulture) : c.ToString());
            var remainder = 0;
            foreach (var ch in digits.ToString()) remainder = (remainder * 10 + (ch - '0')) % 97;
            return "SA" + (98 - remainder).ToString("00", CultureInfo.InvariantCulture) + body;
        }

        var addResponse = await client.PostAsJsonAsync(
            $"/api/v1/core/parties/{created.Id}/bank-accounts",
            new AddPartyBankAccountRequest("Bank", "Self Verify Co", NewValidIban(), "SAR"));
        Assert.Equal(HttpStatusCode.Created, addResponse.StatusCode);
        var added = (await addResponse.Content.ReadFromJsonAsync<PartyBankAccountSummary>())!;

        // The same user who added the account must not be able to verify it (BR-COR-26).
        var selfVerify = await client.PostAsync(
            $"/api/v1/core/parties/{created.Id}/bank-accounts/{added.Id}/verify", null);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, selfVerify.StatusCode);

        // The account must still be pending, not silently verified.
        var listResponse = await client.GetAsync($"/api/v1/core/parties/{created.Id}/bank-accounts");
        var list = (await listResponse.Content.ReadFromJsonAsync<List<PartyBankAccountSummary>>())!;
        Assert.Equal("pending_verification", Assert.Single(list).Status);

        // A different user with the verify permission can complete it.
        var (_, verifierToken) = await SeedSecondUserAsync(
            factory.Services, tenantId,
            CorePermissions.PartyView,
            CorePermissions.PartyBankAccountVerify);
        var verifier = factory.CreateClient();
        verifier.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", verifierToken);

        var verifyResponse = await verifier.PostAsync(
            $"/api/v1/core/parties/{created.Id}/bank-accounts/{added.Id}/verify", null);
        Assert.Equal(HttpStatusCode.OK, verifyResponse.StatusCode);
        var verified = (await verifyResponse.Content.ReadFromJsonAsync<PartyBankAccountSummary>())!;
        Assert.Equal("verified", verified.Status);
    }

    [DockerFact]
    public async Task PartyMerge_Moves_Bank_Accounts_To_The_Surviving_Party()
    {
        await using var factory = CreateFactory();
        var (tenantId, _, token) = await SeedTenantUserAsync(
            factory.Services,
            CorePermissions.PartyCreate,
            CorePermissions.PartyView,
            CorePermissions.PartyMerge,
            CorePermissions.PartyBankAccountManage,
            CorePermissions.PartyBankAccountVerify);

        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        async Task<PartySummary> NewParty(string name)
        {
            var response = await client.PostAsJsonAsync("/api/v1/core/parties",
                new CreatePartyRequest("company", "SA", NameEn: name, InitialStatus: "active"));
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            return (await response.Content.ReadFromJsonAsync<PartySummary>())!;
        }

        static string NewValidIban()
        {
            var body = "8000000060801016" + Random.Shared.Next(100000, 999999).ToString(CultureInfo.InvariantCulture);
            var digits = new System.Text.StringBuilder();
            foreach (var c in body + "SA00")
                digits.Append(c >= 'A' ? (c - 'A' + 10).ToString(CultureInfo.InvariantCulture) : c.ToString());
            var remainder = 0;
            foreach (var ch in digits.ToString()) remainder = (remainder * 10 + (ch - '0')) % 97;
            return "SA" + (98 - remainder).ToString("00", CultureInfo.InvariantCulture) + body;
        }

        var source = await NewParty("Merge Accounts Source");
        var target = await NewParty("Merge Accounts Target");

        // A verified account on the source is the case that matters: it is the payment detail.
        var addResponse = await client.PostAsJsonAsync(
            $"/api/v1/core/parties/{source.Id}/bank-accounts",
            new AddPartyBankAccountRequest("Bank", "Source Co", NewValidIban(), "SAR"));
        Assert.Equal(HttpStatusCode.Created, addResponse.StatusCode);
        var added = (await addResponse.Content.ReadFromJsonAsync<PartyBankAccountSummary>())!;

        // Separation of duties: the verifier must be somebody other than the person who added it.
        var (_, verifierToken) = await SeedSecondUserAsync(
            factory.Services, tenantId,
            CorePermissions.PartyView,
            CorePermissions.PartyBankAccountVerify);
        var verifier = factory.CreateClient();
        verifier.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", verifierToken);

        var verifyResponse = await verifier.PostAsync(
            $"/api/v1/core/parties/{source.Id}/bank-accounts/{added.Id}/verify", null);
        Assert.Equal(HttpStatusCode.OK, verifyResponse.StatusCode);
        var mergeResponse = await client.PostAsJsonAsync(
            $"/api/v1/core/parties/{source.Id}/merge",
            new MergePartyRequest(target.Id, "Duplicate supplier record"));
        Assert.Equal(HttpStatusCode.OK, mergeResponse.StatusCode);
        var mergeResult = (await mergeResponse.Content.ReadFromJsonAsync<PartyMergeResult>())!;
        Assert.Equal(1, mergeResult.ReassignedBankAccountCount);

        // The surviving party must now own the account, still verified.
        var targetAccounts = await client.GetAsync($"/api/v1/core/parties/{target.Id}/bank-accounts");
        Assert.Equal(HttpStatusCode.OK, targetAccounts.StatusCode);
        var list = (await targetAccounts.Content.ReadFromJsonAsync<List<PartyBankAccountSummary>>())!;
        var moved = Assert.Single(list);
        Assert.Equal(added.Id, moved.Id);
        Assert.Equal("verified", moved.Status, ignoreCase: true);

        // And the merged party must not still be holding it.
        var sourceAccounts = await client.GetAsync($"/api/v1/core/parties/{source.Id}/bank-accounts");
        var sourceList = await sourceAccounts.Content.ReadFromJsonAsync<List<PartyBankAccountSummary>>();
        Assert.True(sourceList is null || sourceList.Count == 0,
            "A merged party must not keep bank accounts after they move to the surviving party.");
    }

    [DockerFact]
    public async Task PartyMerge_Into_An_Already_Merged_Party_Resolves_To_The_Live_Party()
    {
        await using var factory = CreateFactory();
        var (tenantId, _, token) = await SeedTenantUserAsync(
            factory.Services,
            CorePermissions.PartyCreate,
            CorePermissions.PartyView,
            CorePermissions.PartyMerge);

        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        async Task<PartySummary> NewParty(string name)
        {
            var response = await client.PostAsJsonAsync("/api/v1/core/parties",
                new CreatePartyRequest("company", "SA", NameEn: name, InitialStatus: "active"));
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            return (await response.Content.ReadFromJsonAsync<PartySummary>())!;
        }

        var a = await NewParty("Chain A");
        var b = await NewParty("Chain B");
        var c = await NewParty("Chain C");

        // A merges into B, so B is the live party and A is dead.
        var first = await client.PostAsJsonAsync($"/api/v1/core/parties/{a.Id}/merge",
            new MergePartyRequest(b.Id, "A into B"));
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        // B merges into C. The chain must not dead-end at B.
        var second = await client.PostAsJsonAsync($"/api/v1/core/parties/{b.Id}/merge",
            new MergePartyRequest(c.Id, "B into C"));
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);

        // A third party merging into the dead B must land on C, the party that is still live.
        var d = await NewParty("Chain D");
        var third = await client.PostAsJsonAsync($"/api/v1/core/parties/{d.Id}/merge",
            new MergePartyRequest(b.Id, "D into a merged party"));
        Assert.Equal(HttpStatusCode.OK, third.StatusCode);
        var result = (await third.Content.ReadFromJsonAsync<PartyMergeResult>())!;
        Assert.Equal(c.Id, result.TargetPartyId);
    }

    [DockerFact]
    public async Task PartyMerge_Reassigns_Projects_And_Appends_Merge_Log()
    {
        await using var factory = CreateFactory();
        var (tenantId, userId, token) = await SeedTenantUserAsync(
            factory.Services,
            CorePermissions.PartyCreate,
            CorePermissions.PartyView,
            CorePermissions.PartyMerge,
            CorePermissions.ProjectCreate,
            CorePermissions.ProjectView,
            // Reading a project by id goes through IProjectContext.EnsureAccessAsync, which requires
            // either an active project membership or platform.project.view_all. This test needs to
            // re-read the project after the merge to prove the client party was reassigned, so it
            // grants the tenant-wide read bypass rather than seeding a membership row.
            "platform.project.view_all");

        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        async Task<PartySummary> NewParty(string name)
        {
            var response = await client.PostAsJsonAsync("/api/v1/core/parties",
                new CreatePartyRequest("company", "SA", NameEn: name));
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            return (await response.Content.ReadFromJsonAsync<PartySummary>())!;
        }

        var source = await NewParty("Source Party");
        var target = await NewParty("Target Party");

        var projectResponse = await client.PostAsJsonAsync("/api/v1/core/projects",
            new CreateProjectRequest("مشروع", "commercial", "SAR",
                NameEn: "Merge Test Project", ClientPartyId: source.Id));
        Assert.Equal(HttpStatusCode.Created, projectResponse.StatusCode);
        var project = await projectResponse.Content.ReadFromJsonAsync<ProjectSummary>();
        Assert.NotNull(project);

        var mergeResponse = await client.PostAsJsonAsync(
            $"/api/v1/core/parties/{source.Id}/merge",
            new MergePartyRequest(target.Id, "Same company, duplicate record"));
        Assert.Equal(HttpStatusCode.OK, mergeResponse.StatusCode);
        var mergeResult = await mergeResponse.Content.ReadFromJsonAsync<PartyMergeResult>();
        Assert.NotNull(mergeResult);
        Assert.Equal(1, mergeResult.ReassignedProjectCount);

        // The project must now point at the surviving party.
        var projectAfter = await client.GetAsync($"/api/v1/core/projects/{project.Id}");
        Assert.Equal(HttpStatusCode.OK, projectAfter.StatusCode);
        var projectBody = await projectAfter.Content.ReadFromJsonAsync<ProjectSummary>();
        Assert.Equal(target.Id, projectBody!.ClientPartyId);

        // The merge log row must exist with the frozen counts.
        await using var conn = new NpgsqlConnection(fixture.AdminConnectionString);
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT source_party_id, target_party_id, reassigned_project_count, merged_by FROM core.party_merge_log WHERE tenant_id = @tenant";
        cmd.Parameters.AddWithValue("tenant", tenantId);
        await using var reader = await cmd.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal(source.Id, reader.GetGuid(0));
        Assert.Equal(target.Id, reader.GetGuid(1));
        Assert.Equal(1, reader.GetInt32(2));
        Assert.Equal(userId, reader.GetGuid(3));

        // The audit trail must be readable over HTTP, not only in the database (plan §51).
        var logResponse = await client.GetAsync($"/api/v1/core/parties/merge-log?partyId={source.Id}");
        Assert.Equal(HttpStatusCode.OK, logResponse.StatusCode);
        var log = (await logResponse.Content.ReadFromJsonAsync<List<PartyMergeLogEntry>>())!;
        var entry = Assert.Single(log);
        Assert.Equal(source.Id, entry.SourcePartyId);
        Assert.Equal(target.Id, entry.TargetPartyId);
        Assert.Equal("Same company, duplicate record", entry.Reason);
        Assert.Equal(1, entry.ReassignedProjectCount);
    }

    [DockerFact]
    public async Task DuplicateDetection_Flags_Similar_Names_And_Rejection_Names_The_Holder()
    {
        await using var factory = CreateFactory();
        var (tenantId, _, token) = await SeedTenantUserAsync(
            factory.Services,
            CorePermissions.PartyCreate,
            CorePermissions.PartyView,
            CorePermissions.PartyMerge);

        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        async Task<PartySummary> NewParty(string name, string? taxId = null)
        {
            var identifiers = taxId is null
                ? null
                : new[] { new CreatePartyIdentifierRequest("tax_registration", taxId) };
            var response = await client.PostAsJsonAsync("/api/v1/core/parties",
                new CreatePartyRequest("company", "SA", NameEn: name, InitialStatus: "active",
                    Identifiers: identifiers));
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            return (await response.Content.ReadFromJsonAsync<PartySummary>())!;
        }

        // Two names a human would merge: same words, different suffix.
        var suffix = Random.Shared.Next(100000, 999999).ToString(CultureInfo.InvariantCulture);
        var first = await NewParty($"Al Noor Contracting {suffix}");
        var second = await NewParty($"Al Noor Contracting {suffix} Co");

        // Creation already records the candidate, so the scan has nothing new to add.
        var scan = await client.PostAsync("/api/v1/core/parties/duplicates/scan", null);
        Assert.Equal(HttpStatusCode.OK, scan.StatusCode);
        var result = await scan.Content.ReadFromJsonAsync<PartyDuplicateScanResult>();
        Assert.NotNull(result);
        Assert.Equal(0, result.CandidatesCreated);

        // The candidate must carry a real trigram score and the similarity reason.
        var list = await client.GetAsync($"/api/v1/core/parties/{first.Id}/duplicates");
        var candidates = await list.Content.ReadFromJsonAsync<List<PartyDuplicateCandidateSummary>>();
        Assert.NotNull(candidates);
        var pair = candidates.FirstOrDefault(c =>
            (c.PrimaryPartyId == first.Id && c.CandidatePartyId == second.Id) ||
            (c.PrimaryPartyId == second.Id && c.CandidatePartyId == first.Id));
        Assert.NotNull(pair);
        Assert.Contains("similar_name", pair.ReasonCodes, StringComparison.Ordinal);
        Assert.True(pair.Score > 0, "Score must come from PostgreSQL similarity(), not a placeholder.");

        // A rescan must not duplicate rows.
        var rescan = await client.PostAsync("/api/v1/core/parties/duplicates/scan", null);
        var rescanResult = await rescan.Content.ReadFromJsonAsync<PartyDuplicateScanResult>();
        Assert.NotNull(rescanResult);
        Assert.Equal(0, rescanResult.CandidatesCreated);

        // Reusing a tax identifier must name the party that already holds it.
        var taxId = "3" + Random.Shared.Next(100000000, 999999999).ToString(CultureInfo.InvariantCulture);
        await NewParty($"Holder Party {suffix}", taxId);
        var duplicate = await client.PostAsJsonAsync("/api/v1/core/parties",
            new CreatePartyRequest("company", "SA", NameEn: $"Second Party {suffix}", InitialStatus: "active",
                Identifiers: [new CreatePartyIdentifierRequest("tax_registration", taxId)]));
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        var problem = await duplicate.Content.ReadFromJsonAsync<JsonElement>();
        var detail = problem.GetProperty("detail").GetString();
        Assert.NotNull(detail);
        Assert.Contains("PTY-", detail, StringComparison.Ordinal);
        Assert.Contains("merge", detail, StringComparison.OrdinalIgnoreCase);

        await using var conn = new NpgsqlConnection(fixture.AdminConnectionString);
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM core.party_duplicate_candidates WHERE tenant_id = @tenant";
        cmd.Parameters.AddWithValue("tenant", tenantId);
        var count = (long)(await cmd.ExecuteScalarAsync())!;
        Assert.True(count >= 1, $"Expected the similar-name pair to be persisted but found {count} row(s).");
    }

    [DockerFact]
    public async Task BankAccountEvidence_Must_Be_A_Real_Scanned_File()
    {
        await using var factory = CreateFactory();
        var (_, _, token) = await SeedTenantUserAsync(
            factory.Services,
            CorePermissions.PartyCreate,
            CorePermissions.PartyView,
            CorePermissions.PartyBankAccountManage);

        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var createdResponse = await client.PostAsJsonAsync("/api/v1/core/parties",
            new CreatePartyRequest("company", "SA", NameEn: "Evidence Test", InitialStatus: "active"));
        var created = (await createdResponse.Content.ReadFromJsonAsync<PartySummary>())!;

        static string NewValidIban()
        {
            var body = "8000000060801016" + Random.Shared.Next(100000, 999999).ToString(CultureInfo.InvariantCulture);
            var digits = new System.Text.StringBuilder();
            foreach (var c in body + "SA00")
                digits.Append(c >= 'A' ? (c - 'A' + 10).ToString(CultureInfo.InvariantCulture) : c.ToString());
            var remainder = 0;
            foreach (var ch in digits.ToString()) remainder = (remainder * 10 + (ch - '0')) % 97;
            return "SA" + (98 - remainder).ToString("00", CultureInfo.InvariantCulture) + body;
        }

        // A made-up file id must be rejected, not stored as if it were proof.
        var invented = await client.PostAsJsonAsync(
            $"/api/v1/core/parties/{created.Id}/bank-accounts",
            new AddPartyBankAccountRequest("Bank", "Acme", NewValidIban(), "SAR",
                EvidenceFileId: Guid.NewGuid()));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, invented.StatusCode);
        var problem = await invented.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("core.party_bank_account_evidence_not_found", problem.GetProperty("code").GetString());

        // Nothing may have been persisted for the rejected attempt.
        await using var conn = new NpgsqlConnection(fixture.AdminConnectionString);
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM core.party_bank_accounts WHERE party_id = @id";
        cmd.Parameters.AddWithValue("id", created.Id);
        Assert.Equal(0L, (long)(await cmd.ExecuteScalarAsync())!);

        // Without an evidence file the account is still accepted: evidence is optional, not mandatory.
        var withoutEvidence = await client.PostAsJsonAsync(
            $"/api/v1/core/parties/{created.Id}/bank-accounts",
            new AddPartyBankAccountRequest("Bank", "Acme", NewValidIban(), "SAR"));
        Assert.Equal(HttpStatusCode.Created, withoutEvidence.StatusCode);
    }

    [DockerFact]
    public async Task Creating_A_Party_Detects_Similar_Names_Without_A_Manual_Scan()
    {
        await using var factory = CreateFactory();
        var (tenantId, _, token) = await SeedTenantUserAsync(
            factory.Services,
            CorePermissions.PartyCreate,
            CorePermissions.PartyView,
            CorePermissions.PartyMerge);

        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var suffix = Random.Shared.Next(100000, 999999).ToString(CultureInfo.InvariantCulture);
        var first = await client.PostAsJsonAsync("/api/v1/core/parties",
            new CreatePartyRequest("company", "SA", NameEn: $"Beta Trading {suffix}", InitialStatus: "active"));
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);

        // No scan call here: creation itself must have produced the candidate.
        var second = await client.PostAsJsonAsync("/api/v1/core/parties",
            new CreatePartyRequest("company", "SA", NameEn: $"Beta Trading {suffix} LLC", InitialStatus: "active"));
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);

        // DoD: the create response must warn about the similar party, not just record a candidate
        // the user never hears about.
        var secondSummary = (await second.Content.ReadFromJsonAsync<PartySummary>())!;
        Assert.NotNull(secondSummary.DuplicateWarnings);
        var warning = Assert.Single(secondSummary.DuplicateWarnings!);
        Assert.Equal($"Beta Trading {suffix}", warning.OtherPartyName);
        Assert.StartsWith("PTY-", warning.OtherPartyNo);
        Assert.True(warning.Score > 0, "A duplicate warning must carry the measured similarity score.");

        await using var conn = new NpgsqlConnection(fixture.AdminConnectionString);
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM core.party_duplicate_candidates WHERE tenant_id = @tenant";
        cmd.Parameters.AddWithValue("tenant", tenantId);
        var count = (long)(await cmd.ExecuteScalarAsync())!;
        Assert.True(count >= 1, $"Expected creation to record a duplicate candidate but found {count}.");
    }

    [DockerFact]
    public async Task CorePermissions_AreSeededAndEnforcedOverHttp()
    {
        await using var factory = CreateFactory();

        // Unauthenticated -> 401
        var unauthClient = factory.CreateClient();
        var unauthResponse = await unauthClient.PostAsJsonAsync(
            "/api/v1/core/projects",
            new CreateProjectRequest("مشروع", "commercial", "SAR"));
        Assert.Equal(HttpStatusCode.Unauthorized, unauthResponse.StatusCode);

        // Authenticated without permission -> 403
        var (_, _, noPermToken) = await SeedTenantUserAsync(factory.Services, CorePermissions.ProjectView);
        var noPermClient = factory.CreateClient();
        noPermClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", noPermToken);
        var forbiddenResponse = await noPermClient.PostAsJsonAsync(
            "/api/v1/core/projects",
            new CreateProjectRequest("مشروع", "commercial", "SAR"));
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenResponse.StatusCode);
    }

    [DockerFact]
    public async Task ProjectAndWorkPackage_HttpFlow_PersistsNumberSeries_Outbox_AndEnforcesIfMatch()
    {
        await using var factory = CreateFactory();
        var (tenantId, userId, token) = await SeedTenantUserAsync(
            factory.Services,
            CorePermissions.ProjectCreate,
            CorePermissions.ProjectView,
            CorePermissions.ProjectManage,
            CorePermissions.WorkPackageView,
            CorePermissions.WorkPackageManage);

        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // 1. Create Project -> 201 Created, PRJ-0001, ETag header, real platform.outbox row
        var createProjectResponse = await client.PostAsJsonAsync(
            "/api/v1/core/projects",
            new CreateProjectRequest(
                NameAr: "برج الرياض التجاري",
                ProjectType: "commercial",
                ContractCurrency: "SAR",
                NameEn: "Riyadh Commercial Tower",
                ClientPartyId: Guid.NewGuid(),
                PlannedStartDate: DateOnly.FromDateTime(DateTime.UtcNow.Date.AddDays(1)),
                PlannedEndDate: DateOnly.FromDateTime(DateTime.UtcNow.Date.AddDays(90))));

        var createProjectBody = await createProjectResponse.Content.ReadAsStringAsync();
        Assert.True(
            createProjectResponse.StatusCode == HttpStatusCode.Created,
            $"Expected 201 Created but got {(int)createProjectResponse.StatusCode}: {createProjectBody}");
        var createdProject = await createProjectResponse.Content.ReadFromJsonAsync<ProjectSummary>();
        Assert.NotNull(createdProject);
        Assert.Equal("PRJ-0001", createdProject.Code);
        Assert.Equal("setup", createdProject.Status);

        var initialProjectEtag = createProjectResponse.Headers.ETag?.Tag;
        Assert.Equal(ETagHelper.ToETag(createdProject.RowVersion), initialProjectEtag);

        // The creator becomes a project member when the Worker consumes core.project.created.v1.
        // This test hosts the API alone, so seed that membership before touching project routes.
        await SeedProjectMemberAsync(factory.Services, tenantId, createdProject.Id, userId);

        // 2. Verify GET returns the same project + ETag
        var getProjectResponse = await client.GetAsync($"/api/v1/core/projects/{createdProject.Id}");
        Assert.Equal(HttpStatusCode.OK, getProjectResponse.StatusCode);
        var fetchedProject = await getProjectResponse.Content.ReadFromJsonAsync<ProjectSummary>();
        Assert.NotNull(fetchedProject);
        Assert.Equal(createdProject.Id, fetchedProject.Id);
        Assert.Equal("PRJ-0001", fetchedProject.Code);
        Assert.Equal(initialProjectEtag, getProjectResponse.Headers.ETag?.Tag);

        // 3. Verify platform.outbox row was atomically persisted in PostgreSQL
        await using (var conn = new NpgsqlConnection(fixture.AdminConnectionString))
        {
            await conn.OpenAsync();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                SELECT type, tenant_id, project_id, actor_id, payload::text
                FROM platform.outbox
                WHERE tenant_id = @tid AND type = 'core.project.created.v1'
                """;
            cmd.Parameters.AddWithValue("tid", tenantId);
            await using var reader = await cmd.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync(), "Expected core.project.created.v1 row in platform.outbox");
            Assert.Equal("core.project.created.v1", reader.GetString(0));
            Assert.Equal(tenantId, reader.GetGuid(1));
            Assert.Equal(createdProject.Id, reader.GetGuid(2));
            Assert.Equal(userId, reader.GetGuid(3));
            Assert.Contains("PRJ-0001", reader.GetString(4), StringComparison.Ordinal);
        }

        // 4. Activate without If-Match -> 428 Precondition Required
        var missingIfMatchResp = await client.PostAsJsonAsync(
            $"/api/v1/core/projects/{createdProject.Id}/activate",
            new ActivateProjectRequest(DateOnly.FromDateTime(DateTime.UtcNow.Date)));
        Assert.Equal(HttpStatusCode.PreconditionRequired, missingIfMatchResp.StatusCode);

        // 5. Activate with stale If-Match -> 412 Precondition Failed
        var staleActivateReq = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/v1/core/projects/{createdProject.Id}/activate");
        staleActivateReq.Headers.TryAddWithoutValidation("If-Match", "\"999999\"");
        staleActivateReq.Content = JsonContent.Create(
            new ActivateProjectRequest(DateOnly.FromDateTime(DateTime.UtcNow.Date)));

        var staleActivateResp = await client.SendAsync(staleActivateReq);
        Assert.Equal(HttpStatusCode.PreconditionFailed, staleActivateResp.StatusCode);
        var problemJson = await staleActivateResp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("concurrency.precondition_failed", problemJson.GetProperty("code").GetString());

        // 6. Activate with current ETag -> 200 OK & active status
        var validActivateReq = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/v1/core/projects/{createdProject.Id}/activate");
        validActivateReq.Headers.TryAddWithoutValidation("If-Match", initialProjectEtag!);
        validActivateReq.Content = JsonContent.Create(
            new ActivateProjectRequest(DateOnly.FromDateTime(DateTime.UtcNow.Date)));

        var validActivateResp = await client.SendAsync(validActivateReq);
        Assert.Equal(HttpStatusCode.OK, validActivateResp.StatusCode);
        var activatedProject = await validActivateResp.Content.ReadFromJsonAsync<ProjectSummary>();
        Assert.NotNull(activatedProject);
        Assert.Equal("active", activatedProject.Status);

        // 7. Create WorkPackage under the active project -> 201 Created + platform.outbox row
        var createWpResp = await client.PostAsJsonAsync(
            "/api/v1/core/work-packages",
            new CreateWorkPackageRequest(
                ProjectId: createdProject.Id,
                TradeId: Guid.NewGuid(),
                NameAr: "أعمال الحفر",
                NameEn: "Excavation Works",
                ProgressMethod: "quantity",
                IsTimeRelated: false));

        Assert.Equal(HttpStatusCode.Created, createWpResp.StatusCode);
        var createdWp = await createWpResp.Content.ReadFromJsonAsync<WorkPackageSummary>();
        Assert.NotNull(createdWp);
        Assert.Equal("PRJ-0001-WP-001", createdWp.Code);
        Assert.Equal("active", createdWp.Status);
        var wpEtag = createWpResp.Headers.ETag?.Tag;
        Assert.Equal(ETagHelper.ToETag(createdWp.RowVersion), wpEtag);

        await using (var conn = new NpgsqlConnection(fixture.AdminConnectionString))
        {
            await conn.OpenAsync();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                SELECT COUNT(*)
                FROM platform.outbox
                WHERE tenant_id = @tid AND type = 'core.work_package.created.v1' AND project_id = @pid
                """;
            cmd.Parameters.AddWithValue("tid", tenantId);
            cmd.Parameters.AddWithValue("pid", createdProject.Id);
            var count = (long)(await cmd.ExecuteScalarAsync())!;
            Assert.Equal(1L, count);
        }

        // 8. Hold & Resume WorkPackage with stale ETag -> 412; valid ETag -> 200 OK + rotated ETag
        var staleWpReq = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/v1/core/work-packages/{createdWp.Id}/hold");
        staleWpReq.Headers.TryAddWithoutValidation("If-Match", "\"999999\"");
        staleWpReq.Content = JsonContent.Create(new WorkPackageStateActionRequest("تأخير المورد"));
        var staleWpResp = await client.SendAsync(staleWpReq);
        Assert.Equal(HttpStatusCode.PreconditionFailed, staleWpResp.StatusCode);

        var validWpHoldReq = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/v1/core/work-packages/{createdWp.Id}/hold");
        validWpHoldReq.Headers.TryAddWithoutValidation("If-Match", wpEtag!);
        validWpHoldReq.Content = JsonContent.Create(new WorkPackageStateActionRequest("تأخير المورد"));
        var validWpHoldResp = await client.SendAsync(validWpHoldReq);
        Assert.Equal(HttpStatusCode.OK, validWpHoldResp.StatusCode);
        var heldWp = await validWpHoldResp.Content.ReadFromJsonAsync<WorkPackageSummary>();
        Assert.NotNull(heldWp);
        Assert.Equal("on_hold", heldWp.Status);
        var heldWpEtag = validWpHoldResp.Headers.ETag?.Tag;
        Assert.NotNull(heldWpEtag);
        Assert.NotEqual(wpEtag, heldWpEtag);

        var resumeWpReq = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/v1/core/work-packages/{createdWp.Id}/resume");
        resumeWpReq.Headers.TryAddWithoutValidation("If-Match", heldWpEtag);
        var resumeWpResp = await client.SendAsync(resumeWpReq);
        Assert.Equal(HttpStatusCode.OK, resumeWpResp.StatusCode);
        var resumedWp = await resumeWpResp.Content.ReadFromJsonAsync<WorkPackageSummary>();
        Assert.NotNull(resumedWp);
        Assert.Equal("active", resumedWp.Status);
    }

    private sealed class TestRegistrar : IOutboxEventTypeRegistrar
    {
        public Dictionary<string, Type> Types { get; } = new(StringComparer.Ordinal);

        public void RegisterEventType(string eventType, Type payloadType)
            => Types[eventType] = payloadType;
    }
}
