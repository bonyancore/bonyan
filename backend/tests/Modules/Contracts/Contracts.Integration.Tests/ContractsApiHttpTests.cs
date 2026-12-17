using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using Construction.Contracts.Contracts;
using Construction.Contracts.Contracts.Dtos;
using Construction.Contracts.Core.Domain;
using Construction.Contracts.Infrastructure.Persistence;
using Construction.Core.Contracts.Queries;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts;
using Construction.Platform.Contracts.Entitlements;
using Construction.Platform.Contracts.Identity;
using Construction.Platform.Core.Application.Identity;
using Construction.Platform.Core.Domain.Identity;
using Construction.Platform.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xunit;

namespace Construction.Contracts.Integration.Tests;

public sealed class ContractsApiHttpTests
{
    private static readonly Guid TenantId = Guid.Parse("11111111-2222-3333-4444-555555555555");
    private static readonly Guid ProjectA = Guid.Parse("22222222-3333-4444-5555-666666666666");
    private static readonly Guid PartyId = Guid.Parse("33333333-4444-5555-6666-777777777777");
    private static readonly Guid UserWithAmounts = Guid.Parse("44444444-5555-6666-7777-888888888801");
    private static readonly Guid SuperintendentNoAmounts = Guid.Parse("44444444-5555-6666-7777-888888888802");
    private static readonly Guid OutsiderUser = Guid.Parse("44444444-5555-6666-7777-888888888803");

    [Fact]
    public async Task HttpEndpoints_EnforceIfMatch_BrCon28AmountVisibility_AndBrX09ProjectMembership()
    {
        var dbName = $"contracts_http_{Guid.NewGuid():N}";
        await using var factory = new ContractsHttpFactory(dbName);

        // 1. Authorized Contracts Manager with contracts.amounts.view creates a contract
        using var cmClient = CreateClient(factory, UserWithAmounts, [
            ContractsPermissions.ContractCreate,
            ContractsPermissions.ContractView,
            ContractsPermissions.ContractUpdate,
            ContractsPermissions.ContractSign,
            ContractsPermissions.ContractAmend,
            ContractsPermissions.BoqView,
            ContractsPermissions.BoqManage,
            ContractsPermissions.AmountsView
        ]);

        var createResp = await cmClient.PostAsJsonAsync("/api/v1/contracts", new CreateContractRequest(
            ProjectA, PartyId, "HTTP Test Contract", "measure", "EGP",
            new CreateContractVersionTermsRequest(100_000m, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31))));
        Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);
        Assert.True(createResp.Headers.ETag is not null);
        var etag = createResp.Headers.ETag!.ToString();

        var created = await createResp.Content.ReadFromJsonAsync<ContractDetailDto>();
        Assert.NotNull(created);
        Assert.Equal(100_000m, created!.OriginalContractValue);

        // 2. PATCH /api/v1/contracts/{id} without If-Match returns 428 Precondition Required
        using var patchNoEtag = new HttpRequestMessage(HttpMethod.Patch, $"/api/v1/contracts/{created.Id}")
        {
            Content = JsonContent.Create(new UpdateContractHeaderRequest("Updated Title"))
        };
        var resp428 = await cmClient.SendAsync(patchNoEtag);
        Assert.Equal(HttpStatusCode.PreconditionRequired, resp428.StatusCode);

        // 3. PATCH with wrong If-Match returns 412 Precondition Failed
        using var patchBadEtag = new HttpRequestMessage(HttpMethod.Patch, $"/api/v1/contracts/{created.Id}")
        {
            Content = JsonContent.Create(new UpdateContractHeaderRequest("Updated Title"))
        };
        patchBadEtag.Headers.TryAddWithoutValidation("If-Match", "\"999\"");
        var resp412 = await cmClient.SendAsync(patchBadEtag);
        Assert.Equal(HttpStatusCode.PreconditionFailed, resp412.StatusCode);

        // 4. PATCH with matching If-Match succeeds (200)
        using var patchOk = new HttpRequestMessage(HttpMethod.Patch, $"/api/v1/contracts/{created.Id}")
        {
            Content = JsonContent.Create(new UpdateContractHeaderRequest("Updated Title", "EXT-99"))
        };
        patchOk.Headers.TryAddWithoutValidation("If-Match", etag);
        var resp200 = await cmClient.SendAsync(patchOk);
        Assert.Equal(HttpStatusCode.OK, resp200.StatusCode);

        // 5. Add a priced BOQ item via POST /api/v1/contracts/{id}/boq-items
        var boqResp = await cmClient.PostAsJsonAsync($"/api/v1/contracts/{created.Id}/boq-items",
            new CreateBoqItemRequest("1.1", "provisional", "احتياطي", "Provisional", "ls", 1m, 100_000m));
        Assert.Equal(HttpStatusCode.Created, boqResp.StatusCode);

        // 6. BR-CON-28: Superintendent (has contract.view & boq.view, NO contracts.amounts.view) sees quantities, NO money fields!
        using var suClient = CreateClient(factory, SuperintendentNoAmounts, [
            ContractsPermissions.ContractView,
            ContractsPermissions.BoqView
        ]);

        var suContractJson = await suClient.GetStringAsync($"/api/v1/contracts/{created.Id}");
        using (var doc = JsonDocument.Parse(suContractJson))
        {
            Assert.False(doc.RootElement.TryGetProperty("originalContractValue", out _));
            Assert.False(doc.RootElement.TryGetProperty("currentContractValue", out _));
        }

        var suBoqJson = await suClient.GetStringAsync($"/api/v1/contracts/{created.Id}/boq-items");
        using (var doc = JsonDocument.Parse(suBoqJson))
        {
            var first = doc.RootElement[0];
            Assert.Equal("provisional", first.GetProperty("kind").GetString());
            Assert.Equal(1m, first.GetProperty("originalQty").GetDecimal());
            Assert.False(first.TryGetProperty("originalRate", out _));
            Assert.False(first.TryGetProperty("originalAmount", out _));
        }

        // 7. BR-X-09: OutsiderUser (same tenant, NOT a member of ProjectA) gets 403 Forbidden
        using var outsiderClient = CreateClient(factory, OutsiderUser, [
            ContractsPermissions.ContractView,
            ContractsPermissions.BoqView,
            ContractsPermissions.AmountsView
        ]);

        var outsiderGet = await outsiderClient.GetAsync($"/api/v1/contracts/{created.Id}");
        Assert.Equal(HttpStatusCode.Forbidden, outsiderGet.StatusCode);

        var outsiderBoq = await outsiderClient.GetAsync($"/api/v1/contracts/{created.Id}/boq-items");
        Assert.Equal(HttpStatusCode.Forbidden, outsiderBoq.StatusCode);
    }

    [Fact]
    public async Task BoqImportEndpoints_CustomRoleWithoutAmountsView_RedactsPreviewAndOmitsCommitTotalAmount_AndRejectsForeignBatch()
    {
        var dbName = $"contracts_http_import_{Guid.NewGuid():N}";
        var importStub = new TestImportService();
        await using var factory = new ContractsHttpFactory(dbName, importStub);

        using var cmClient = CreateClient(factory, UserWithAmounts, [
            ContractsPermissions.ContractCreate,
            ContractsPermissions.BoqManage,
            ContractsPermissions.AmountsView
        ]);

        var createResp = await cmClient.PostAsJsonAsync("/api/v1/contracts", new CreateContractRequest(
            ProjectA, PartyId, "Import HTTP Contract", "measure", "EGP",
            new CreateContractVersionTermsRequest(100_000m, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31))));
        Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);
        var created = (await createResp.Content.ReadFromJsonAsync<ContractDetailDto>())!;

        var boqResp = await cmClient.PostAsJsonAsync($"/api/v1/contracts/{created.Id}/boq-items",
            new CreateBoqItemRequest("1.1", "item", "حفر", "Excavation", "m3", 10m, 500m));
        Assert.Equal(HttpStatusCode.Created, boqResp.StatusCode);

        var validBatchId = Guid.NewGuid();
        var foreignBatchId = Guid.NewGuid();
        importStub.Register(validBatchId, ProjectA, created.Id);
        importStub.Register(foreignBatchId, ProjectA, Guid.NewGuid());

        // Custom role with contracts.boq.import ONLY (NO contracts.amounts.view)
        using var customImportClient = CreateClient(factory, SuperintendentNoAmounts, [
            ContractsPermissions.BoqImport
        ]);

        // 1. Foreign batch is rejected (404) on both preview and commit without calling CommitAsync
        var foreignPrev = await customImportClient.GetAsync($"/api/v1/contracts/{created.Id}/boq-imports/{foreignBatchId}/preview");
        Assert.Equal(HttpStatusCode.NotFound, foreignPrev.StatusCode);

        var foreignCommit = await customImportClient.PostAsJsonAsync(
            $"/api/v1/contracts/{created.Id}/boq-imports/{foreignBatchId}/commit",
            new CommitBoqImportRequest());
        Assert.Equal(HttpStatusCode.NotFound, foreignCommit.StatusCode);
        Assert.Equal(0, importStub.CommitCalls);

        // 2. Valid batch preview succeeds (200) and redacts rate/amount cells for caller lacking contracts.amounts.view
        var prevJson = await customImportClient.GetStringAsync($"/api/v1/contracts/{created.Id}/boq-imports/{validBatchId}/preview");
        using (var doc = JsonDocument.Parse(prevJson))
        {
            var row = doc.RootElement.GetProperty("rows")[0];
            var rawJson = row.GetProperty("rawJson").GetString()!;
            var parsedJson = row.GetProperty("parsedJson").GetString()!;
            Assert.Contains("1.1", rawJson, StringComparison.Ordinal);
            Assert.DoesNotContain("500", rawJson, StringComparison.Ordinal);
            Assert.DoesNotContain("rate", parsedJson, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("500", parsedJson, StringComparison.Ordinal);
        }

        // 3. Valid batch commit succeeds (200) and omits totalAmount property from JSON
        var commitResp = await customImportClient.PostAsJsonAsync(
            $"/api/v1/contracts/{created.Id}/boq-imports/{validBatchId}/commit",
            new CommitBoqImportRequest());
        Assert.Equal(HttpStatusCode.OK, commitResp.StatusCode);
        var commitJson = await commitResp.Content.ReadAsStringAsync();
        using (var doc = JsonDocument.Parse(commitJson))
        {
            Assert.False(doc.RootElement.TryGetProperty("totalAmount", out _));
        }
        Assert.Equal(1, importStub.CommitCalls);
    }

    private static HttpClient CreateClient(ContractsHttpFactory factory, Guid userId, string[] permissions)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-User", userId.ToString("D"));
        client.DefaultRequestHeaders.Add("X-Test-Tenant", TenantId.ToString("D"));
        client.DefaultRequestHeaders.Add("X-Test-Perms", string.Join(",", permissions));
        return client;
    }

    private sealed class ContractsHttpFactory(string dbName, TestImportService? importService = null) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("ConnectionStrings:Default", "Host=127.0.0.1;Port=5432;Database=contracts_http_test;Username=app;Password=app_password");
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IDbContextOptionsConfiguration<ContractsDbContext>>();
                services.RemoveAll<DbContextOptions<ContractsDbContext>>();
                services.RemoveAll<ContractsDbContext>();
                services.AddDbContext<ContractsDbContext>(o => o.UseInMemoryDatabase(dbName));

                services.RemoveAll<IDbContextOptionsConfiguration<PlatformDbContext>>();
                services.RemoveAll<DbContextOptions<PlatformDbContext>>();
                services.RemoveAll<PlatformDbContext>();
                services.AddDbContext<PlatformDbContext>(o => o.UseInMemoryDatabase($"{dbName}_platform"));

                services.RemoveAll<IEntitlementService>();
                services.AddSingleton<IEntitlementService, TestEntitlementService>();

                services.RemoveAll<IAuthorizationContext>();
                services.AddScoped<IAuthorizationContext, TestAuthorizationContext>();

                if (importService is not null)
                {
                    services.RemoveAll<IImportService>();
                    services.AddSingleton<IImportService>(importService);
                }

                services.RemoveAll<ITenantContext>();
                services.AddScoped<ITenantContext>(_ => new FixedTenant(new TenantId(TenantId)));

                services.RemoveAll<IProjectVisibilityService>();
                services.AddScoped<IProjectVisibilityService>(_ => new TestVisibility());

                services.RemoveAll<IProjectDirectory>();
                services.AddScoped<IProjectDirectory>(_ => new TestProjects());

                services.RemoveAll<IPartyDirectory>();
                services.AddScoped<IPartyDirectory>(_ => new TestParties());

                services.RemoveAll<IUnitConverter>();
                services.AddScoped<IUnitConverter>(_ => new TestUnits());

                services.RemoveAll<IWorkPackageDirectory>();
                services.AddScoped<IWorkPackageDirectory>(_ => new TestWps());

                services.RemoveAll<IContractsNumberGateway>();
                services.AddScoped<IContractsNumberGateway>(_ => new TestNumbers());

                services.AddAuthentication("Test")
                    .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>("Test", _ => { });

                services.PostConfigure<AuthenticationOptions>(o =>
                {
                    o.DefaultAuthenticateScheme = "Test";
                    o.DefaultChallengeScheme = "Test";
                });

                services.AddAuthorization(o =>
                {
                    foreach (var perm in new[]
                    {
                        ContractsPermissions.ContractView,
                        ContractsPermissions.ContractCreate,
                        ContractsPermissions.ContractUpdate,
                        ContractsPermissions.ContractSign,
                        ContractsPermissions.ContractAmend,
                        ContractsPermissions.ContractTerminate,
                        ContractsPermissions.BoqView,
                        ContractsPermissions.BoqManage,
                        ContractsPermissions.BoqImport,
                        ContractsPermissions.AmountsView
                    })
                    {
                        o.AddPolicy(perm, p => p.RequireClaim("perm", perm));
                    }
                });
            });
        }
    }

    private sealed class TestAuthHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (!Request.Headers.TryGetValue("X-Test-User", out var userVal))
            {
                return Task.FromResult(AuthenticateResult.NoResult());
            }

            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, userVal.ToString()),
                new("sub", userVal.ToString()),
                new("tid", Request.Headers["X-Test-Tenant"].ToString()),
                new("tenant_id", Request.Headers["X-Test-Tenant"].ToString())
            };

            if (Request.Headers.TryGetValue("X-Test-Perms", out var perms))
            {
                foreach (var p in perms.ToString().Split(',', StringSplitOptions.RemoveEmptyEntries))
                {
                    claims.Add(new Claim("perm", p));
                }
            }

            var identity = new ClaimsIdentity(claims, "Test");
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), "Test")));
        }
    }

    private sealed class FixedTenant(TenantId id) : ITenantContext
    {
        public bool HasTenant => true;
        public TenantId Current => id;
    }

    private sealed class TestVisibility : IProjectVisibilityService
    {
        public Task<ProjectVisibilityScope> GetVisibilityAsync(Guid tenantId, Guid userId, CancellationToken ct = default)
        {
            var projects = userId == OutsiderUser ? new HashSet<Guid>() : new HashSet<Guid> { ProjectA };
            return Task.FromResult(new ProjectVisibilityScope(false, projects));
        }

        public async Task<bool> CanAccessProjectAsync(Guid tenantId, Guid userId, Guid projectId, CancellationToken ct = default) =>
            (await GetVisibilityAsync(tenantId, userId, ct).ConfigureAwait(false)).CanAccess(projectId);
    }

    private sealed class TestProjects : IProjectDirectory
    {
        public Task<Result<ProjectInfo>> ValidateActiveAsync(Guid pid, CancellationToken ct = default) =>
            Task.FromResult(Result.Success(new ProjectInfo(ProjectA, "PRJ-1", "active", "EGP")));
        public Task<bool> ExistsAsync(Guid pid, CancellationToken ct = default) => Task.FromResult(pid == ProjectA);
    }

    private sealed class TestParties : IPartyDirectory
    {
        public Task<Result<PartyInfo>> ValidateActiveAsync(Guid id, string? requiredRole = null, CancellationToken ct = default) =>
            Task.FromResult(Result.Success(new PartyInfo(PartyId, "PTY-1", "عميل", "Client", "active", ["client"])));
        public Task<bool> ExistsAsync(Guid id, CancellationToken ct = default) => Task.FromResult(id == PartyId);
        public Task<bool> IsBlockedAsync(Guid id, string scope, CancellationToken ct = default) => Task.FromResult(false);
        public Task<PartyBankAccountInfo?> GetPrimaryBankAccountAsync(Guid id, string currency, CancellationToken ct = default) => Task.FromResult<PartyBankAccountInfo?>(null);
    }

    private sealed class TestUnits : IUnitConverter
    {
        public Task<Result<decimal>> ConvertAsync(decimal qty, string fromCode, string toCode, Guid? materialId = null, CancellationToken ct = default) => Task.FromResult(Result.Success(qty));
        public Task<Result> ValidatePrecisionAsync(decimal qty, string unitCode, CancellationToken ct = default) => Task.FromResult(Result.Success());
        public Task<bool> UnitExistsAsync(string code, CancellationToken ct = default) => Task.FromResult(true);
    }

    private sealed class TestWps : IWorkPackageDirectory
    {
        public Task<bool> ExistsInProjectAsync(Guid pid, Guid id, CancellationToken ct = default) => Task.FromResult(true);
        public Task<WorkPackageReference?> FindAsync(Guid pid, Guid id, CancellationToken ct = default) => Task.FromResult<WorkPackageReference?>(null);
    }

    private sealed class TestNumbers : IContractsNumberGateway
    {
        public Task<string> AllocateContractNumberAsync(System.Data.Common.DbConnection connection, System.Data.Common.DbTransaction transaction, Guid contractId, CancellationToken ct = default) =>
            Task.FromResult("CT-0001");
    }

    private sealed class TestEntitlementService : IEntitlementService
    {
        public Task<EffectiveEntitlementStatus> GetModuleStatusAsync(Guid tenantId, string moduleCode, CancellationToken cancellationToken = default) =>
            Task.FromResult(EffectiveEntitlementStatus.Active);

        public Task<bool> IsEnabledAsync(Guid tenantId, string moduleCode, string? featureCode = null, CancellationToken cancellationToken = default) =>
            Task.FromResult(true);

        public Task<EntitlementSnapshotDto> GetSnapshotAsync(Guid tenantId, CancellationToken cancellationToken = default) =>
            Task.FromResult(new EntitlementSnapshotDto(tenantId, "enterprise", 1, DateOnly.FromDateTime(DateTime.UtcNow), [], []));

        public Task<LimitCheckResultDto> CheckLimitAsync(Guid tenantId, string metric, decimal currentUsage, CancellationToken cancellationToken = default) =>
            Task.FromResult(new LimitCheckResultDto(metric, currentUsage, null, LimitCheckStatus.Allowed, 0m));

        public void InvalidateTenantCache(Guid tenantId) { }
    }

    private sealed class TestAuthorizationContext(IHttpContextAccessor httpContextAccessor) : IAuthorizationContext
    {
        private HashSet<string> GetPerms()
        {
            var header = httpContextAccessor.HttpContext?.Request.Headers["X-Test-Perms"].ToString() ?? string.Empty;
            return header.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
        }

        public Task<bool> HasPermissionAsync(Guid tenantId, Guid userId, string permissionCode, CancellationToken cancellationToken = default) =>
            Task.FromResult(GetPerms().Contains(permissionCode));

        public Task<EffectivePermissionScope> GetPermissionScopeAsync(Guid tenantId, Guid userId, string permissionCode, CancellationToken cancellationToken = default) =>
            Task.FromResult(GetPerms().Contains(permissionCode) ? EffectivePermissionScope.All : EffectivePermissionScope.None);

        public Task<EffectiveAuthorizationSnapshot> GetEffectiveAuthorizationAsync(Guid tenantId, Guid userId, CancellationToken cancellationToken = default) =>
            Task.FromResult(new EffectiveAuthorizationSnapshot(
                [],
                GetPerms().ToDictionary(p => p, _ => FieldScope.All, StringComparer.OrdinalIgnoreCase)));

        public void InvalidateTenantCache(Guid tenantId) { }
    }

    private sealed class TestImportService : IImportService
    {
        private readonly Dictionary<Guid, ImportBatchDto> _batches = new();
        private readonly Dictionary<Guid, ImportPreviewDto> _previews = new();

        public int CommitCalls { get; private set; }

        public void Register(Guid batchId, Guid projectId, Guid contractId)
        {
            var batch = new ImportBatchDto(
                batchId, "IMP-HTTP-1", "contracts.boq", "preview_ready", "skip_errors",
                projectId, Guid.NewGuid(), "boq.csv", "sha",
                1, 1, 0, 0, 0, "unverified", null, $$"""{"contractId":"{{contractId:D}}"}""", null,
                DateTimeOffset.UtcNow, null);
            _batches[batchId] = batch;
            _previews[batchId] = new ImportPreviewDto(
                batch,
                [new ImportRowDto(1, "ok", """{"itemNo":"1.1","qty":"10","rate":"500"}""", """{"itemNo":"1.1","qty":10,"rate":500}""", null)],
                [],
                false);
        }

        public Task<IReadOnlyList<ImportTypeDto>> ListTypesAsync(Func<string, Task<bool>> canRun, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<ImportTypeDto>>(Array.Empty<ImportTypeDto>());
        public Task<Result<ImportBatchDto>> CreateAsync(CreateImportRequest request, Stream file, string? fileName, string? contentType, Guid actorId, CancellationToken ct = default) =>
            throw new NotSupportedException();
        public Task<ImportBatchDto?> GetAsync(Guid id, CancellationToken ct = default) =>
            Task.FromResult(_batches.TryGetValue(id, out var batch) ? batch : null);
        public Task<ImportPreviewDto?> GetPreviewAsync(Guid id, int take = 200, CancellationToken ct = default) =>
            Task.FromResult(_previews.TryGetValue(id, out var preview) ? preview : null);
        public Task<Result<ImportBatchDto>> RemapAsync(Guid id, IReadOnlyDictionary<string, string> mapping, Guid actorId, CancellationToken ct = default) =>
            throw new NotSupportedException();
        public Task<Result<ImportCommitResultDto>> CommitAsync(Guid id, Guid actorId, CancellationToken ct = default)
        {
            CommitCalls++;
            return Task.FromResult(Result.Success(new ImportCommitResultDto(id, "committed", 1, null)));
        }
        public Task<Result<ImportBatchDto>> CancelAsync(Guid id, Guid actorId, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<Result<ImportBatchDto>> VerifyAsync(Guid id, bool verified, Guid actorId, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<Result<Stream>> BuildErrorFileAsync(Guid id, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<int> ParsePendingAsync(CancellationToken ct = default) => Task.FromResult(0);
        public Task<int> PurgeExpiredRowsAsync(DateTimeOffset now, CancellationToken ct = default) => Task.FromResult(0);
    }
}
