using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Persistence.Tenancy;
using Construction.Platform.Core.Application.Audit;
using Construction.Platform.Core.Application.Files;
using Construction.Platform.Core.Application.Notifications;
using Construction.Platform.Infrastructure.Files;
using Construction.Platform.Infrastructure.Notifications;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Xunit;

namespace Construction.Platform.Integration.Tests.Files;

/// <summary>
/// PostgreSQL integration tests for the durable file-scan Outbox lifecycle:
/// atomic status + outbox write, quarantine, idempotent retries, and missing-recipient handling.
/// </summary>
public sealed class FileScanOutboxPostgresTests(PlatformPostgresFixture fixture)
    : IClassFixture<PlatformPostgresFixture>
{
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 28, 10, 0, 0, TimeSpan.Zero);
    private static readonly byte[] PdfBytes = "%PDF-1.4\n1 0 obj\n<<>>\nendobj\ntrailer\n<<>>\n%%EOF"u8.ToArray();

    [PostgresFact]
    public async Task ScanClean_And_Quarantine_WriteAtomicOutboxEvents_AndHandlerIsIdempotent()
    {
        var tenantId = Guid.CreateVersion7();
        var uploader = Guid.CreateVersion7();
        var clock = new FixedClock(FixedNow);
        var storage = new InMemoryObjectStorage(clock);

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = fixture.AdminConnectionString
            })
            .Build();
        var tenantCtx = new SettableTenantContext();
        tenantCtx.SetTenant(TenantId.From(tenantId));

        var cleanService = new PostgresFileService(
            config, tenantCtx, storage,
            new DelegateScanner(() => new ScanResult(ScanVerdict.Clean, "application/pdf", null)),
            new AllowAllAccess(), new NoopAuditLog(), clock);

        var cleanFileId = await UploadAndCompleteAsync(cleanService, storage, tenantId, uploader, clock);
        var cleanResult = await cleanService.ScanAsync(cleanFileId);
        Assert.True(cleanResult.IsSuccess);
        Assert.Equal("available", cleanResult.Value.Status);

        var infectedService = new PostgresFileService(
            config, tenantCtx, storage,
            new DelegateScanner(() => new ScanResult(ScanVerdict.Infected, "application/pdf", "EICAR")),
            new AllowAllAccess(), new NoopAuditLog(), clock);

        var infectedFileId = await UploadAndCompleteAsync(infectedService, storage, tenantId, uploader, clock);
        var infectedResult = await infectedService.ScanAsync(infectedFileId);
        Assert.True(infectedResult.IsSuccess);
        Assert.Equal("quarantined", infectedResult.Value.Status);

        // Verify both outbox rows were persisted atomically.
        await using (var conn = new NpgsqlConnection(fixture.AdminConnectionString))
        {
            await conn.OpenAsync();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                SELECT COUNT(*) FROM platform.outbox
                WHERE tenant_id = @tenantId AND type = @type AND aggregate_id IN (@cleanId, @infectedId);
                """;
            cmd.Parameters.AddWithValue("tenantId", tenantId);
            cmd.Parameters.AddWithValue("type", FileScanOutcomeEvent.EventTypeName);
            cmd.Parameters.AddWithValue("cleanId", cleanFileId);
            cmd.Parameters.AddWithValue("infectedId", infectedFileId);
            Assert.Equal(2L, Convert.ToInt64(await cmd.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture));
        }

        // Process the same event twice through FileScanNotificationHandler -> only 1 notification created.
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(config);
        services.AddSingleton<ITenantContext>(tenantCtx);
        services.AddSingleton<ITenantSetter>(tenantCtx);
        services.AddSingleton<INotificationAudienceResolver>(new EmptyAudience());
        services.AddSingleton<INotificationRecipientResolver>(new StaticRecipientResolver());
        services.AddSingleton<IEmailSender, UnavailableEmailSender>();
        services.AddSingleton<INotificationBroadcaster, InMemoryNotificationBroadcaster>();
        services.AddScoped<INotificationSender>(sp => new PostgresNotificationService(
            sp.GetRequiredService<IConfiguration>(),
            sp.GetRequiredService<ITenantContext>(),
            sp.GetRequiredService<INotificationRecipientResolver>(),
            sp.GetRequiredService<IEmailSender>(),
            sp.GetRequiredService<INotificationBroadcaster>()));
        await using var provider = services.BuildServiceProvider();

        var handler = new FileScanNotificationHandler(
            provider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<FileScanNotificationHandler>.Instance);

        var env = new EventEnvelope<FileScanOutcomeEvent>(
            Guid.CreateVersion7(),
            FileScanOutcomeEvent.EventTypeName,
            FixedNow,
            tenantId,
            null,
            uploader,
            Guid.CreateVersion7(),
            null,
            new FileScanOutcomeEvent(tenantId, cleanFileId, "report.pdf", uploader, null, "available", null, FixedNow));

        await handler.HandleAsync(env, CancellationToken.None);
        await handler.HandleAsync(env, CancellationToken.None);

        await using (var conn = new NpgsqlConnection(fixture.AdminConnectionString))
        {
            await conn.OpenAsync();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                SELECT COUNT(*) FROM platform.notifications
                WHERE tenant_id = @tenantId AND entity_id = @fileId AND template_code = 'file.available';
                """;
            cmd.Parameters.AddWithValue("tenantId", tenantId);
            cmd.Parameters.AddWithValue("fileId", cleanFileId);
            Assert.Equal(1L, Convert.ToInt64(await cmd.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture));
        }

        // Missing recipients exits cleanly without throwing (no infinite retry loop).
        var emptyEnv = new EventEnvelope<FileScanOutcomeEvent>(
            Guid.CreateVersion7(),
            FileScanOutcomeEvent.EventTypeName,
            FixedNow,
            tenantId,
            null,
            Guid.Empty,
            Guid.CreateVersion7(),
            null,
            new FileScanOutcomeEvent(tenantId, Guid.CreateVersion7(), "orphan.pdf", Guid.Empty, null, "available", null, FixedNow));
        await handler.HandleAsync(emptyEnv, CancellationToken.None);
    }

    private static async Task<Guid> UploadAndCompleteAsync(
        PostgresFileService service,
        InMemoryObjectStorage storage,
        Guid tenantId,
        Guid uploader,
        FixedClock clock)
    {
        var created = await service.CreateUploadAsync(
            new Construction.Platform.Contracts.CreateUploadRequest(
                ContentType: "application/pdf",
                SizeBytes: PdfBytes.Length,
                Category: "general",
                OriginalName: "doc.pdf",
                Sha256: null,
                ClientRef: null,
                ProjectId: null,
                EntityType: null,
                EntityId: null,
                Visibility: "internal"),
            uploader);
        Assert.True(created.IsSuccess);
        await using var stream = new MemoryStream(PdfBytes);
        await storage.WriteAsync(
            Construction.Platform.Core.Domain.Files.FilePolicy.StorageKey(
                tenantId, created.Value.FileId, clock.GetUtcNow()),
            stream, "application/pdf");
        var completed = await service.CompleteUploadAsync(created.Value.FileId, uploader);
        Assert.True(completed.IsSuccess);
        _ = clock;
        return created.Value.FileId;
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class DelegateScanner(Func<ScanResult> scan) : IFileScanner
    {
        public Task<ScanResult> ScanAsync(Stream content, string contentType, CancellationToken cancellationToken = default) =>
            Task.FromResult(scan());
    }

    private sealed class AllowAllAccess : IFileAccessChecker
    {
        public Task<bool> CanReadLinkedRecordAsync(Guid tenantId, string entityType, Guid entityId, Guid actorId, CancellationToken cancellationToken = default) =>
            Task.FromResult(true);
    }

    private sealed class NoopAuditLog : IAuditLog
    {
        public Task WriteAsync(System.Data.Common.DbConnection connection, System.Data.Common.DbTransaction transaction, AuditEntry entry, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }

    private sealed class EmptyAudience : INotificationAudienceResolver
    {
        public Task<IReadOnlyList<Guid>> ResolveUsersWithPermissionAsync(Guid tenantId, string permissionCode, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<Guid>>([]);
    }

    private sealed class StaticRecipientResolver : INotificationRecipientResolver
    {
        public Task<NotificationRecipient?> ResolveAsync(Guid tenantId, Guid userId, CancellationToken cancellationToken = default) =>
            Task.FromResult<NotificationRecipient?>(new NotificationRecipient(userId, "en", $"{userId:N}@test.local"));
    }
}
