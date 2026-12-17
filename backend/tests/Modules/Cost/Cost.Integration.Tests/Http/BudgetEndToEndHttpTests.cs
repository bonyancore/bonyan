using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Construction.Core.Core.Domain.CostCodes;
using Construction.Core.Core.Domain.Parties;
using Construction.Core.Core.Domain.Projects;
using Construction.Core.Core.Domain.Units;
using Construction.Core.Core.Domain.WorkPackages;
using Construction.Core.Infrastructure.Persistence;
using Construction.Cost.Contracts;
using Construction.Kernel;
using Construction.Kernel.Identity;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts;
using Construction.Platform.Contracts.Entitlements;
using Construction.Platform.Contracts.Identity;
using Construction.Platform.Core.Domain.Entitlements;
using Construction.Platform.Core.Domain.Identity;
using Construction.Platform.Core.Domain.Tenancy;
using Construction.Platform.Infrastructure.Identity;
using Construction.Persistence.Tenancy;
using Construction.Platform.Core.Application.Identity;
using Construction.Platform.Core.Application.Entitlements;
using Construction.Platform.Infrastructure.Persistence;
using Construction.Web.ETag;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Construction.Cost.Integration.Tests.Http;

/// <summary>
/// E01ط£آ¢أ¢â€ڑآ¬أ¢â‚¬إ“E08 / S01ط£آ¢أ¢â€ڑآ¬أ¢â‚¬إ“S03 / C01ط£آ¢أ¢â€ڑآ¬أ¢â‚¬إ“C02 on the real HTTP surface: bearer token, DB-backed permissions,
/// E01–E08 / S01–S03 / C01–C02 on the real HTTP surface: bearer token, DB-backed permissions,
/// If-Match (428/412), Idempotency-Key replay and tenant isolation, all on real PostgreSQL.
/// </summary>
public sealed class BudgetEndToEndHttpTests(CostPostgresFixture fixture)
    : IClassFixture<CostPostgresFixture>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private string AdminConnectionString => fixture.AdminConnectionString;

    /// <summary>Captures host errors so a 500 can be explained instead of guessed.</summary>
    private static class CapturedLogs
    {
        private static readonly List<string> Entries = [];

        public static ILoggerProvider Provider { get; } = new CapturingProvider();

        public static string Dump()
        {
            lock (Entries)
            {
                return Entries.Count == 0 ? "(no host errors captured)" : string.Join(" | ", Entries.Take(3));
            }
        }

        private sealed class CapturingProvider : ILoggerProvider
        {
            public ILogger CreateLogger(string categoryName) => new Logger(categoryName);

            public void Dispose() { }

            private sealed class Logger(string category) : ILogger
            {
                public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

                public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Error;

                public void Log<TState>(
                    LogLevel logLevel, EventId eventId, TState state, Exception? exception,
                    Func<TState, Exception?, string> formatter)
                {
                    if (logLevel < LogLevel.Error)
                    {
                        return;
                    }

                    lock (Entries)
                    {
                        Entries.Add($"{category}: {formatter(state, exception)} {exception}");
                    }
                }
            }
        }
    }

    private WebApplicationFactory<Program> CreateFactory() =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["ConnectionStrings:Default"] = fixture.AppBuilder().ConnectionString
                }));
            builder.ConfigureLogging(logging =>
            {
                logging.AddProvider(CapturedLogs.Provider);
                logging.SetMinimumLevel(LogLevel.Error);
            });
        });

    [DockerFact]
    public async Task Anonymous_Is401_AndPermissionlessUser_Is403()
    {
        await using var factory = CreateFactory();

        var anonymous = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync($"/api/v1/cost/budgets/{Guid.NewGuid()}")).StatusCode);

        var (_, _, token, projectId, _, _) = await SeedWithRoleAsync(factory.Services, "foreman");
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var forbiddenRequest = new HttpRequestMessage(HttpMethod.Post, "/api/v1/cost/budgets")
        {
            Content = JsonContent.Create(new CreateBudgetRequest(projectId))
        };
        forbiddenRequest.Headers.TryAddWithoutValidation("Idempotency-Key", Guid.NewGuid().ToString());
        var forbidden = await client.SendAsync(forbiddenRequest);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
    }

    [DockerFact]
    public async Task Create_Returns201WithETag_AndWritesAVersionOneDraft()
    {
        await using var factory = CreateFactory();
        var (_, _, token, projectId, _, _) = await SeedAsync(
            factory.Services, CostPermissions.BudgetView, CostPermissions.BudgetCreate);
        var client = Authorized(factory, token);

        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/cost/budgets")
        {
            Content = JsonContent.Create(new CreateBudgetRequest(projectId))
        };
        request.Headers.TryAddWithoutValidation("Idempotency-Key", Guid.NewGuid().ToString());
        var response = await client.SendAsync(request);
        var responseBody = await response.Content.ReadAsStringAsync();

        Assert.True(response.StatusCode == HttpStatusCode.Created,
            $"create failed {(int)response.StatusCode}: {responseBody} :: {CapturedLogs.Dump()}");
        var budget = await response.Content.ReadFromJsonAsync<BudgetDto>();
        Assert.NotNull(budget);
        Assert.Equal(1, budget.Version);
        Assert.Equal("draft", budget.Status);
        Assert.Equal(ETagHelper.ToETag((uint)budget.RowVersion), response.Headers.ETag?.Tag);
    }

    [DockerFact]
    public async Task ReplaceLines_RequiresIfMatch_RejectsStale_AndAcceptsCurrent()
    {
        await using var factory = CreateFactory();
        var (_, _, token, projectId, workPackageId, costCodeId) = await SeedAsync(
            factory.Services, CostPermissions.BudgetView, CostPermissions.BudgetCreate, CostPermissions.BudgetUpdate);
        var client = Authorized(factory, token);

        var created = await CreateDraftAsync(client, projectId);
        var etag = ETagHelper.ToETag((uint)created.RowVersion);
        var body = new BulkBudgetLinesRequest(
            [new BudgetLineInput(workPackageId, costCodeId, 250m, 0m, 0m, 0m, 0m)]);

        var missing = await client.PutAsJsonAsync($"/api/v1/cost/budgets/{created.Id}/lines", body);
        Assert.Equal(HttpStatusCode.PreconditionRequired, missing.StatusCode);

        var staleRequest = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/cost/budgets/{created.Id}/lines")
        {
            Content = JsonContent.Create(body)
        };
        staleRequest.Headers.TryAddWithoutValidation("If-Match", "\"999999\"");
        Assert.Equal(HttpStatusCode.PreconditionFailed, (await client.SendAsync(staleRequest)).StatusCode);

        var validRequest = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/cost/budgets/{created.Id}/lines")
        {
            Content = JsonContent.Create(body)
        };
        validRequest.Headers.TryAddWithoutValidation("If-Match", etag);
        var valid = await client.SendAsync(validRequest);

        Assert.Equal(HttpStatusCode.OK, valid.StatusCode);
        var updated = await valid.Content.ReadFromJsonAsync<BudgetDto>();
        Assert.NotNull(updated);
        Assert.Equal(250m, updated.TotalAmount);
        Assert.Single(updated.Lines);
    }

    [DockerFact]
    public async Task Submit_AllocatesTheNumber_AndTheBudgetIsReadableAsSubmitted()
    {
        await using var factory = CreateFactory();
        var (_, _, token, projectId, workPackageId, costCodeId) = await SeedAsync(
            factory.Services,
            CostPermissions.BudgetView,
            CostPermissions.BudgetCreate,
            CostPermissions.BudgetUpdate,
            CostPermissions.BudgetSubmit,
            "platform.approval_policy.manage");
        var client = Authorized(factory, token);

        await CreateBudgetPolicyAsync(client);

        var created = await CreateDraftAsync(client, projectId);
        var lines = new BulkBudgetLinesRequest(
            [new BudgetLineInput(workPackageId, costCodeId, 1200m, 0m, 0m, 0m, 0m)]);
        var putRequest = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/cost/budgets/{created.Id}/lines")
        {
            Content = JsonContent.Create(lines)
        };
        putRequest.Headers.TryAddWithoutValidation("If-Match", ETagHelper.ToETag((uint)created.RowVersion));
        var put = await client.SendAsync(putRequest);
        Assert.Equal(HttpStatusCode.OK, put.StatusCode);
        var withLines = await put.Content.ReadFromJsonAsync<BudgetDto>();
        Assert.NotNull(withLines);

        var submitRequest = new HttpRequestMessage(
            HttpMethod.Post, $"/api/v1/cost/budgets/{created.Id}/submit");
        submitRequest.Headers.TryAddWithoutValidation("Idempotency-Key", Guid.NewGuid().ToString());
        var submit = await client.SendAsync(submitRequest);
        var submitBody = await submit.Content.ReadAsStringAsync();
        Assert.True(submit.StatusCode == HttpStatusCode.OK, $"submit: {(int)submit.StatusCode} {submitBody}");

        var submitted = JsonSerializer.Deserialize<BudgetDto>(submitBody, JsonOptions);
        Assert.NotNull(submitted);
        Assert.Equal("submitted", submitted.Status);
        Assert.StartsWith("BUD-", submitted.Number, StringComparison.Ordinal);
        Assert.NotNull(submitted.ApprovalInstanceId);

        var read = await client.GetAsync($"/api/v1/cost/budgets/{created.Id}");
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
    }

    /// <summary>
    /// Policy overlap is a per-tenant rule. Two tenants registering the same policy shape must both
    /// succeed, and each catalogue must stay its own. Before the tenant filter on the policy read,
    /// the second tenant's create failed with <c>409 platform.approval_policy_overlap</c> because
    /// the service saw the first tenant's policy.
    /// </summary>
    [DockerFact]
    public async Task TwoTenants_MayEachOwnTheSamePolicyShape_AndSeeOnlyTheirOwn()
    {
        await using var factory = CreateFactory();

        var (_, _, firstToken, _, _, _) = await SeedAsync(
            factory.Services,
            CostPermissions.BudgetView,
            CostPermissions.BudgetCreate,
            CostPermissions.BudgetUpdate,
            CostPermissions.BudgetSubmit,
            "platform.approval_policy.view",
            "platform.approval_policy.manage");
        var (_, _, secondToken, _, _, _) = await SeedAsync(
            factory.Services,
            CostPermissions.BudgetView,
            CostPermissions.BudgetCreate,
            CostPermissions.BudgetUpdate,
            CostPermissions.BudgetSubmit,
            "platform.approval_policy.view",
            "platform.approval_policy.manage");

        var firstClient = Authorized(factory, firstToken);
        var secondClient = Authorized(factory, secondToken);

        var firstPolicyId = await CreateBudgetPolicyAsync(firstClient);
        var secondPolicyId = await CreateBudgetPolicyAsync(secondClient);

        Assert.Equal([firstPolicyId], await ListPolicyIdsAsync(firstClient));
        Assert.Equal([secondPolicyId], await ListPolicyIdsAsync(secondClient));
    }

    [DockerFact]
    public async Task AnotherTenant_Gets404_ForAForeignBudget()
    {
        await using var factory = CreateFactory();
        var (_, _, ownerToken, ownerProjectId, _, _) = await SeedAsync(
            factory.Services, CostPermissions.BudgetView, CostPermissions.BudgetCreate);
        var created = await CreateDraftAsync(Authorized(factory, ownerToken), ownerProjectId);

        var (_, _, strangerToken, _, _, _) = await SeedAsync(factory.Services, CostPermissions.BudgetView);
        var stranger = Authorized(factory, strangerToken);

        var response = await stranger.GetAsync($"/api/v1/cost/budgets/{created.Id}");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [DockerFact]
    public async Task List_ReturnsTheProjectBudget_WithAmountsAndLines_AndFiltersByProject()
    {
        await using var factory = CreateFactory();
        var (_, _, token, projectId, workPackageId, costCodeId) = await SeedAsync(
            factory.Services,
            CostPermissions.BudgetView,
            CostPermissions.BudgetCreate,
            CostPermissions.BudgetUpdate,
            CostPermissions.BudgetViewAmounts);
        var client = Authorized(factory, token);

        var created = await CreateDraftAsync(client, projectId);
        var putRequest = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/cost/budgets/{created.Id}/lines")
        {
            Content = JsonContent.Create(new BulkBudgetLinesRequest(
                [new BudgetLineInput(workPackageId, costCodeId, 300m, 200m, 0m, 0m, 100m)]))
        };
        putRequest.Headers.TryAddWithoutValidation("If-Match", ETagHelper.ToETag((uint)created.RowVersion));
        var put = await client.SendAsync(putRequest);
        Assert.Equal(HttpStatusCode.OK, put.StatusCode);

        var response = await client.GetAsync($"/api/v1/cost/budgets?projectId={projectId}");
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK,
            $"list: {(int)response.StatusCode} {body}");

        var items = JsonSerializer.Deserialize<List<BudgetSummaryDto>>(body, JsonOptions);
        Assert.NotNull(items);
        var item = Assert.Single(items);
        Assert.Equal(created.Id, item.Id);
        Assert.Equal(projectId, item.ProjectId);
        Assert.Equal(1, item.Version);
        Assert.Equal("draft", item.Status);
        Assert.False(item.IsCurrent);
        Assert.Null(item.Number);
        Assert.Equal(1, item.LineCount);
        Assert.Equal(600m, item.TotalAmount);
        Assert.Equal("SAR", item.Currency);

        var empty = await client.GetFromJsonAsync<List<BudgetSummaryDto>>(
            $"/api/v1/cost/budgets?projectId={Guid.NewGuid()}", JsonOptions);
        Assert.NotNull(empty);
        Assert.Empty(empty);
    }

    [DockerFact]
    public async Task List_HidesAmounts_ForACallerWithoutViewAmounts()
    {
        await using var factory = CreateFactory();
        var (tenantId, _, adminToken, projectId, workPackageId, costCodeId) = await SeedAsync(
            factory.Services,
            CostPermissions.BudgetView,
            CostPermissions.BudgetCreate,
            CostPermissions.BudgetUpdate);
        var admin = Authorized(factory, adminToken);

        var created = await CreateDraftAsync(admin, projectId);
        var putRequest = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/cost/budgets/{created.Id}/lines")
        {
            Content = JsonContent.Create(new BulkBudgetLinesRequest(
                [new BudgetLineInput(workPackageId, costCodeId, 987654.32m, 0m, 0m, 0m, 0m)]))
        };
        putRequest.Headers.TryAddWithoutValidation("If-Match", ETagHelper.ToETag((uint)created.RowVersion));
        Assert.Equal(HttpStatusCode.OK, (await admin.SendAsync(putRequest)).StatusCode);

        // contracts_manager holds cost.budget.view but not cost.budget.view_amounts.
        var readerToken = await AddUserWithRoleAsync(factory.Services, tenantId, "contracts_manager");
        var reader = Authorized(factory, readerToken);

        var response = await reader.GetAsync($"/api/v1/cost/budgets?projectId={projectId}");
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK,
            $"list: {(int)response.StatusCode} {body}");

        var items = JsonSerializer.Deserialize<List<BudgetSummaryDto>>(body, JsonOptions);
        Assert.NotNull(items);
        var item = Assert.Single(items);
        Assert.Equal(created.Id, item.Id);
        Assert.Equal(1, item.LineCount);
        Assert.Null(item.TotalAmount);
        Assert.DoesNotContain("987654", body, StringComparison.Ordinal);
    }

    [DockerFact]
    public async Task Create_WithTheSameIdempotencyKey_ReplaysInsteadOfCreatingASecondDraft()
    {
        await using var factory = CreateFactory();
        var (_, _, token, projectId, workPackageId, costCodeId) = await SeedAsync(
            factory.Services, CostPermissions.BudgetView, CostPermissions.BudgetCreate);
        var client = Authorized(factory, token);

        var key = Guid.NewGuid().ToString();

        async Task<HttpResponseMessage> SendAsync()
        {
            var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/cost/budgets")
            {
                Content = JsonContent.Create(new CreateBudgetRequest(projectId))
            };
            request.Headers.TryAddWithoutValidation("Idempotency-Key", key);
            return await client.SendAsync(request);
        }

        var first = await SendAsync();
        var second = await SendAsync();

        var firstBodyText = await first.Content.ReadAsStringAsync();
        Assert.True(first.StatusCode == HttpStatusCode.Created,
            $"create failed {(int)first.StatusCode}: {firstBodyText}");
        Assert.Equal(first.StatusCode, second.StatusCode);

        var firstBody = await first.Content.ReadFromJsonAsync<BudgetDto>();
        var secondBody = await second.Content.ReadFromJsonAsync<BudgetDto>();
        Assert.NotNull(firstBody);
        Assert.NotNull(secondBody);
        Assert.Equal(firstBody.Id, secondBody.Id);
    }

    /// <summary>
    /// Real Core references for the freshly provisioned tenant: an active work package and a postable
    /// cost code, written with the tenant set so the Core query filter and RLS accept them.
    /// </summary>
    private async Task<(Guid ProjectId, Guid WorkPackageId, Guid CostCodeId)> SeedCoreReferencesAsync(
        TenantId tenant)
    {
        var tenantContext = new SettableTenantContext();
        tenantContext.SetTenant(tenant);

        var options = new DbContextOptionsBuilder<CoreDbContext>()
            .UseNpgsql(AdminConnectionString)
            .UseSnakeCaseNamingConvention()
            .Options;

        await using var db = new CoreDbContext(options, tenantContext);

        var clientPartyId = SeedClientParty(db, tenant);

        var projectId = Guid.CreateVersion7();
        db.Projects.Add(Project.Create(
            projectId,
            tenant,
            "PRJ-" + projectId.ToString("N")[^8..],
            "مشروع مرجعي",
            ProjectType.Commercial,
            "SAR",
            nameEn: "Reference project",
            clientPartyId: clientPartyId,
            plannedStartDate: new DateOnly(2026, 1, 1),
            plannedEndDate: new DateOnly(2026, 12, 31)));

        var workPackageId = Guid.CreateVersion7();
        var workPackage = WorkPackage.Create(
            workPackageId,
            tenant,
            projectId,
            ProjectStatus.Setup,
            Guid.CreateVersion7(),
            "WP-" + workPackageId.ToString("N")[^6..],
            "حزمة أعمال مرجعية",
            "Reference work package",
            ProgressMethod.Quantity,
            isTimeRelated: false);
        workPackage.Activate();
        db.WorkPackages.Add(workPackage);

        var costCodeId = Guid.CreateVersion7();
        db.CostCodes.Add(CostCode.Create(
            costCodeId,
            tenant,
            "CC-" + costCodeId.ToString("N")[^6..],
            "كود مرجعي",
            "Reference cost code",
            level: 1,
            path: "CC-" + costCodeId.ToString("N")[^6..],
            sortOrder: 1,
            isPostable: true,
            category: CostCodeCategories.Material));

        await db.SaveChangesAsync();

        return (projectId, workPackageId, costCodeId);
    }

    private static HttpClient Authorized(WebApplicationFactory<Program> factory, string token)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private static async Task<string> AddUserWithRoleAsync(
        IServiceProvider services, Guid tenantId, string roleCode)
    {
        var tenantIdVo = TenantId.From(tenantId);
        var userId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        using (var scope = services.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenantIdVo);
            var db = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();

            var user = User.Create(userId, tenantIdVo, $"u-{userId:N}@acme.test", "مستخدم", "User");
            user.SetPassword("hashed_pw", now);
            db.Users.Add(user);
            await db.SaveChangesAsync();

            var role = await db.Roles.FirstAsync(
                item => item.TenantId == tenantIdVo && item.Code == roleCode);
            db.UserRoles.Add(UserRole.Create(
                Guid.NewGuid(), tenantIdVo, userId, role.Id, null, null, now, null));
            await db.SaveChangesAsync();
        }

        using var tokenScope = services.CreateScope();
        return tokenScope.ServiceProvider.GetRequiredService<ITokenService>().GenerateAccessToken(
            UserId.From(userId), tenantIdVo, $"u-{userId:N}@acme.test",
            roles: Array.Empty<string>(), permissions: Array.Empty<string>());
    }

    private static async Task<BudgetDto> CreateDraftAsync(HttpClient client, Guid projectId)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/cost/budgets")
        {
            Content = JsonContent.Create(new CreateBudgetRequest(projectId))
        };
        request.Headers.TryAddWithoutValidation("Idempotency-Key", Guid.NewGuid().ToString());
        var response = await client.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.Created, $"create: {(int)response.StatusCode} {body}");

        var created = JsonSerializer.Deserialize<BudgetDto>(body, JsonOptions);
        Assert.NotNull(created);
        return created;
    }

    private static async Task<Guid> CreateBudgetPolicyAsync(HttpClient client)
    {
        var response = await client.PostAsJsonAsync("/api/v1/platform/approvals/policies",
            new CreateApprovalPolicyRequest(
                Code: "budget-standard-" + Guid.NewGuid().ToString("N")[..6],
                RecordType: ICostBudgetPlatformGateway.RecordType,
                MinAmount: 0m,
                MaxAmount: null,
                Currency: "SAR",
                ProjectId: null,
                Trade: null,
                Priority: 10,
                EffectiveFrom: new DateOnly(2020, 1, 1),
                EffectiveTo: null,
                Steps: [new CreateApprovalStepRequest("user", [Guid.CreateVersion7()], null)]));

        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode is HttpStatusCode.Created or HttpStatusCode.OK,
            $"policy: {(int)response.StatusCode} {body}");

        var created = JsonSerializer.Deserialize<ApprovalPolicyDto>(body, JsonOptions);
        Assert.NotNull(created);
        return created.Id;
    }

    private static async Task<Guid[]> ListPolicyIdsAsync(HttpClient client)
    {
        var response = await client.GetAsync("/api/v1/platform/approvals/policies");
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"list policies: {(int)response.StatusCode} {body}");

        using var document = JsonDocument.Parse(body);
        return document.RootElement.GetProperty("items").EnumerateArray()
            .Select(item => item.GetProperty("id").GetGuid())
            .OrderBy(id => id)
            .ToArray();
    }

    /// <summary>
    /// COR-107 made a project's client a real party, so the reference project needs one row.
    /// </summary>
    private static Guid SeedClientParty(CoreDbContext db, TenantId tenant)
    {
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

        return partyId;
    }

    /// <summary>
    /// Provisions through the product's own path: the tenant row, then
    /// <see cref="ITenantRoleProvisioner.ProvisionTenantAsync"/> (16 system roles and their grants from
    /// the module permission catalogue), then the user and its <c>tenant_admin</c> assignment. Nothing
    /// is hand-seeded and no role or grant is invented by the test.
    /// </summary>
    private async Task<(Guid TenantId, Guid UserId, string Token, Guid ProjectId, Guid WorkPackageId, Guid CostCodeId)>
        SeedAsync(
        IServiceProvider services, params string[] expectedPermissions) =>
        await SeedWithRoleAsync(services, Role.TenantAdminCode, expectedPermissions);

    /// <summary>Same provisioning path, but the user is assigned the requested system role.</summary>
    private async Task<(Guid TenantId, Guid UserId, string Token, Guid ProjectId, Guid WorkPackageId, Guid CostCodeId)>
        SeedWithRoleAsync(
        IServiceProvider services, string roleCode, params string[] expectedPermissions)
    {
        var tenantId = Guid.NewGuid();
        var tenantIdVo = TenantId.From(tenantId);
        var userId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        using (var scope = services.CreateScope())
        {
            var setter = scope.ServiceProvider.GetRequiredService<ITenantSetter>();
            var db = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();

            // One tenant row per test: a second Tenant.Create for the same id makes EF refuse the batch
            // (it was added twice, once with a corrupted name).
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

            var adminRole = await db.Roles.FirstAsync(
                role => role.TenantId == tenantIdVo && role.Code == roleCode);
            db.UserRoles.Add(UserRole.Create(
                Guid.NewGuid(), tenantIdVo, userId, adminRole.Id, null, null, now, null));
            await db.SaveChangesAsync();

            if (expectedPermissions.Length > 0)
            {
                var granted = await db.RolePermissions
                    .Where(grant => grant.TenantId == tenantIdVo && grant.RoleId == adminRole.Id)
                    .Join(db.Permissions, grant => grant.PermissionId, permission => permission.Id,
                        (_, permission) => permission.Code)
                    .ToListAsync();

                foreach (var code in expectedPermissions)
                {
                    Assert.Contains(code, granted);
                }
            }
        }

        // PLT-110: every non-foundation module sits behind the entitlement gate, so the tenant is
        // granted the Cost module through the product's own entitlement service (never a hand-written
        // row). Its own scope keeps the mutation transaction away from the seeding DbContext.
        using (var entitlementScope = services.CreateScope())
        {
            entitlementScope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenantIdVo);
            var entitlements = entitlementScope.ServiceProvider
                .GetRequiredService<IEntitlementManagementService>();
            var costEntitlement = await entitlements.GrantOrUpdateAsync(new GrantOrUpdateEntitlementCommand(
                tenantId,
                "cost",
                EntitlementSource.Plan,
                "growth",
                EntitlementStatus.Active,
                DateOnly.FromDateTime(now.UtcDateTime),
                null));
            Assert.True(costEntitlement.IsSuccess, costEntitlement.IsSuccess ? string.Empty : costEntitlement.Error.Code);
        }

        // The current Platform request gate rejects tenants until role and plan provisioning finish.
        // Mirror the final state transition from OperatorTenantService after the real role and
        // entitlement services have completed; do not bypass the production gate in the test host.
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

        var (projectId, workPackageId, costCodeId) = await SeedCoreReferencesAsync(tenantIdVo);

        return (tenantId, userId, token, projectId, workPackageId, costCodeId);
    }
}
