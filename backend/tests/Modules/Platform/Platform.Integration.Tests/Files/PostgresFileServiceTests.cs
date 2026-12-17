using System.Data.Common;
using Construction.Kernel.Tenancy;
using Construction.Persistence.Tenancy;
using Construction.Platform.Contracts;
using Construction.Platform.Core.Application.Audit;
using Construction.Platform.Core.Application.Files;
using Construction.Platform.Core.Domain.Files;
using Construction.Platform.Infrastructure.Files;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace Construction.Platform.Integration.Tests.Files;

/// <summary>
/// PLT-207 on real PostgreSQL. Uses the provider-neutral ports with the existing in-memory object
/// storage, a test scanner and a test access checker so the application-role RLS, upload/scan state
/// machine, quarantine rules and linked-record authorization are proven without choosing a storage
/// vendor or a malware scanner product.
/// </summary>
public sealed class PostgresFileServiceTests(PlatformPostgresFixture fixture)
    : IClassFixture<PlatformPostgresFixture>
{
    private static readonly Guid Tenant = Guid.Parse("7f111111-1111-7111-8111-111111111111");
    private static readonly Guid OtherTenant = Guid.Parse("7f222222-2222-7222-8222-222222222222");
    private static readonly Guid Actor = Guid.Parse("7f333333-3333-7333-8333-333333333333");

    private static readonly byte[] PdfBytes = "%PDF-1.4\n1 0 obj\n<<>>\nendobj\ntrailer\n<<>>\n%%EOF"u8.ToArray();

    [PostgresFact]
    public async Task F01_UploadCompleteScanClean_BecomesAvailableAndDownloadable()
    {
        if (!fixture.Enabled) return;

        var clock = new FixedClock(DateTimeOffset.UtcNow);
        var storage = new InMemoryObjectStorage(clock);
        var audit = new RecordingAuditLog();
        var service = Service(storage, new DelegateScanner(() => new ScanResult(ScanVerdict.Clean, "application/pdf", null)), new TestAccessChecker(), audit, clock);

        var fileId = await UploadAsync(service, storage, clock, PdfBytes);

        var completed = await service.CompleteUploadAsync(fileId, Actor);
        Assert.True(completed.IsSuccess);
        Assert.Equal("scanning", completed.Value.Status);
        Assert.Equal("pending", completed.Value.ScanStatus);

        var blocked = await service.DownloadAsync(fileId, Actor, "127.0.0.1");
        Assert.False(blocked.IsSuccess);

        var scanned = await service.ScanAsync(fileId);
        Assert.True(scanned.IsSuccess);
        Assert.Equal("available", scanned.Value.Status);
        Assert.Equal("clean", scanned.Value.ScanStatus);

        var download = await service.DownloadAsync(fileId, Actor, "127.0.0.1");
        Assert.True(download.IsSuccess);
        Assert.Contains("memory://download/", download.Value.Url, StringComparison.Ordinal);
        Assert.Contains(audit.Entries, e => e.Action == "file.downloaded" && e.EntityId == fileId);
    }

    [PostgresFact]
    public async Task F02_InfectedScan_QuarantinesAndBlocksDownloadAndLinks()
    {
        if (!fixture.Enabled) return;

        var clock = new FixedClock(DateTimeOffset.UtcNow);
        var storage = new InMemoryObjectStorage(clock);
        var service = Service(storage, new DelegateScanner(() => new ScanResult(ScanVerdict.Infected, "application/pdf", "EICAR-Test")), new TestAccessChecker(), new RecordingAuditLog(), clock);

        var fileId = await UploadAsync(service, storage, clock, PdfBytes);
        Assert.True((await service.CompleteUploadAsync(fileId, Actor)).IsSuccess);

        var scanned = await service.ScanAsync(fileId);
        Assert.True(scanned.IsSuccess);
        Assert.Equal("quarantined", scanned.Value.Status);
        Assert.Equal("infected", scanned.Value.ScanStatus);

        var download = await service.DownloadAsync(fileId, Actor, null);
        Assert.False(download.IsSuccess);
        Assert.Equal("platform.file_quarantined", download.Error.Code);

        var link = await service.AddLinkAsync(fileId, new CreateFileLinkRequest("project", Guid.NewGuid(), "attachment", null), Actor);
        Assert.False(link.IsSuccess);
        Assert.Equal("platform.file_quarantined", link.Error.Code);
    }

    [PostgresFact]
    public async Task F03_UnavailableScanner_StaysScanningUntilTimeoutThenQuarantines()
    {
        if (!fixture.Enabled) return;

        var clock = new FixedClock(DateTimeOffset.UtcNow);
        var storage = new InMemoryObjectStorage(clock);
        var service = Service(storage, new DelegateScanner(() => ScanResult.Unavailable), new TestAccessChecker(), new RecordingAuditLog(), clock);

        var fileId = await UploadAsync(service, storage, clock, PdfBytes);
        Assert.True((await service.CompleteUploadAsync(fileId, Actor)).IsSuccess);

        var first = await service.ScanAsync(fileId);
        Assert.True(first.IsSuccess);
        Assert.Equal("scanning", first.Value.Status);
        Assert.Equal("pending", first.Value.ScanStatus);

        clock.Now = clock.Now.AddMinutes(31);
        var second = await service.ScanAsync(fileId);
        Assert.True(second.IsSuccess);
        Assert.Equal("quarantined", second.Value.Status);
        Assert.Equal("unavailable", second.Value.ScanStatus);

        var download = await service.DownloadAsync(fileId, Actor, null);
        Assert.False(download.IsSuccess);
        Assert.Equal("platform.file_quarantined", download.Error.Code);
    }

    [PostgresFact]
    public async Task F04_MagicBytesMismatch_QuarantinesEvenWhenScannerIsClean()
    {
        if (!fixture.Enabled) return;

        var clock = new FixedClock(DateTimeOffset.UtcNow);
        var storage = new InMemoryObjectStorage(clock);
        var service = Service(storage, new DelegateScanner(() => new ScanResult(ScanVerdict.Clean, null, null)), new TestAccessChecker(), new RecordingAuditLog(), clock);

        var fakePdf = "not really a pdf"u8.ToArray();
        var fileId = await UploadAsync(service, storage, clock, fakePdf);
        Assert.True((await service.CompleteUploadAsync(fileId, Actor)).IsSuccess);

        var scanned = await service.ScanAsync(fileId);
        Assert.True(scanned.IsSuccess);
        Assert.Equal("quarantined", scanned.Value.Status);
        Assert.Equal("infected", scanned.Value.ScanStatus);

        var download = await service.DownloadAsync(fileId, Actor, null);
        Assert.False(download.IsSuccess);
        Assert.Equal("platform.file_quarantined", download.Error.Code);
    }

    [PostgresFact]
    public async Task F05_LinkedRecordAccessChecker_DeniesDownloadAndAllowsWhenGranted()
    {
        if (!fixture.Enabled) return;

        var clock = new FixedClock(DateTimeOffset.UtcNow);
        var storage = new InMemoryObjectStorage(clock);
        var access = new TestAccessChecker();
        var service = Service(storage, new DelegateScanner(() => new ScanResult(ScanVerdict.Clean, "application/pdf", null)), access, new RecordingAuditLog(), clock);

        var fileId = await UploadAsync(service, storage, clock, PdfBytes);
        Assert.True((await service.CompleteUploadAsync(fileId, Actor)).IsSuccess);
        Assert.True((await service.ScanAsync(fileId)).IsSuccess);

        var entityId = Guid.NewGuid();
        Assert.True((await service.AddLinkAsync(fileId, new CreateFileLinkRequest("project", entityId, "attachment", null), Actor)).IsSuccess);

        access.Allow = false;
        var denied = await service.DownloadAsync(fileId, Actor, null);
        Assert.False(denied.IsSuccess);
        Assert.Equal("platform.file_not_found", denied.Error.Code);

        access.Allow = true;
        var allowed = await service.DownloadAsync(fileId, Actor, null);
        Assert.True(allowed.IsSuccess);
    }

    [PostgresFact]
    public async Task F06_ApplicationRoleRowLevelSecurity_HidesFileFromAnotherTenant()
    {
        if (!fixture.Enabled) return;

        var clock = new FixedClock(DateTimeOffset.UtcNow);
        var storage = new InMemoryObjectStorage(clock);
        var ownerService = Service(storage, new DelegateScanner(() => new ScanResult(ScanVerdict.Clean, "application/pdf", null)), new TestAccessChecker(), new RecordingAuditLog(), clock, Tenant);

        var fileId = await UploadAsync(ownerService, storage, clock, PdfBytes);
        Assert.True((await ownerService.CompleteUploadAsync(fileId, Actor)).IsSuccess);
        Assert.True((await ownerService.ScanAsync(fileId)).IsSuccess);
        Assert.NotNull(await ownerService.GetAsync(fileId));

        var otherService = Service(storage, new DelegateScanner(() => new ScanResult(ScanVerdict.Clean, "application/pdf", null)), new TestAccessChecker(), new RecordingAuditLog(), clock, OtherTenant);
        Assert.Null(await otherService.GetAsync(fileId));
        var download = await otherService.DownloadAsync(fileId, Actor, null);
        Assert.False(download.IsSuccess);
        Assert.Equal("platform.file_not_found", download.Error.Code);
    }

    // ---------- helpers ----------

    private PostgresFileService Service(
        IObjectStorage storage,
        IFileScanner scanner,
        IFileAccessChecker access,
        IAuditLog audit,
        TimeProvider clock,
        Guid? tenantId = null)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = fixture.AppConnectionString
            })
            .Build();

        var tenantContext = new SettableTenantContext();
        tenantContext.SetTenant(TenantId.From(tenantId ?? Tenant));

        return new PostgresFileService(configuration, tenantContext, storage, scanner, access, audit, clock);
    }

    private static async Task<Guid> UploadAsync(
        PostgresFileService service,
        InMemoryObjectStorage storage,
        FixedClock clock,
        byte[] bytes)
    {
        var created = await service.CreateUploadAsync(
            new CreateUploadRequest(
                ContentType: "application/pdf",
                SizeBytes: bytes.Length,
                Category: "general",
                OriginalName: "invoice.pdf",
                Sha256: null,
                ClientRef: null,
                ProjectId: null,
                EntityType: null,
                EntityId: null,
                Visibility: "internal"),
            Actor);
        Assert.True(created.IsSuccess, created.IsFailure ? created.Error.Message : null);

        var storageKey = FilePolicy.StorageKey(Tenant, created.Value.FileId, clock.Now);
        storage.Put(storageKey, bytes);
        return created.Value.FileId;
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class DelegateScanner(Func<ScanResult> result) : IFileScanner
    {
        public Task<ScanResult> ScanAsync(Stream content, string detectedContentType, CancellationToken cancellationToken = default) =>
            Task.FromResult(result());
    }

    private sealed class TestAccessChecker : IFileAccessChecker
    {
        public bool Allow { get; set; } = true;

        public Task<bool> CanReadLinkedRecordAsync(
            Guid tenantId,
            string entityType,
            Guid entityId,
            Guid userId,
            CancellationToken cancellationToken = default) => Task.FromResult(Allow);
    }

    private sealed class RecordingAuditLog : IAuditLog
    {
        public List<AuditEntry> Entries { get; } = [];

        public Task WriteAsync(DbConnection connection, DbTransaction transaction, AuditEntry entry, CancellationToken cancellationToken = default)
        {
            Entries.Add(entry);
            return Task.CompletedTask;
        }
    }
}
