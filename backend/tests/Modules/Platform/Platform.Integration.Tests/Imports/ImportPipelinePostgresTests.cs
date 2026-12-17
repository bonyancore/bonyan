using System.Collections.Concurrent;
using System.Data.Common;
using System.Text;
using System.Text.Json;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Persistence.Tenancy;
using Construction.Platform.Contracts;
using Construction.Platform.Core.Application.Audit;
using Construction.Platform.Core.Application.Files;
using Construction.Platform.Core.Application.Imports;
using Construction.Platform.Core.Domain.Imports;
using Construction.Platform.Infrastructure.Audit;
using Construction.Platform.Infrastructure.Files;
using Construction.Platform.Infrastructure.Imports;
using Construction.Platform.Infrastructure.NumberSeries;
using Construction.Platform.Infrastructure.Persistence;
using Construction.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Npgsql;
using Xunit;

namespace Construction.Platform.Integration.Tests.Imports;

/// <summary>
/// PLT-210 on real PostgreSQL: the import pipeline from migration to commit. Covers the fresh schema
/// with RLS on the import tables, IMP numbering, upload→parse→preview→commit, the all-or-nothing and
/// skip-errors modes, missing-column rejection, cancel, 90-day purge, tenant isolation through the
/// query filter, and a double commit where only one caller wins.
/// </summary>
[Collection("PlatformPostgres")]
public sealed class ImportPipelinePostgresTests(PlatformPostgresFixture fixture)
{
    private static readonly Guid Actor = Guid.Parse("7b000001-0000-7000-8000-000000000001");

    private static readonly ImportColumn[] Columns =
    [
        new("code", "الكود", "Code", ImportColumnType.Text, Required: true),
        new("amount", "القيمة", "Amount", ImportColumnType.Number, Required: true)
    ];

    [PostgresFact]
    public async Task I01_FreshSchema_HasImportTables_WithRowLevelSecurity()
    {
        if (!fixture.Enabled) return;

        await using var conn = new NpgsqlConnection(fixture.AdminConnectionString);
        await conn.OpenAsync();

        await using var tables = conn.CreateCommand();
        tables.CommandText = """
            SELECT tablename, rowsecurity
            FROM pg_tables
            WHERE schemaname = 'platform'
              AND tablename IN ('import_batches', 'import_rows', 'import_row_errors', 'import_types')
            ORDER BY tablename;
            """;
        var rows = new Dictionary<string, bool>();
        await using (var reader = await tables.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync()) rows[reader.GetString(0)] = reader.GetBoolean(1);
        }

        Assert.True(rows.TryGetValue("import_batches", out var batchRls) && batchRls);
        Assert.True(rows.TryGetValue("import_rows", out var rowRls) && rowRls);
        Assert.True(rows.TryGetValue("import_row_errors", out var errorRls) && errorRls);
        Assert.True(rows.ContainsKey("import_types"));

        await using var history = conn.CreateCommand();
        history.CommandText = """
            SELECT COUNT(*) FROM platform.__ef_migrations_history
            WHERE migration_id LIKE '%AddImports%';
            """;
        Assert.True((long)(await history.ExecuteScalarAsync())! >= 1);
    }

    [PostgresFact]
    public async Task I02_Create_AllocatesImpNumbers_AndStoresTheSourceFile()
    {
        if (!fixture.Enabled) return;

        var tenant = Guid.CreateVersion7();
        await SeedImpSeriesAsync(tenant);
        await using var scope = await OpenScopeAsync(tenant);

        var first = await scope.Service.CreateAsync(
            new CreateImportRequest("test.lines", null, null, "First", null),
            Utf8("code,amount\nA-1,10\n"), "lines.csv", "text/csv", Actor);
        var second = await scope.Service.CreateAsync(
            new CreateImportRequest("test.lines", null, null, "Second", null),
            Utf8("code,amount\nA-1,10\n"), "lines.csv", "text/csv", Actor);

        Assert.True(first.IsSuccess, first.IsFailure ? first.Error.Message : "");
        Assert.True(second.IsSuccess);
        Assert.Equal("IMP-0001", first.Value.Number);
        Assert.Equal("IMP-0002", second.Value.Number);
        Assert.Equal("uploaded", first.Value.Status);
        Assert.NotEqual(Guid.Empty, first.Value.SourceFileId);

        var content = await scope.Files.OpenContentAsync(first.Value.SourceFileId);
        Assert.True(content.IsSuccess);
        await using var stored = content.Value;
        using var reader = new StreamReader(stored, Encoding.UTF8);
        Assert.Contains("A-1", await reader.ReadToEndAsync());
    }

    [PostgresFact]
    public async Task I03_HappyPath_ParseThenCommit_WritesEveryOkRow()
    {
        if (!fixture.Enabled) return;

        var tenant = Guid.CreateVersion7();
        await SeedImpSeriesAsync(tenant);
        await using var scope = await OpenScopeAsync(tenant);

        var created = await scope.Service.CreateAsync(
            new CreateImportRequest("test.lines", null, null, "Happy", null),
            Utf8("code,amount\nA-1,10\nA-2,20\n"), "lines.csv", "text/csv", Actor);
        Assert.True(created.IsSuccess, created.IsFailure ? created.Error.Message : "");

        var parsed = await scope.Service.ParsePendingAsync();
        Assert.Equal(1, parsed);

        var batch = await scope.Service.GetAsync(created.Value.Id);
        Assert.NotNull(batch);
        Assert.Equal("preview_ready", batch!.Status);
        Assert.Equal(2, batch.RowsTotal);
        Assert.Equal(2, batch.RowsOk);
        Assert.Equal(0, batch.RowsError);

        var preview = await scope.Service.GetPreviewAsync(created.Value.Id);
        Assert.NotNull(preview);
        Assert.Equal(2, preview!.Rows.Count);

        var committed = await scope.Service.CommitAsync(created.Value.Id, Actor);
        Assert.True(committed.IsSuccess, committed.IsFailure ? committed.Error.Message : "");
        Assert.Equal(2, committed.Value.RowsCommitted);
        Assert.Equal([2, 3], scope.Handler.CommittedRowNumbers.OrderBy(x => x).ToArray());
        Assert.Single(scope.Audit.Entries, entry => entry.Action == "import_commit");

        var final = await scope.Service.GetAsync(created.Value.Id);
        Assert.Equal("committed", final!.Status);
        Assert.Equal(2, final.RowsCommitted);
    }

    [PostgresFact]
    public async Task I04_AllOrNothing_WithARowError_BlocksCommit()
    {
        if (!fixture.Enabled) return;

        var tenant = Guid.CreateVersion7();
        await SeedImpSeriesAsync(tenant);
        await using var scope = await OpenScopeAsync(tenant);

        var created = await scope.Service.CreateAsync(
            new CreateImportRequest("test.lines", null, "all_or_nothing", "Blocked", null),
            Utf8("code,amount\nA-1,10\nA-2,9999\n"), "lines.csv", "text/csv", Actor);
        Assert.True(created.IsSuccess, created.IsFailure ? created.Error.Message : "");

        await scope.Service.ParsePendingAsync();
        var batch = await scope.Service.GetAsync(created.Value.Id);
        Assert.Equal("preview_ready", batch!.Status);
        Assert.Equal(1, batch.RowsError);

        var commit = await scope.Service.CommitAsync(created.Value.Id, Actor);
        Assert.True(commit.IsFailure);
        Assert.Equal(PlatformErrorCodes.ImportHasErrors, commit.Error.Code);
        Assert.Empty(scope.Handler.CommittedRowNumbers);

        var preview = await scope.Service.GetPreviewAsync(created.Value.Id);
        Assert.Contains(preview!.Errors, error => error.RowNo == 3 && error.Code == ImportErrorCodes.ValueInvalid);
    }

    [PostgresFact]
    public async Task I05_SkipErrors_CommitsOnlyValidRows_AndBuildsTheErrorWorkbook()
    {
        if (!fixture.Enabled) return;

        var tenant = Guid.CreateVersion7();
        await SeedImpSeriesAsync(tenant);
        await using var scope = await OpenScopeAsync(tenant);

        var created = await scope.Service.CreateAsync(
            new CreateImportRequest("test.lines", null, "skip_errors", "Skip", null),
            Utf8("code,amount\nA-1,10\nA-2,9999\nA-3,30\n"), "lines.csv", "text/csv", Actor);
        Assert.True(created.IsSuccess, created.IsFailure ? created.Error.Message : "");

        await scope.Service.ParsePendingAsync();
        var commit = await scope.Service.CommitAsync(created.Value.Id, Actor);
        Assert.True(commit.IsSuccess, commit.IsFailure ? commit.Error.Message : "");
        Assert.Equal(2, commit.Value.RowsCommitted);
        Assert.Equal([2, 4], scope.Handler.CommittedRowNumbers.OrderBy(x => x).ToArray());

        var file = await scope.Service.BuildErrorFileAsync(created.Value.Id);
        Assert.True(file.IsSuccess);
        await using var stream = file.Value;
        Assert.True(stream.Length > 0);
    }

    [PostgresFact]
    public async Task I06_MissingRequiredColumn_MarksTheBatchFailed_WithAMappingError()
    {
        if (!fixture.Enabled) return;

        var tenant = Guid.CreateVersion7();
        await SeedImpSeriesAsync(tenant);
        await using var scope = await OpenScopeAsync(tenant);

        var created = await scope.Service.CreateAsync(
            new CreateImportRequest("test.lines", null, null, "BadHeader", null),
            Utf8("code\nA-1\n"), "lines.csv", "text/csv", Actor);
        Assert.True(created.IsSuccess, created.IsFailure ? created.Error.Message : "");

        await scope.Service.ParsePendingAsync();

        var batch = await scope.Service.GetAsync(created.Value.Id);
        Assert.Equal("failed", batch!.Status);
        var preview = await scope.Service.GetPreviewAsync(created.Value.Id);
        Assert.Contains(preview!.Errors, error => error.Code == PlatformErrorCodes.ImportMappingIncomplete);
    }

    [PostgresFact]
    public async Task I07_Cancel_BlocksLaterParseAndCommit()
    {
        if (!fixture.Enabled) return;

        var tenant = Guid.CreateVersion7();
        await SeedImpSeriesAsync(tenant);
        await using var scope = await OpenScopeAsync(tenant);

        var created = await scope.Service.CreateAsync(
            new CreateImportRequest("test.lines", null, null, "Cancel", null),
            Utf8("code,amount\nA-1,10\n"), "lines.csv", "text/csv", Actor);
        Assert.True(created.IsSuccess, created.IsFailure ? created.Error.Message : "");

        var cancelled = await scope.Service.CancelAsync(created.Value.Id, Actor);
        Assert.True(cancelled.IsSuccess);
        Assert.Equal("cancelled", cancelled.Value.Status);

        Assert.Equal(0, await scope.Service.ParsePendingAsync());
        var commit = await scope.Service.CommitAsync(created.Value.Id, Actor);
        Assert.True(commit.IsFailure);
        Assert.Equal(PlatformErrorCodes.ImportInvalidState, commit.Error.Code);
    }

    [PostgresFact]
    public async Task I08_PurgeExpiredRows_RemovesRowsOfOldCommittedBatches_AndKeepsTheBatch()
    {
        if (!fixture.Enabled) return;

        var tenant = Guid.CreateVersion7();
        await SeedImpSeriesAsync(tenant);
        await using var scope = await OpenScopeAsync(tenant);

        var created = await scope.Service.CreateAsync(
            new CreateImportRequest("test.lines", null, null, "Purge", null),
            Utf8("code,amount\nA-1,10\nA-2,20\n"), "lines.csv", "text/csv", Actor);
        Assert.True(created.IsSuccess, created.IsFailure ? created.Error.Message : "");

        await scope.Service.ParsePendingAsync();
        var commit = await scope.Service.CommitAsync(created.Value.Id, Actor);
        Assert.True(commit.IsSuccess, commit.IsFailure ? commit.Error.Message : "");

        await using (var conn = new NpgsqlConnection(fixture.AdminConnectionString))
        {
            await conn.OpenAsync();
            await using var backdate = conn.CreateCommand();
            backdate.CommandText = "UPDATE platform.import_batches SET committed_at = now() - interval '100 days' WHERE id = @id;";
            backdate.Parameters.AddWithValue("id", created.Value.Id);
            await backdate.ExecuteNonQueryAsync();
        }

        var purged = await scope.Service.PurgeExpiredRowsAsync(DateTimeOffset.UtcNow);
        Assert.Equal(2, purged);
        Assert.NotNull(await scope.Service.GetAsync(created.Value.Id));

        var preview = await scope.Service.GetPreviewAsync(created.Value.Id);
        Assert.Empty(preview!.Rows);
    }

    [PostgresFact]
    public async Task I09_TenantIsolation_AnotherTenantCannotSeeTheBatch()
    {
        if (!fixture.Enabled) return;

        var tenant = Guid.CreateVersion7();
        var otherTenant = Guid.CreateVersion7();
        await SeedImpSeriesAsync(tenant);
        await SeedImpSeriesAsync(otherTenant);
        await using var scope = await OpenScopeAsync(tenant);

        var created = await scope.Service.CreateAsync(
            new CreateImportRequest("test.lines", null, null, "Isolated", null),
            Utf8("code,amount\nA-1,10\n"), "lines.csv", "text/csv", Actor);
        Assert.True(created.IsSuccess, created.IsFailure ? created.Error.Message : "");

        await using var other = await OpenScopeAsync(otherTenant);
        Assert.Null(await other.Service.GetAsync(created.Value.Id));
        Assert.Null(await other.Service.GetPreviewAsync(created.Value.Id));
    }

    [PostgresFact]
    public async Task I10_ConcurrentCommit_OnlyOneCallerWins()
    {
        if (!fixture.Enabled) return;

        var tenant = Guid.CreateVersion7();
        await SeedImpSeriesAsync(tenant);
        await using var setup = await OpenScopeAsync(tenant);

        var created = await setup.Service.CreateAsync(
            new CreateImportRequest("test.lines", null, null, "Race", null),
            Utf8("code,amount\nA-1,10\nA-2,20\n"), "lines.csv", "text/csv", Actor);
        Assert.True(created.IsSuccess, created.IsFailure ? created.Error.Message : "");
        await setup.Service.ParsePendingAsync();

        var slowHandler = new FakeImportHandler { CommitDelay = TimeSpan.FromMilliseconds(250) };
        await using var left = await OpenScopeAsync(tenant, slowHandler);
        await using var right = await OpenScopeAsync(tenant, slowHandler);

        var results = await Task.WhenAll(
            left.Service.CommitAsync(created.Value.Id, Actor),
            right.Service.CommitAsync(created.Value.Id, Actor));

        var outcomes = string.Join(" | ", results.Select(result => result.IsSuccess
            ? $"ok:{result.Value.Status}:rows={result.Value.RowsCommitted}"
            : $"fail:{result.Error.Code}"));
        Assert.True(results.Count(result => result.IsSuccess) == 1, outcomes);
        var loser = Assert.Single(results, result => result.IsFailure);
        Assert.Equal(PlatformErrorCodes.ImportInvalidState, loser.Error.Code);

        var batch = await setup.Service.GetAsync(created.Value.Id);
        Assert.Equal("committed", batch!.Status);
        Assert.Equal(2, batch.RowsCommitted);
    }

    [PostgresFact]
    public async Task C01_TwentyParallelCommits_ExactlyOneWins()
    {
        if (!fixture.Enabled) return;

        var tenant = Guid.CreateVersion7();
        await SeedImpSeriesAsync(tenant);
        await using var setup = await OpenScopeAsync(tenant);
        var created = await setup.Service.CreateAsync(
            new CreateImportRequest("test.lines", null, null, "Race20", null),
            Utf8("code,amount\nA-1,10\nA-2,20\n"), "lines.csv", "text/csv", Actor);
        Assert.True(created.IsSuccess, created.IsFailure ? created.Error.Message : "");
        await setup.Service.ParsePendingAsync();

        var handler = new FakeImportHandler { CommitDelay = TimeSpan.FromMilliseconds(150) };
        var scopes = new List<TestScope>();
        try
        {
            for (var i = 0; i < 20; i++)
            {
                scopes.Add(await OpenScopeAsync(tenant, handler));
            }

            var results = await Task.WhenAll(
                scopes.Select(scope => scope.Service.CommitAsync(created.Value.Id, Actor)));

            Assert.True(results.Count(result => result.IsSuccess) == 1,
                $"winners={results.Count(result => result.IsSuccess)}");
            foreach (var loser in results.Where(result => result.IsFailure))
            {
                Assert.Equal(PlatformErrorCodes.ImportInvalidState, loser.Error.Code);
            }

            var batch = await setup.Service.GetAsync(created.Value.Id);
            Assert.Equal("committed", batch!.Status);
            Assert.Equal(2, batch.RowsCommitted);
            Assert.Equal(2, handler.CommittedRowNumbers.Count);
        }
        finally
        {
            foreach (var scope in scopes) await scope.DisposeAsync();
        }
    }

    [PostgresFact]
    public async Task C02_TwoImporters_OnDifferentBatches_ProgressIndependently()
    {
        if (!fixture.Enabled) return;

        var tenant = Guid.CreateVersion7();
        await SeedImpSeriesAsync(tenant);
        await using var setup = await OpenScopeAsync(tenant);
        var first = await setup.Service.CreateAsync(
            new CreateImportRequest("test.lines", null, null, "First", null),
            Utf8("code,amount\nA-1,10\nA-2,20\n"), "first.csv", "text/csv", Actor);
        var second = await setup.Service.CreateAsync(
            new CreateImportRequest("test.lines", null, null, "Second", null),
            Utf8("code,amount\nB-1,30\n"), "second.csv", "text/csv", Actor);
        Assert.True(first.IsSuccess && second.IsSuccess);
        Assert.NotEqual(first.Value.Number, second.Value.Number);
        Assert.Equal(2, await setup.Service.ParsePendingAsync());

        var handler = new FakeImportHandler { CommitDelay = TimeSpan.FromMilliseconds(150) };
        await using var left = await OpenScopeAsync(tenant, handler);
        await using var right = await OpenScopeAsync(tenant, handler);

        var results = await Task.WhenAll(
            left.Service.CommitAsync(first.Value.Id, Actor),
            right.Service.CommitAsync(second.Value.Id, Actor));

        Assert.All(results, result => Assert.True(result.IsSuccess,
            result.IsFailure ? result.Error.Message : ""));
        Assert.Equal(2, results[0].Value.RowsCommitted);
        Assert.Equal(1, results[1].Value.RowsCommitted);
        Assert.Equal([2, 2, 3], handler.CommittedRowNumbers.OrderBy(x => x).ToArray());
        Assert.Equal("committed", (await setup.Service.GetAsync(first.Value.Id))!.Status);
        Assert.Equal("committed", (await setup.Service.GetAsync(second.Value.Id))!.Status);
    }

    [PostgresFact]
    public async Task C03_CancelDuringCommit_Loses_AndTheBatchEndsCommitted()
    {
        if (!fixture.Enabled) return;

        var tenant = Guid.CreateVersion7();
        await SeedImpSeriesAsync(tenant);
        await using var setup = await OpenScopeAsync(tenant);
        var created = await setup.Service.CreateAsync(
            new CreateImportRequest("test.lines", null, null, "CancelRace", null),
            Utf8("code,amount\nA-1,10\nA-2,20\n"), "lines.csv", "text/csv", Actor);
        Assert.True(created.IsSuccess, created.IsFailure ? created.Error.Message : "");
        await setup.Service.ParsePendingAsync();

        var slowHandler = new FakeImportHandler { CommitDelay = TimeSpan.FromMilliseconds(500) };
        await using var committer = await OpenScopeAsync(tenant, slowHandler);
        await using var canceller = await OpenScopeAsync(tenant);

        var commitTask = committer.Service.CommitAsync(created.Value.Id, Actor);
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (DateTime.UtcNow < deadline
            && (await setup.Service.GetAsync(created.Value.Id))!.Status != "committing")
        {
            await Task.Delay(20);
        }
        Assert.Equal("committing", (await setup.Service.GetAsync(created.Value.Id))!.Status);

        var cancel = await canceller.Service.CancelAsync(created.Value.Id, Actor);
        Assert.True(cancel.IsFailure);
        Assert.Equal(PlatformErrorCodes.ImportInvalidState, cancel.Error.Code);

        var commit = await commitTask;
        Assert.True(commit.IsSuccess, commit.IsFailure ? commit.Error.Message : "");
        Assert.Equal("committed", (await setup.Service.GetAsync(created.Value.Id))!.Status);
    }

    // ---------- helpers ----------

    private async Task SeedImpSeriesAsync(Guid tenantId)
    {
        await using var conn = new NpgsqlConnection(fixture.AdminConnectionString);
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO platform.number_series
                (id, tenant_id, code, name_ar, name_en, prefix, padding, scope, format, start_value, step, is_locked, created_at)
            VALUES
                (@id, @tenantId, 'IMP', 'أرقام الاستيراد', 'Import numbers', 'IMP-', 4, 'tenant', '{prefix}{seq}', 1, 1, false, now());
            """;
        cmd.Parameters.AddWithValue("id", Guid.CreateVersion7());
        cmd.Parameters.AddWithValue("tenantId", tenantId);
        await cmd.ExecuteNonQueryAsync();
    }

    private async Task<TestScope> OpenScopeAsync(Guid tenantId, FakeImportHandler? handler = null)
    {
        var tenantContext = new SettableTenantContext();
        tenantContext.SetTenant(TenantId.From(tenantId));

        // The pipeline runs as the RLS-enforced application role, exactly as in a deployment, so
        // every tenant-scoped read and write must pass the row-level security policy.
        var appConnection = fixture.AppConnectionString + ";Pooling=false";
        var options = new DbContextOptionsBuilder<PlatformDbContext>()
            .UseNpgsql(appConnection)
            .UseSnakeCaseNamingConvention()
            .AddInterceptors(
                new TenantSessionInterceptor(tenantContext),
                new TenantTransactionInterceptor(tenantContext))
            .Options;
        var db = new PlatformDbContext(options, tenantContext);
        var handlerInstance = handler ?? new FakeImportHandler();

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = appConnection
            })
            .Build();

        var audit = new CapturingAuditLog();
        var storage = new InMemoryObjectStorage();
        var files = new PostgresFileService(
            configuration,
            tenantContext,
            storage,
            new UnavailableFileScanner(),
            new FakeFileAccessChecker(),
            audit);

        var clock = new FixedClock { UtcNow = DateTimeOffset.UtcNow };
        var service = new ImportService(
            db,
            [handlerInstance],
            files,
            new PostgresNumberAllocator(),
            new ImportFileReader(),
            audit,
            tenantContext,
            clock);

        return new TestScope(db, service, files, handlerInstance, audit);
    }

    private static MemoryStream Utf8(string text) => new(Encoding.UTF8.GetBytes(text));

    private sealed class TestScope(
        PlatformDbContext db,
        ImportService service,
        IFileService files,
        FakeImportHandler handler,
        CapturingAuditLog audit) : IAsyncDisposable
    {
        public PlatformDbContext Db { get; } = db;
        public ImportService Service { get; } = service;
        public IFileService Files { get; } = files;
        public FakeImportHandler Handler { get; } = handler;
        public CapturingAuditLog Audit { get; } = audit;

        public async ValueTask DisposeAsync() => await Db.DisposeAsync();
    }

    private sealed class FakeImportHandler : IImportTypeHandler
    {
        public ConcurrentBag<int> CommittedRowNumbers { get; } = [];

        public TimeSpan CommitDelay { get; init; } = TimeSpan.Zero;

        public string Code => "test.lines";
        public string OwnerModule => "platform";
        public string PermissionCode => "platform.test.import";
        public string NameAr => "بنود اختبار";
        public string NameEn => "Test lines";
        public IReadOnlyList<ImportColumn> Columns => ImportPipelinePostgresTests.Columns;
        public bool SupportsSkipErrors => true;
        public int MaxRows => 1000;
        public bool RequiresSecondVerification => false;

        public Task<ImportValidationResult> ValidateAsync(
            IReadOnlyList<ImportRowInput> rows,
            ImportContext context,
            CancellationToken cancellationToken = default)
        {
            var issues = new List<ImportValidationIssue>();
            foreach (var row in rows)
            {
                var amount = ToAmount(row);
                if (amount is null or > 1000m || amount < 0m)
                {
                    issues.Add(new ImportValidationIssue(
                        row.RowNo, "amount", ImportErrorCodes.ValueInvalid));
                }
            }
            return Task.FromResult(new ImportValidationResult(issues));
        }

        public async Task<IReadOnlyList<Guid>> CommitChunkAsync(
            IReadOnlyList<ImportRowInput> rows,
            ImportContext context,
            DbConnection connection,
            DbTransaction transaction,
            CancellationToken cancellationToken = default)
        {
            if (CommitDelay > TimeSpan.Zero)
            {
                await Task.Delay(CommitDelay, cancellationToken);
            }

            var ids = new List<Guid>(rows.Count);
            foreach (var row in rows)
            {
                CommittedRowNumbers.Add(row.RowNo);
                ids.Add(Guid.CreateVersion7());
            }
            return ids;
        }

        private static decimal? ToAmount(ImportRowInput row)
        {
            if (!row.Parsed.TryGetValue("amount", out var value) || value is null)
            {
                return null;
            }
            return value switch
            {
                decimal d => d,
                JsonElement { ValueKind: JsonValueKind.Number } element when element.TryGetDecimal(out var parsed) => parsed,
                _ => null
            };
        }
    }

    private sealed class CapturingAuditLog : IAuditLog
    {
        public ConcurrentBag<AuditEntry> Entries { get; } = [];

        public Task WriteAsync(
            DbConnection connection,
            DbTransaction transaction,
            AuditEntry entry,
            CancellationToken cancellationToken = default)
        {
            Entries.Add(entry);
            return Task.CompletedTask;
        }
    }

    private sealed class FixedClock : IClock
    {
        public DateTimeOffset UtcNow { get; set; }
    }
}
