using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Construction.Kernel;
using Construction.Kernel.Identity;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts;
using Construction.Platform.Core.Application.Files;
using Construction.Platform.Core.Domain.Identity;
using Construction.Platform.Core.Domain.Tenancy;
using Construction.Platform.Infrastructure.Identity;
using Construction.Platform.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace Construction.Api.Tests;

/// <summary>
/// PLT-207 HTTP authorization and tenant isolation for the file routes. The application service is
/// replaced with a tenant-aware fake so these tests prove the endpoint contract (401/403 and that a
/// tenant can never read another tenant's file) without a storage provider or PostgreSQL.
/// </summary>
public sealed class FileHttpAuthorizationTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _baseFactory;

    public FileHttpAuthorizationTests(WebApplicationFactory<Program> factory)
    {
        _baseFactory = factory;
    }

    private WebApplicationFactory<Program> CreateTestFactory(string dbName, FileStore? fileStore = null)
    {
        var store = fileStore ?? new FileStore();
        return _baseFactory.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<DbContextOptions<PlatformDbContext>>();
                services.RemoveAll<Microsoft.EntityFrameworkCore.Infrastructure.IDbContextOptionsConfiguration<PlatformDbContext>>();
                services.AddDbContext<PlatformDbContext>((_, options) => options.UseInMemoryDatabase(dbName));

                services.RemoveAll<IFileService>();
                services.AddScoped<IFileService>(sp =>
                    new TenantFileService(store, sp.GetRequiredService<ITenantContext>()));
            });
        });
    }

    private static string MintBearerToken(IServiceProvider sp, Guid tenantId, Guid userId)
    {
        using var scope = sp.CreateScope();
        var tokenService = scope.ServiceProvider.GetRequiredService<ITokenService>();
        return tokenService.GenerateAccessToken(
            UserId.From(userId),
            TenantId.From(tenantId),
            $"u-{userId:N}@acme.test",
            roles: Array.Empty<string>(),
            permissions: Array.Empty<string>());
    }

    private static async Task<(Guid TenantId, Guid UserId)> SeedUserWithPermissionsAsync(
        IServiceProvider sp,
        params string[] permissionCodes)
    {
        var tenantId = Guid.NewGuid();
        var tenantIdVo = TenantId.From(tenantId);
        var userId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        using var scope = sp.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();

        var tenant = Tenant.Create(tenantId, "t-" + tenantId.ToString("N")[..8], "شركة", "Company", "growth");
        tenant.Activate();
        db.Tenants.Add(tenant);

        var user = User.Create(userId, tenantIdVo, $"u-{userId:N}@acme.test", "مستخدم", "User");
        user.SetPassword("hashed_pw", now);
        db.Users.Add(user);

        if (permissionCodes.Length > 0)
        {
            var role = Role.CreateSystem(
                Guid.NewGuid(), tenantIdVo, "file_tester", "مختبر", "Tester", "Tester", Role.AudienceInternal, true, now);
            db.Roles.Add(role);

            foreach (var code in permissionCodes)
            {
                var perm = await db.Permissions.FirstOrDefaultAsync(p => p.Code == code);
                if (perm is null)
                {
                    var parts = code.Split('.');
                    perm = Permission.Create(Guid.NewGuid(), code, parts[0], parts[1], parts[2], code, code, code);
                    db.Permissions.Add(perm);
                }

                db.RolePermissions.Add(RolePermission.Create(Guid.NewGuid(), tenantIdVo, role.Id, perm.Id, FieldScope.All, now));
            }

            db.UserRoles.Add(UserRole.Create(Guid.NewGuid(), tenantIdVo, userId, role.Id, null, null, now, null));
        }

        await db.SaveChangesAsync();
        return (tenantId, userId);
    }

    [Fact]
    public async Task FileRoutes_WithoutAuthentication_Return401()
    {
        using var factory = CreateTestFactory("FileHttp_401_" + Guid.NewGuid());
        using var client = factory.CreateClient();
        var fileId = Guid.NewGuid();

        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.GetAsync($"/api/v1/platform/files/{fileId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.PostAsync($"/api/v1/platform/files/{fileId}/download", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.PostAsJsonAsync("/api/v1/platform/files/uploads", new CreateUploadRequest(
                "application/pdf", 10, "general", "a.pdf", null, null, null, null, null, null))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.DeleteAsync($"/api/v1/platform/files/{fileId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.PostAsJsonAsync($"/api/v1/platform/files/{fileId}/links",
                new CreateFileLinkRequest("project", Guid.NewGuid(), null, null))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.GetAsync($"/api/v1/platform/files/{fileId}/links")).StatusCode);
    }

    [Fact]
    public async Task FileRoutes_WithoutRequiredPermission_Return403()
    {
        using var factory = CreateTestFactory("FileHttp_403_" + Guid.NewGuid());
        var (tenantId, userId) = await SeedUserWithPermissionsAsync(factory.Services, "platform.file.view");
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer", MintBearerToken(factory.Services, tenantId, userId));
        var fileId = Guid.NewGuid();

        // View permission is not enough to upload, link, or delete.
        Assert.Equal(HttpStatusCode.Forbidden,
            (await client.PostAsJsonAsync("/api/v1/platform/files/uploads", new CreateUploadRequest(
                "application/pdf", 10, "general", "a.pdf", null, null, null, null, null, null))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await client.PostAsJsonAsync($"/api/v1/platform/files/{fileId}/links",
                new CreateFileLinkRequest("project", Guid.NewGuid(), null, null))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await client.DeleteAsync($"/api/v1/platform/files/{fileId}")).StatusCode);

        // Upload permission alone cannot read metadata or issue a download URL.
        var (uploadTenant, uploadUser) = await SeedUserWithPermissionsAsync(factory.Services, "platform.file.upload");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer", MintBearerToken(factory.Services, uploadTenant, uploadUser));
        Assert.Equal(HttpStatusCode.Forbidden,
            (await client.GetAsync($"/api/v1/platform/files/{fileId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await client.PostAsync($"/api/v1/platform/files/{fileId}/download", null)).StatusCode);
    }

    [Fact]
    public async Task FileRoutes_AnotherTenant_Returns404_AndOwnerTenant_Returns200()
    {
        var fileId = Guid.NewGuid();
        var store = new FileStore();
        using var factory = CreateTestFactory("FileHttp_Tenant_" + Guid.NewGuid(), store);

        var (ownerTenant, ownerUser) = await SeedUserWithPermissionsAsync(factory.Services, "platform.file.view");
        var (otherTenant, otherUser) = await SeedUserWithPermissionsAsync(factory.Services, "platform.file.view");
        store.Add(ownerTenant, fileId);

        using var client = factory.CreateClient();

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer", MintBearerToken(factory.Services, ownerTenant, ownerUser));
        var ownerRead = await client.GetAsync($"/api/v1/platform/files/{fileId}");
        Assert.Equal(HttpStatusCode.OK, ownerRead.StatusCode);
        var ownerDownload = await client.PostAsync($"/api/v1/platform/files/{fileId}/download", null);
        Assert.Equal(HttpStatusCode.OK, ownerDownload.StatusCode);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer", MintBearerToken(factory.Services, otherTenant, otherUser));
        var otherRead = await client.GetAsync($"/api/v1/platform/files/{fileId}");
        Assert.Equal(HttpStatusCode.NotFound, otherRead.StatusCode);
        var otherDownload = await client.PostAsync($"/api/v1/platform/files/{fileId}/download", null);
        Assert.Equal(HttpStatusCode.NotFound, otherDownload.StatusCode);
    }

    [Fact]
    public async Task FileRoutes_LinkedRecordDeniedByAccessChecker_Returns404()
    {
        var fileId = Guid.NewGuid();
        var store = new FileStore();
        using var factory = CreateTestFactory("FileHttp_Access_" + Guid.NewGuid(), store);
        var (tenantId, userId) = await SeedUserWithPermissionsAsync(factory.Services, "platform.file.view");
        store.Add(tenantId, fileId);
        store.DownloadDenied = true;

        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer", MintBearerToken(factory.Services, tenantId, userId));

        var response = await client.PostAsync($"/api/v1/platform/files/{fileId}/download", null);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private sealed class FileStore
    {
        public Dictionary<Guid, Guid> Owners { get; } = new();

        public bool DownloadDenied { get; set; }

        public void Add(Guid tenantId, Guid fileId) => Owners[fileId] = tenantId;
    }

    private sealed class TenantFileService(FileStore store, ITenantContext tenantContext) : IFileService
    {
        public Task<FileMetadataDto?> GetAsync(Guid fileId, CancellationToken cancellationToken = default)
        {
            var current = CurrentTenant();
            return Task.FromResult(store.Owners.TryGetValue(fileId, out var owner) && owner == current
                ? Metadata(fileId)
                : null);
        }

        public Task<Result<FileDownloadResponse>> DownloadAsync(
            Guid fileId, Guid actorId, string? ipAddress, CancellationToken cancellationToken = default)
        {
            var current = CurrentTenant();
            if (store.DownloadDenied || !store.Owners.TryGetValue(fileId, out var owner) || owner != current)
            {
                return Task.FromResult(Result.Failure<FileDownloadResponse>(
                    Error.NotFound("platform.file_not_found", "The file was not found.")));
            }

            return Task.FromResult(Result.Success(new FileDownloadResponse(
                "memory://download/test", DateTimeOffset.UtcNow.AddMinutes(5), "invoice.pdf")));
        }

        public Task<Result<FileMetadataDto>> DeleteAsync(
            Guid fileId, Guid actorId, string? ipAddress, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<Result<CreateUploadResponse>> CreateUploadAsync(
            CreateUploadRequest request, Guid actorId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<Result<CompleteUploadResponse>> CompleteUploadAsync(
            Guid fileId, Guid actorId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<Result<FileMetadataDto>> UploadContentAsync(
            Guid fileId, Guid actorId, Stream content, long sizeBytes, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<Result<FileLinkDto>> AddLinkAsync(
            Guid fileId, CreateFileLinkRequest request, Guid actorId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<FileMetadataDto>> ListByEntityAsync(string entityType, Guid entityId, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<FileMetadataDto>>(Array.Empty<FileMetadataDto>());

        public Task<IReadOnlyList<FileLinkDto>> ListLinksAsync(
            Guid fileId, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<FileLinkDto>>(Array.Empty<FileLinkDto>());

        public Task<IReadOnlyList<FileMetadataDto>> ListByEntityAsync(
            string entityType, Guid entityId, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<FileMetadataDto>>(Array.Empty<FileMetadataDto>());

        public Task<Result<FileMetadataDto>> ScanAsync(
            Guid fileId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<Result<Stream>> OpenContentAsync(
            Guid fileId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<Result<FileMetadataDto>> StoreContentAsync(
            Guid fileId, Stream content, long sizeBytes, string? sha256, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        private Guid CurrentTenant()
        {
            if (!tenantContext.HasTenant)
            {
                throw new InvalidOperationException("A tenant context is required.");
            }

            return tenantContext.Current.Value;
        }

        private static FileMetadataDto Metadata(Guid fileId) => new(
            fileId,
            "invoice.pdf",
            "application/pdf",
            128,
            null,
            "available",
            "clean",
            "general",
            "internal",
            null,
            false,
            1,
            DateTimeOffset.UtcNow);
    }
}
