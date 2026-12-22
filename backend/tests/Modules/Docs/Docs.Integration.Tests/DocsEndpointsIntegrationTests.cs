using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Construction.Docs.Api;
using Construction.Docs.Contracts;
using Construction.Docs.Contracts.Dtos;
using Construction.Docs.Contracts.Events;
using Construction.Docs.Core.Application;
using Construction.Docs.Infrastructure.Application;
using Construction.Docs.Infrastructure.Persistence;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts;
using Construction.Platform.Contracts.Identity;
using Construction.Platform.Core.Application.Files;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xunit;

namespace Construction.Docs.Integration.Tests;

public sealed class DocsEndpointsIntegrationTests(DocsPostgresFixture fixture)
    : IClassFixture<DocsPostgresFixture>
{
    private static readonly Guid ProjectId = Guid.Parse("22222222-3333-4444-5555-000000000001");
    private static readonly Guid ActorId = Guid.Parse("44444444-5555-6666-7777-000000000001");

    [Fact]
    public async Task DocumentEndpoints_RegisterReviseApproveVoidAndPublishApprovalEvents()
    {
        if (!fixture.Enabled) return;

        var tenant = TenantId.New();
        await using var host = await DocsTestHost.StartAsync(fixture.AdminConnectionString);
        using var client = host.CreateClient(tenant, ActorId,
            DocsPermissions.Create, DocsPermissions.View, DocsPermissions.Update, DocsPermissions.RecordDecision);

        var registerResponse = await client.PostAsJsonAsync("/api/v1/docs/documents",
            new RegisterDocumentRequest(ProjectId, "drawing", "لوحة الدور الأول", "First floor drawing", "D-001",
                Guid.NewGuid(), "A", DateOnly.FromDateTime(DateTime.UtcNow)));
        var registerBody = await registerResponse.Content.ReadAsStringAsync();
        Assert.True(registerResponse.StatusCode == HttpStatusCode.Created, registerBody);
        var registered = (await registerResponse.Content.ReadFromJsonAsync<DocumentDetail>())!;
        Assert.Equal("uploaded", registered.Status);
        var revisionA = registered.Revisions.Single();
        Assert.True(revisionA.IsCurrent);

        var listResponse = await client.GetAsync($"/api/v1/docs/documents?projectId={ProjectId}");
        Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);
        var listed = (await listResponse.Content.ReadFromJsonAsync<DocumentListItem[]>())!;
        Assert.Contains(listed, item => item.Id == registered.Id);

        var getResponse = await client.GetAsync($"/api/v1/docs/documents/{registered.Id}");
        Assert.Equal(HttpStatusCode.OK, getResponse.StatusCode);

        var addRevisionResponse = await client.PostAsJsonAsync(
            $"/api/v1/docs/documents/{registered.Id}/revisions",
            new AddDocumentRevisionRequest(Guid.NewGuid(), "B", DateOnly.FromDateTime(DateTime.UtcNow), "تعديل الأبعاد"));
        var addRevisionBody = await addRevisionResponse.Content.ReadAsStringAsync();
        Assert.True(addRevisionResponse.StatusCode == HttpStatusCode.Created, addRevisionBody);
        var revisionB = (await addRevisionResponse.Content.ReadFromJsonAsync<DocumentRevisionDto>())!;
        Assert.Equal(2, revisionB.RevisionNo);
        Assert.False(revisionB.IsCurrent);

        var approveFirstResponse = await client.PostAsJsonAsync(
            $"/api/v1/docs/documents/{registered.Id}/revisions/{revisionA.Id}/decision",
            new RecordDocumentDecisionRequest("A", null));
        Assert.Equal(HttpStatusCode.OK, approveFirstResponse.StatusCode);
        var approvedFirst = (await approveFirstResponse.Content.ReadFromJsonAsync<DocumentDetail>())!;
        Assert.Equal("approved", approvedFirst.Status);

        var approveSecondResponse = await client.PostAsJsonAsync(
            $"/api/v1/docs/documents/{registered.Id}/revisions/{revisionB.Id}/decision",
            new RecordDocumentDecisionRequest("B", "approved with comments"));
        var approveSecondBody = await approveSecondResponse.Content.ReadAsStringAsync();
        Assert.True(approveSecondResponse.StatusCode == HttpStatusCode.OK, approveSecondBody);
        var approvedSecond = (await approveSecondResponse.Content.ReadFromJsonAsync<DocumentDetail>())!;
        Assert.Equal("approved_with_comments", approvedSecond.Status);
        Assert.Equal(revisionB.Id, approvedSecond.CurrentRevisionId);
        Assert.Equal("superseded", approvedSecond.Revisions.Single(x => x.Id == revisionA.Id).Status);

        await using (var admin = await fixture.OpenAdminAsync())
        {
            await using var outbox = admin.CreateCommand();
            outbox.CommandText = """
                SELECT count(*) FROM platform.outbox
                WHERE tenant_id = @tenant AND type = @type AND payload->>'documentId' = @doc;
                """;
            outbox.Parameters.AddWithValue("tenant", tenant.Value);
            outbox.Parameters.AddWithValue("type", DocumentRevisionApprovedV1.EventTypeName);
            outbox.Parameters.AddWithValue("doc", registered.Id.ToString("D"));
            Assert.Equal(2L, (long)(await outbox.ExecuteScalarAsync())!);
        }

        var voidResponse = await client.PostAsync($"/api/v1/docs/documents/{registered.Id}/void", null);
        var voidBody = await voidResponse.Content.ReadAsStringAsync();
        Assert.True(voidResponse.StatusCode == HttpStatusCode.OK, voidBody);
        var voided = (await voidResponse.Content.ReadFromJsonAsync<DocumentDetail>())!;
        Assert.Equal("void", voided.Status);

        var afterVoid = await client.PostAsJsonAsync(
            $"/api/v1/docs/documents/{registered.Id}/revisions",
            new AddDocumentRevisionRequest(Guid.NewGuid(), "C", DateOnly.FromDateTime(DateTime.UtcNow), "بعد الإلغاء"));
        Assert.False(afterVoid.IsSuccessStatusCode);

        using var noPerm = host.CreateClient(tenant, ActorId, DocsPermissions.View);
        var forbidden = await noPerm.PostAsync($"/api/v1/docs/documents/{registered.Id}/void", null);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
    }

    private sealed class DocsTestHost : IAsyncDisposable
    {
        private readonly WebApplication _app;
        private DocsTestHost(WebApplication app) => _app = app;

        public static async Task<DocsTestHost> StartAsync(string connectionString)
        {
            var builder = WebApplication.CreateBuilder();
            builder.Logging.ClearProviders();
            builder.WebHost.UseTestServer();
            builder.Services.AddHttpContextAccessor();
            builder.Services.AddDbContext<DocsDbContext>(options => options
                .UseNpgsql(connectionString,
                    n => n.MigrationsHistoryTable("__ef_migrations_history", DocsDbContext.Schema))
                .UseSnakeCaseNamingConvention());
            builder.Services.AddScoped<ITenantContext, HeaderTenantContext>();
            builder.Services.AddScoped<IProjectContext, AllowAllProjectContext>();
            builder.Services.AddScoped<IFileEvidenceGateway, FakeFileEvidenceGateway>();
            builder.Services.AddScoped<IFileService, FakeFileService>();
            builder.Services.AddScoped<IDocumentService, DocumentService>();

            builder.Services.AddAuthentication("Test")
                .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>("Test", _ => { });
            builder.Services.PostConfigure<AuthenticationOptions>(options =>
            {
                options.DefaultAuthenticateScheme = "Test";
                options.DefaultChallengeScheme = "Test";
            });
            builder.Services.AddAuthorization(options =>
            {
                foreach (var permission in new[]
                {
                    DocsPermissions.Create, DocsPermissions.View, DocsPermissions.Update,
                    DocsPermissions.RecordDecision
                })
                {
                    options.AddPolicy(permission, policy => policy.RequireClaim("perm", permission));
                }
            });

            var app = builder.Build();
            app.UseAuthentication();
            app.UseAuthorization();
            app.MapDocumentEndpoints();
            await app.StartAsync();
            return new DocsTestHost(app);
        }

        public HttpClient CreateClient(TenantId tenant, Guid userId, params string[] permissions)
        {
            var client = _app.GetTestClient();
            client.DefaultRequestHeaders.Add("X-Test-User", userId.ToString("D"));
            client.DefaultRequestHeaders.Add("X-Test-Tenant", tenant.Value.ToString("D"));
            client.DefaultRequestHeaders.Add("X-Test-Perms", string.Join(",", permissions));
            return client;
        }

        public async ValueTask DisposeAsync()
        {
            await _app.StopAsync();
            await _app.DisposeAsync();
        }
    }

    private sealed class HeaderTenantContext(IHttpContextAccessor accessor) : ITenantContext
    {
        public bool HasTenant => TryGetTenant(out _);
        public TenantId Current => TryGetTenant(out var tenant) ? tenant : throw new InvalidOperationException("No tenant.");

        private bool TryGetTenant(out TenantId tenant)
        {
            var header = accessor.HttpContext?.Request.Headers["X-Test-Tenant"].ToString();
            if (Guid.TryParse(header, out var id) && id != Guid.Empty)
            {
                tenant = new TenantId(id);
                return true;
            }
            tenant = default;
            return false;
        }
    }

    private sealed class AllowAllProjectContext : IProjectContext
    {
        public Task<Result> EnsureAccessAsync(Guid projectId, bool isWrite, string? requiredPermissionCode = null,
            CancellationToken cancellationToken = default) => Task.FromResult(Result.Success());
        public Task<VisibleProjectsResult> GetVisibleProjectsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new VisibleProjectsResult(true, new HashSet<Guid>()));
        public Task<ProjectMemberEffectiveScope?> GetMemberScopeAsync(Guid projectId,
            CancellationToken cancellationToken = default) => Task.FromResult<ProjectMemberEffectiveScope?>(null);
    }

    private sealed class FakeFileEvidenceGateway : IFileEvidenceGateway
    {
        public Task<FileEvidenceState?> GetStateAsync(System.Data.Common.DbConnection connection,
            System.Data.Common.DbTransaction transaction, Guid fileId, CancellationToken cancellationToken = default) =>
            Task.FromResult<FileEvidenceState?>(new FileEvidenceState(fileId, "available", "clean"));
    }

    private sealed class FakeFileService : IFileService
    {
        public Task<FileMetadataDto?> GetAsync(Guid fileId, CancellationToken cancellationToken = default) =>
            Task.FromResult<FileMetadataDto?>(new FileMetadataDto(fileId, "document.pdf", "application/pdf", 128,
                "a".PadRight(64, '0'), "available", "clean", "document", "private", ProjectId, false, 1,
                DateTimeOffset.UtcNow));

        public Task<Result<FileLinkDto>> AddLinkAsync(Guid fileId, CreateFileLinkRequest request, Guid actorId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Result.Success(new FileLinkDto(Guid.NewGuid(), fileId, request.EntityType,
                request.EntityId, request.LinkRole, request.Caption, DateTimeOffset.UtcNow)));

        public Task<Result<CreateUploadResponse>> CreateUploadAsync(CreateUploadRequest request, Guid actorId,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<Result<CompleteUploadResponse>> CompleteUploadAsync(Guid fileId, Guid actorId,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<Result<FileDownloadResponse>> DownloadAsync(Guid fileId, Guid actorId, string? ipAddress,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<Result<FileMetadataDto>> DeleteAsync(Guid fileId, Guid actorId, string? ipAddress,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<FileLinkDto>> ListLinksAsync(Guid fileId,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<FileMetadataDto>> ListByEntityAsync(string entityType, Guid entityId,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<Result<FileMetadataDto>> ScanAsync(Guid fileId,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<Result<Stream>> OpenContentAsync(Guid fileId,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<Result<FileMetadataDto>> StoreContentAsync(Guid fileId, Stream content, long sizeBytes,
            string? sha256, CancellationToken cancellationToken = default) => throw new NotSupportedException();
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
                return Task.FromResult(AuthenticateResult.NoResult());

            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, userVal.ToString()),
                new("sub", userVal.ToString()),
                new("tid", Request.Headers["X-Test-Tenant"].ToString()),
                new("tenant_id", Request.Headers["X-Test-Tenant"].ToString())
            };
            if (Request.Headers.TryGetValue("X-Test-Perms", out var perms))
            {
                foreach (var permission in perms.ToString().Split(',', StringSplitOptions.RemoveEmptyEntries))
                    claims.Add(new Claim("perm", permission));
            }
            var identity = new ClaimsIdentity(claims, "Test");
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), "Test")));
        }
    }
}
