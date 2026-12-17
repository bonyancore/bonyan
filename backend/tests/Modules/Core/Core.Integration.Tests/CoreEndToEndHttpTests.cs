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
    private WebApplicationFactory<Program> CreateFactory(bool requireReview = false)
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
                    ["Core:Parties:BankAccountFingerprintKey"] = "integration-test-fingerprint-key-0123456789abcdef",
                    ["Core:Parties:RequireReview"] = requireReview ? "true" : "false"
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
        tenant.Activate();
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
        Assert.Contains("\"/api/v1/core/merge-log\"", json, StringComparison.Ordinal);
        Assert.Contains("\"/api/v1/core/party-duplicates\"", json, StringComparison.Ordinal);
        Assert.Contains("\"/api/v1/core/parties/{id}/identifiers/{iid}\"", json, StringComparison.Ordinal);

        var registrations = factory.Services.GetServices<IOutboxEventTypeRegistration>();
        var testRegistrar = new TestRegistrar();
        foreach (var registration in registrations)
        {
            registration.RegisterEventTypes(testRegistrar);
        }

        Assert.Equal(typeof(ProjectCreatedV1), testRegistrar.Types["core.project.created.v1"]);
        Assert.Equal(typeof(WorkPackageCreatedV1), testRegistrar.Types["core.work_package.created.v1"]);
    }

    private static readonly string[] OwnerExecutiveRoles = ["owner_executive"];
    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);

    private static string NewValidIban()
    {
        // Saudi-format IBAN with a random body so repeated runs against one database cannot collide.
        var body = "8000000060801016" + Random.Shared.Next(100000, 999999).ToString(CultureInfo.InvariantCulture);
        var digits = new System.Text.StringBuilder();
        foreach (var c in body + "SA00")
            digits.Append(c >= 'A' ? (c - 'A' + 10).ToString(CultureInfo.InvariantCulture) : c.ToString());
        var remainder = 0;
        foreach (var ch in digits.ToString()) remainder = (remainder * 10 + (ch - '0')) % 97;
        return "SA" + (98 - remainder).ToString("00", CultureInfo.InvariantCulture) + body;
    }

    private static HttpClient AuthClient(WebApplicationFactory<Program> factory, string token)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private static async Task<PartySummary> CreatePartyAsync(HttpClient client, string name, string[]? roles = null)
    {
        var response = await client.PostAsJsonAsync("/api/v1/core/parties",
            new CreatePartyRequest("company", "EG", NameEn: name, Roles: roles?.ToList()));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<PartySummary>())!;
    }

    [DockerFact]
    public async Task Party_Review_Block_And_FraudUnblock_FollowTheStateMachine_AndPublishEvents()
    {
        await using var factory = CreateFactory(requireReview: true);
        var (tenantId, userId, token) = await SeedTenantUserAsync(
            factory.Services,
            CorePermissions.PartyCreate, CorePermissions.PartyView, CorePermissions.PartyBlock);
        var (_, approverToken) = await SeedSecondUserAsync(
            factory.Services, tenantId, CorePermissions.PartyView, CorePermissions.PartyApprove);

        var client = AuthClient(factory, token);
        var created = await CreatePartyAsync(client, "State Machine Co");
        Assert.Equal("pending_review", created.Status);

        // Separation of duties: the creator cannot approve their own party.
        var creatorApprove = await client.PostAsync($"/api/v1/core/parties/{created.Id}/approve", null);
        Assert.NotEqual(HttpStatusCode.OK, creatorApprove.StatusCode);

        var approver = AuthClient(factory, approverToken);
        var approved = await approver.PostAsync($"/api/v1/core/parties/{created.Id}/approve", null);
        Assert.Equal(HttpStatusCode.OK, approved.StatusCode);

        var blocked = await client.PostAsJsonAsync($"/api/v1/core/parties/{created.Id}/block",
            new BlockPartyRequest("all", "fraud_suspected"));
        Assert.Equal(HttpStatusCode.OK, blocked.StatusCode);

        // fraud_suspected can only be lifted by an owner_executive.
        var denied = await client.PostAsJsonAsync($"/api/v1/core/parties/{created.Id}/unblock",
            new UnblockPartyRequest("reviewed"));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, denied.StatusCode);
        var problem = await denied.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("core.party_unblock_forbidden", problem.GetProperty("code").GetString());

        string ownerToken;
        using (var scope = factory.Services.CreateScope())
        {
            ownerToken = scope.ServiceProvider.GetRequiredService<ITokenService>().GenerateAccessToken(
                UserId.From(userId), TenantId.From(tenantId), "owner@acme.test",
                roles: OwnerExecutiveRoles, permissions: Array.Empty<string>());
        }
        var owner = AuthClient(factory, ownerToken);
        var unblocked = await owner.PostAsJsonAsync($"/api/v1/core/parties/{created.Id}/unblock",
            new UnblockPartyRequest("cleared by the owner"));
        Assert.Equal(HttpStatusCode.OK, unblocked.StatusCode);

        await using var conn = new NpgsqlConnection(fixture.AdminConnectionString);
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT type FROM platform.outbox WHERE tenant_id = @tenant AND type LIKE 'core.party.%' ORDER BY occurred_at";
        cmd.Parameters.AddWithValue("tenant", tenantId);
        var types = new List<string>();
        await using (var reader = await cmd.ExecuteReaderAsync())
            while (await reader.ReadAsync()) types.Add(reader.GetString(0));
        Assert.Contains("core.party.created.v1", types);
        Assert.Contains("core.party.blocked.v1", types);
    }

    [DockerFact]
    public async Task PartyBankAccounts_Store_Ciphertext_Reject_Invalid_Iban_And_Enforce_SeparationOfDuties()
    {
        await using var factory = CreateFactory();
        var (tenantId, _, token) = await SeedTenantUserAsync(
            factory.Services,
            CorePermissions.PartyCreate, CorePermissions.PartyView, CorePermissions.PartyManage,
            CorePermissions.PartyApprove);
        var (_, verifierToken) = await SeedSecondUserAsync(
            factory.Services, tenantId, CorePermissions.PartyView, CorePermissions.PartyApprove);

        var client = AuthClient(factory, token);
        var party = await CreatePartyAsync(client, "Bank Account Test");

        // A wrong check digit must be rejected before anything is stored.
        var invalid = await client.PostAsJsonAsync($"/api/v1/core/parties/{party.Id}/bank-accounts",
            new CreateBankAccountRequest("Bank", "Acme", "SAR", Iban: "SA0380000000608010167510"));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, invalid.StatusCode);

        var accountNo = "9876543210" + Random.Shared.Next(1000, 9999).ToString(CultureInfo.InvariantCulture);
        var iban = NewValidIban();
        var valid = await client.PostAsJsonAsync($"/api/v1/core/parties/{party.Id}/bank-accounts",
            new CreateBankAccountRequest("Bank", "Acme", "SAR", AccountNo: accountNo, Iban: iban));
        Assert.Equal(HttpStatusCode.Created, valid.StatusCode);
        var body = await valid.Content.ReadAsStringAsync();
        Assert.DoesNotContain(accountNo, body);
        var account = JsonSerializer.Deserialize<BankAccountSummary>(body, WebJson)!;
        Assert.Equal("pending_verification", account.Status);

        await using (var conn = new NpgsqlConnection(fixture.AdminConnectionString))
        {
            await conn.OpenAsync();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT account_no, account_no_hash FROM core.party_bank_accounts WHERE tenant_id = @tenant AND id = @id";
            cmd.Parameters.AddWithValue("tenant", tenantId);
            cmd.Parameters.AddWithValue("id", account.Id);
            await using var reader = await cmd.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            Assert.DoesNotContain(accountNo, reader.GetString(0));
            Assert.False(reader.IsDBNull(1));
        }

        // The creator cannot verify their own account (BR-COR-26 separation of duties) ...
        var self = await client.PostAsJsonAsync(
            $"/api/v1/core/parties/{party.Id}/bank-accounts/{account.Id}/verify",
            new VerifyBankAccountRequest("call_back"));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, self.StatusCode);

        // ... somebody else can.
        var verifier = AuthClient(factory, verifierToken);
        var verified = await verifier.PostAsJsonAsync(
            $"/api/v1/core/parties/{party.Id}/bank-accounts/{account.Id}/verify",
            new VerifyBankAccountRequest("call_back"));
        Assert.Equal(HttpStatusCode.OK, verified.StatusCode);
    }

    [DockerFact]
    public async Task PartyBankAccount_Warns_On_Name_Mismatch_And_On_Deactivating_The_Last_Verified_Account()
    {
        await using var factory = CreateFactory();
        var (tenantId, _, token) = await SeedTenantUserAsync(
            factory.Services,
            CorePermissions.PartyCreate, CorePermissions.PartyView, CorePermissions.PartyManage);
        var (_, verifierToken) = await SeedSecondUserAsync(
            factory.Services, tenantId, CorePermissions.PartyView, CorePermissions.PartyApprove);

        var client = AuthClient(factory, token);
        var partyResponse = await client.PostAsJsonAsync("/api/v1/core/parties",
            new CreatePartyRequest("company", "EG", NameEn: "Warning Test", LegalName: "Nile Builders Co"));
        Assert.Equal(HttpStatusCode.Created, partyResponse.StatusCode);
        var party = (await partyResponse.Content.ReadFromJsonAsync<PartySummary>())!;

        // BR-COR-27: a different account name is a warning, not an error.
        var mismatch = await client.PostAsJsonAsync($"/api/v1/core/parties/{party.Id}/bank-accounts",
            new CreateBankAccountRequest("Bank", "Somebody Else", "SAR", Iban: NewValidIban()));
        Assert.Equal(HttpStatusCode.Created, mismatch.StatusCode);
        Assert.True(mismatch.Headers.Contains("Warning"));
        var mismatched = (await mismatch.Content.ReadFromJsonAsync<BankAccountSummary>())!;
        Assert.Contains("core.bank_account_name_mismatch", mismatched.Warnings!);

        var matching = await client.PostAsJsonAsync($"/api/v1/core/parties/{party.Id}/bank-accounts",
            new CreateBankAccountRequest("Bank", "Nile Builders", "SAR", Iban: NewValidIban()));
        Assert.Equal(HttpStatusCode.Created, matching.StatusCode);
        Assert.Null((await matching.Content.ReadFromJsonAsync<BankAccountSummary>())!.Warnings);

        // Deactivating the only verified account warns.
        var verifier = AuthClient(factory, verifierToken);
        var verified = await verifier.PostAsJsonAsync(
            $"/api/v1/core/parties/{party.Id}/bank-accounts/{mismatched.Id}/verify",
            new VerifyBankAccountRequest("call_back"));
        Assert.Equal(HttpStatusCode.OK, verified.StatusCode);

        var deactivated = await client.PostAsync(
            $"/api/v1/core/parties/{party.Id}/bank-accounts/{mismatched.Id}/deactivate", null);
        Assert.Equal(HttpStatusCode.OK, deactivated.StatusCode);
        var summary = (await deactivated.Content.ReadFromJsonAsync<BankAccountSummary>())!;
        Assert.Equal("inactive", summary.Status);
        Assert.Contains("core.party_bank_last_verified_account", summary.Warnings!);
    }

    [DockerFact]
    public async Task BankAccountEvidence_Must_Be_A_Real_Scanned_File()
    {
        await using var factory = CreateFactory();
        var (tenantId, _, token) = await SeedTenantUserAsync(
            factory.Services,
            CorePermissions.PartyCreate, CorePermissions.PartyView, CorePermissions.PartyManage,
            CorePermissions.PartyApprove);
        var (_, verifierToken) = await SeedSecondUserAsync(
            factory.Services, tenantId, CorePermissions.PartyView, CorePermissions.PartyApprove);

        var client = AuthClient(factory, token);
        var party = await CreatePartyAsync(client, "Evidence Test");
        var account = await client.PostAsJsonAsync($"/api/v1/core/parties/{party.Id}/bank-accounts",
            new CreateBankAccountRequest("Bank", "Acme", "SAR", Iban: NewValidIban()));
        Assert.Equal(HttpStatusCode.Created, account.StatusCode);
        var created = (await account.Content.ReadFromJsonAsync<BankAccountSummary>())!;

        // A made-up file id must be rejected, not stored as if it were proof.
        var verifier = AuthClient(factory, verifierToken);
        var invented = await verifier.PostAsJsonAsync(
            $"/api/v1/core/parties/{party.Id}/bank-accounts/{created.Id}/verify",
            new VerifyBankAccountRequest("document", EvidenceFileId: Guid.NewGuid()));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, invented.StatusCode);
        var problem = await invented.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("core.party_bank_evidence_not_found", problem.GetProperty("code").GetString());
    }

    [DockerFact]
    public async Task PartyMerge_Reassigns_Projects_And_Appends_Merge_Log()
    {
        await using var factory = CreateFactory();
        var (tenantId, userId, token) = await SeedTenantUserAsync(
            factory.Services,
            CorePermissions.PartyCreate, CorePermissions.PartyView, CorePermissions.PartyMerge,
            CorePermissions.ProjectCreate, CorePermissions.ProjectView,
            // Reading a project by id needs a membership or the tenant-wide read bypass.
            "platform.project.view_all");

        var client = AuthClient(factory, token);
        var source = await CreatePartyAsync(client, "Source Party", ["client"]);
        var target = await CreatePartyAsync(client, "Target Party", ["client"]);

        var projectResponse = await client.PostAsJsonAsync("/api/v1/core/projects",
            new CreateProjectRequest("مشروع", "commercial", "SAR",
                NameEn: "Merge Test Project", ClientPartyId: source.Id));
        Assert.Equal(HttpStatusCode.Created, projectResponse.StatusCode);
        var project = (await projectResponse.Content.ReadFromJsonAsync<ProjectSummary>())!;

        var merge = await client.PostAsJsonAsync($"/api/v1/core/parties/{source.Id}/merge",
            new MergePartyRequest(target.Id, "Same company, duplicate record"));
        Assert.Equal(HttpStatusCode.OK, merge.StatusCode);
        var entry = (await merge.Content.ReadFromJsonAsync<MergeLogSummary>())!;
        Assert.Equal(source.Id, entry.FromId);
        Assert.Equal(target.Id, entry.ToId);
        Assert.Equal(userId, entry.MergedBy);

        var projectAfter = (await (await client.GetAsync($"/api/v1/core/projects/{project.Id}"))
            .Content.ReadFromJsonAsync<ProjectSummary>())!;
        Assert.Equal(target.Id, projectAfter.ClientPartyId);

        var log = (await client.GetFromJsonAsync<List<MergeLogSummary>>("/api/v1/core/merge-log"))!;
        Assert.Contains(log, l => l.FromId == source.Id && l.ToId == target.Id);

        // A merged party is read-only and cannot be merged again (state machine).
        var again = await client.PostAsJsonAsync($"/api/v1/core/parties/{source.Id}/merge",
            new MergePartyRequest(target.Id, "again"));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, again.StatusCode);

        await using var conn = new NpgsqlConnection(fixture.AdminConnectionString);
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM core.merge_log WHERE tenant_id = @tenant";
        cmd.Parameters.AddWithValue("tenant", tenantId);
        Assert.Equal(1L, (long)(await cmd.ExecuteScalarAsync())!);
    }

    [DockerFact]
    public async Task Creating_A_Party_Detects_Similar_Names_And_Warns_Without_A_Manual_Scan()
    {
        await using var factory = CreateFactory();
        var (tenantId, _, token) = await SeedTenantUserAsync(
            factory.Services,
            CorePermissions.PartyCreate, CorePermissions.PartyView, CorePermissions.PartyMerge);

        var client = AuthClient(factory, token);
        var suffix = Random.Shared.Next(100000, 999999).ToString(CultureInfo.InvariantCulture);
        await CreatePartyAsync(client, $"Beta Trading {suffix}");

        var second = await client.PostAsJsonAsync("/api/v1/core/parties",
            new CreatePartyRequest("company", "EG", NameEn: $"Beta Trading {suffix} LLC"));
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        Assert.True(second.Headers.Contains("Warning"), "A soft duplicate must be reported in the Warning header.");

        var candidates = (await client.GetFromJsonAsync<List<DuplicateCandidateSummary>>(
            "/api/v1/core/party-duplicates"))!;
        var candidate = Assert.Single(candidates);
        Assert.Equal("open", candidate.Status);

        var dismissed = await client.PostAsync($"/api/v1/core/party-duplicates/{candidate.Id}/dismiss", null);
        Assert.Equal(HttpStatusCode.OK, dismissed.StatusCode);

        await using var conn = new NpgsqlConnection(fixture.AdminConnectionString);
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT status FROM core.party_duplicate_candidates WHERE tenant_id = @tenant";
        cmd.Parameters.AddWithValue("tenant", tenantId);
        Assert.Equal("dismissed", (string)(await cmd.ExecuteScalarAsync())!);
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
            CorePermissions.WorkPackageManage,
            CorePermissions.PartyCreate,
            CorePermissions.ProjectActivateOverride);

        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // A project's client must be a real, active party (COR-103 / COR-107).
        var clientParty = await CreatePartyAsync(client, "Riyadh Tower Owner", ["client"]);

        // 1. Create Project -> 201 Created, PRJ-0001, ETag header, real platform.outbox row
        var createProjectResponse = await client.PostAsJsonAsync(
            "/api/v1/core/projects",
            new CreateProjectRequest(
                NameAr: "برج الرياض التجاري",
                ProjectType: "commercial",
                ContractCurrency: "SAR",
                NameEn: "Riyadh Commercial Tower",
                ClientPartyId: clientParty.Id,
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
            new ActivateProjectRequest(
            DateOnly.FromDateTime(DateTime.UtcNow.Date), "work packages follow", Override: true));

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
                TradeId: await TestTrades.AddAsync(factory.Services, tenantId, "CIV"),
                NameAr: "أعمال الحفر",
                NameEn: "Excavation Works",
                ProgressMethod: "quantity",
                IsTimeRelated: false));

        Assert.Equal(HttpStatusCode.Created, createWpResp.StatusCode);
        var createdWp = await createWpResp.Content.ReadFromJsonAsync<WorkPackageSummary>();
        Assert.NotNull(createdWp);
        Assert.Equal("CIV", createdWp.Code);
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
