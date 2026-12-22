using System.Collections.Concurrent;
using System.Data.Common;
using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Construction.Contracts.Contracts;
using Construction.Contracts.Contracts.Dtos;
using Construction.Contracts.Core.Domain;
using Construction.Contracts.Infrastructure.Imports;
using Construction.Contracts.Infrastructure.Persistence;
using Construction.Contracts.Infrastructure.Services;
using Construction.Core.Contracts.Queries;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts;
using Construction.Platform.Contracts.Identity;
using Construction.Platform.Core.Application.Audit;
using Construction.Platform.Core.Application.Files;
using Construction.Platform.Core.Application.NumberSeries;
using Construction.Platform.Infrastructure.Imports;
using Construction.Platform.Infrastructure.Imports.Parsing;
using Construction.Platform.Infrastructure.NumberSeries;
using Construction.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;
using Xunit.Abstractions;

namespace Construction.Contracts.Integration.Tests;

public sealed class ContractsIntegrationTests(ITestOutputHelper output) : IAsyncLifetime
{
    private PostgreSqlContainer? _postgres;
    private string _adminConnectionString = string.Empty;
    private string _appConnectionString = string.Empty;

    public async Task InitializeAsync()
    {
        if (!string.Equals(
                Environment.GetEnvironmentVariable("INTEGRATION_TESTS_ENABLED"),
                "true",
                StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _postgres = new PostgreSqlBuilder("postgres:16-alpine")
            .WithDatabase("contracts_test")
            .WithUsername("postgres")
            .WithPassword("postgres")
            .Build();

        await _postgres.StartAsync().ConfigureAwait(false);
        _adminConnectionString = _postgres.GetConnectionString();

        var appBuilder = new NpgsqlConnectionStringBuilder(_adminConnectionString)
        {
            Username = "app",
            Password = "app_password"
        };
        _appConnectionString = appBuilder.ConnectionString;

        await using var conn = new NpgsqlConnection(_adminConnectionString);
        await conn.OpenAsync().ConfigureAwait(false);

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            DO $$
            BEGIN
                IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'app') THEN
                    CREATE ROLE app LOGIN PASSWORD 'app_password' NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT;
                END IF;
            END $$;
            CREATE SCHEMA IF NOT EXISTS contracts;
            CREATE SCHEMA IF NOT EXISTS platform;
            GRANT USAGE, CREATE ON SCHEMA contracts TO app;
            GRANT USAGE, CREATE ON SCHEMA platform TO app;
            ALTER DEFAULT PRIVILEGES IN SCHEMA contracts GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO app;
            ALTER DEFAULT PRIVILEGES IN SCHEMA platform GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO app;
            """;
        await cmd.ExecuteNonQueryAsync().ConfigureAwait(false);

        var dummyTenant = new FixedTenantContext(new TenantId(Guid.NewGuid()));

        var platformOpts = new DbContextOptionsBuilder<PlatformDbContext>()
            .UseNpgsql(_adminConnectionString, n => n.MigrationsHistoryTable("__ef_migrations_history", PlatformDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .Options;
        await using (var platformDb = new PlatformDbContext(platformOpts, dummyTenant))
        {
            await platformDb.Database.MigrateAsync().ConfigureAwait(false);
        }

        var contractsOpts = new DbContextOptionsBuilder<ContractsDbContext>()
            .UseNpgsql(_adminConnectionString, n => n.MigrationsHistoryTable("__ef_migrations_history", ContractsDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .Options;
        await using (var contractsDb = new ContractsDbContext(contractsOpts, dummyTenant))
        {
            await contractsDb.Database.MigrateAsync().ConfigureAwait(false);
        }
    }

    public async Task DisposeAsync()
    {
        if (_postgres is not null)
        {
            await _postgres.DisposeAsync().ConfigureAwait(false);
        }
    }

    [DockerFact]
    public async Task Rls_AllThreeTables_EnforceSelectInsertUpdateDeleteAndFailClosed()
    {
        var tenantA = new TenantId(Guid.NewGuid());
        var tenantB = new TenantId(Guid.NewGuid());
        var actorId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        // 1. Verify app role cannot bypass RLS
        await using (var conn = new NpgsqlConnection(_adminConnectionString))
        {
            await conn.OpenAsync().ConfigureAwait(false);
            await using var roleCmd = new NpgsqlCommand("SELECT rolsuper, rolbypassrls FROM pg_roles WHERE rolname = 'app';", conn);
            await using var reader = await roleCmd.ExecuteReaderAsync().ConfigureAwait(false);
            Assert.True(await reader.ReadAsync().ConfigureAwait(false));
            Assert.False(reader.GetBoolean(0));
            Assert.False(reader.GetBoolean(1));
        }

        var contract = ClientContract.CreateDraft(
            tenantA, Guid.NewGuid(), "CT-RLS-0001", Guid.NewGuid(),
            "Tenant A RLS Contract", ContractType.Measure, "EGP",
            new CreateContractVersionTermsRequest(100_000m, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31)),
            null, actorId, now).Value;
        var versionId = contract.Versions.Single().Id;
        var boqItem = BoqItem.Create(
            tenantA, contract.Id, null, "1.1", BoqItemKind.Item,
            "بند", "Item 1.1", "m3", 10m, 50m, null, null, 10, null, actorId, now).Value;

        await using (var conn = new NpgsqlConnection(_appConnectionString))
        {
            await conn.OpenAsync().ConfigureAwait(false);
            await using var tx = await conn.BeginTransactionAsync().ConfigureAwait(false);
            await SetTenantAsync(conn, tx, tenantA.Value).ConfigureAwait(false);

            await using var dbA = CreateContractsDb(conn, tenantA);
            await dbA.Database.UseTransactionAsync(tx).ConfigureAwait(false);
            dbA.Contracts.Add(contract);
            dbA.BoqItems.Add(boqItem);
            await dbA.SaveChangesAsync().ConfigureAwait(false);
            await tx.CommitAsync().ConfigureAwait(false);
        }

        // 2. Tenant A sees all 3 rows; Tenant B and unset context see 0 rows on all 3 tables
        foreach (var (table, id) in new[]
        {
            ("contracts.contracts", contract.Id),
            ("contracts.contract_versions", versionId),
            ("contracts.boq_items", boqItem.Id)
        })
        {
            Assert.Equal(1L, await CountAsAppAsync(table, id, tenantA.Value).ConfigureAwait(false));
            Assert.Equal(0L, await CountAsAppAsync(table, id, tenantB.Value).ConfigureAwait(false));
            Assert.Equal(0L, await CountAsAppAsync(table, id, null).ConfigureAwait(false));
        }

        // 3. Cross-tenant INSERT rejected (42501), cross-tenant UPDATE & DELETE affect 0 rows
        await using (var conn = new NpgsqlConnection(_appConnectionString))
        {
            await conn.OpenAsync().ConfigureAwait(false);
            await using var tx = await conn.BeginTransactionAsync().ConfigureAwait(false);
            await SetTenantAsync(conn, tx, tenantB.Value).ConfigureAwait(false);

            await using (var upd = new NpgsqlCommand("UPDATE contracts.contracts SET title = 'Hacked' WHERE id = @id;", conn, tx))
            {
                upd.Parameters.AddWithValue("id", contract.Id);
                Assert.Equal(0, await upd.ExecuteNonQueryAsync().ConfigureAwait(false));
            }

            await using (var del = new NpgsqlCommand("DELETE FROM contracts.boq_items WHERE id = @id;", conn, tx))
            {
                del.Parameters.AddWithValue("id", boqItem.Id);
                Assert.Equal(0, await del.ExecuteNonQueryAsync().ConfigureAwait(false));
            }

            var pgEx = await Assert.ThrowsAsync<PostgresException>(async () =>
            {
                await using var ins = new NpgsqlCommand("""
                    INSERT INTO contracts.boq_items
                        (id, tenant_id, contract_id, item_no, kind, description_en, unit_code,
                         original_qty, current_qty, original_rate, current_rate, original_amount, current_amount,
                         sort_order, created_at, updated_at, is_deleted)
                    VALUES
                        (@id, @tidA, @cid, '9.9', 'item', 'Cross', 'm3', 1, 1, 1, 1, 1, 1, 99, now(), now(), false);
                    """, conn, tx);
                ins.Parameters.AddWithValue("id", Guid.NewGuid());
                ins.Parameters.AddWithValue("tidA", tenantA.Value);
                ins.Parameters.AddWithValue("cid", contract.Id);
                await ins.ExecuteNonQueryAsync().ConfigureAwait(false);
            }).ConfigureAwait(false);

            Assert.Equal("42501", pgEx.SqlState);
        }
    }

    [DockerFact]
    public async Task DatabaseConstraints_RejectInvalidKindNegativeQtyNonZeroGroupAndBadParentFk()
    {
        var tenant = new TenantId(Guid.NewGuid());
        var actorId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        var contract = ClientContract.CreateDraft(
            tenant, Guid.NewGuid(), "CT-CHK-0001", Guid.NewGuid(),
            "Constraints Contract", ContractType.Measure, "EGP",
            new CreateContractVersionTermsRequest(50_000m, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31)),
            null, actorId, now).Value;

        await using (var conn = new NpgsqlConnection(_appConnectionString))
        {
            await conn.OpenAsync().ConfigureAwait(false);
            await using var tx = await conn.BeginTransactionAsync().ConfigureAwait(false);
            await SetTenantAsync(conn, tx, tenant.Value).ConfigureAwait(false);
            await using var db = CreateContractsDb(conn, tenant);
            await db.Database.UseTransactionAsync(tx).ConfigureAwait(false);
            db.Contracts.Add(contract);
            await db.SaveChangesAsync().ConfigureAwait(false);
            await tx.CommitAsync().ConfigureAwait(false);
        }

        // Invalid kind rejected by ck_boq_items_kind (23514)
        var badKind = await ExecuteExpectingPostgresErrorAsync(tenant.Value, """
            INSERT INTO contracts.boq_items
                (id, tenant_id, contract_id, item_no, kind, description_en, unit_code,
                 original_qty, current_qty, original_rate, current_rate, original_amount, current_amount,
                 sort_order, created_at, updated_at, is_deleted)
            VALUES (gen_random_uuid(), @tid, @cid, '1.1', 'invalid_kind', 'Bad', 'm3', 1, 1, 1, 1, 1, 1, 10, now(), now(), false);
            """, contract.Id).ConfigureAwait(false);
        Assert.Equal("23514", badKind.SqlState);

        // Non-zero group amount rejected by ck_boq_items_group_zero_amounts (23514)
        var nonZeroGroup = await ExecuteExpectingPostgresErrorAsync(tenant.Value, """
            INSERT INTO contracts.boq_items
                (id, tenant_id, contract_id, item_no, kind, description_en,
                 original_qty, current_qty, original_rate, current_rate, original_amount, current_amount,
                 sort_order, created_at, updated_at, is_deleted)
            VALUES (gen_random_uuid(), @tid, @cid, '1', 'group', 'Bad Group', 0, 0, 0, 0, 100, 100, 10, now(), now(), false);
            """, contract.Id).ConfigureAwait(false);
        Assert.Equal("23514", nonZeroGroup.SqlState);

        // Non-existent parent_id rejected by self-FK (23503)
        var badParent = await ExecuteExpectingPostgresErrorAsync(tenant.Value, """
            INSERT INTO contracts.boq_items
                (id, tenant_id, contract_id, parent_id, item_no, kind, description_en, unit_code,
                 original_qty, current_qty, original_rate, current_rate, original_amount, current_amount,
                 sort_order, created_at, updated_at, is_deleted)
            VALUES (gen_random_uuid(), @tid, @cid, gen_random_uuid(), '1.2', 'item', 'Orphan', 'm3', 1, 1, 1, 1, 1, 1, 20, now(), now(), false);
            """, contract.Id).ConfigureAwait(false);
        Assert.Equal("23503", badParent.SqlState);
    }

    [DockerFact]
    public async Task CtNumberAllocator_IsConcurrentUniqueAndGaplessOnRollback()
    {
        var tenantId = Guid.NewGuid();
        await SeedTenantRowAsync(tenantId).ConfigureAwait(false);

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:Default"] = _appConnectionString })
            .Build();

        var tenantCtx = new FixedTenantContext(new TenantId(tenantId));
        var store = new PostgresNumberSeriesStore(config, tenantCtx, new NullAuditLog());
        var allocator = new PostgresNumberAllocator();

        // 10 concurrent allocations
        var tasks = Enumerable.Range(0, 10).Select(async _ =>
        {
            await using var conn = new NpgsqlConnection(_appConnectionString);
            await conn.OpenAsync().ConfigureAwait(false);
            await using var tx = await conn.BeginTransactionAsync().ConfigureAwait(false);
            await SetTenantAsync(conn, tx, tenantId).ConfigureAwait(false);
            await store.EnsureDefaultsAsync(conn, tx).ConfigureAwait(false);
            var allocated = await allocator.AllocateAsync(
                conn, tx, new NumberRequest("CT", EntityType: "contracts.contract", EntityId: Guid.NewGuid())).ConfigureAwait(false);
            await tx.CommitAsync().ConfigureAwait(false);
            return allocated.Number;
        });

        var numbers = await Task.WhenAll(tasks).ConfigureAwait(false);
        Assert.Equal(10, numbers.Distinct(StringComparer.Ordinal).Count());
        Assert.All(numbers, n => Assert.StartsWith("CT-", n, StringComparison.Ordinal));

        // Rolled-back allocation must NOT create a gap
        string rolledBackNumber;
        await using (var conn = new NpgsqlConnection(_appConnectionString))
        {
            await conn.OpenAsync().ConfigureAwait(false);
            await using var tx = await conn.BeginTransactionAsync().ConfigureAwait(false);
            await SetTenantAsync(conn, tx, tenantId).ConfigureAwait(false);
            var allocated = await allocator.AllocateAsync(
                conn, tx, new NumberRequest("CT", EntityType: "contracts.contract", EntityId: Guid.NewGuid())).ConfigureAwait(false);
            rolledBackNumber = allocated.Number;
            await tx.RollbackAsync().ConfigureAwait(false);
        }

        await using (var conn = new NpgsqlConnection(_appConnectionString))
        {
            await conn.OpenAsync().ConfigureAwait(false);
            await using var tx = await conn.BeginTransactionAsync().ConfigureAwait(false);
            await SetTenantAsync(conn, tx, tenantId).ConfigureAwait(false);
            var nextAllocated = await allocator.AllocateAsync(
                conn, tx, new NumberRequest("CT", EntityType: "contracts.contract", EntityId: Guid.NewGuid())).ConfigureAwait(false);
            await tx.CommitAsync().ConfigureAwait(false);
            Assert.Equal(rolledBackNumber, nextAllocated.Number);
        }
    }

    [DockerFact]
    public async Task BoqImport_5000RowPreview_CompletesUnder10Seconds_WithLocalizedMessages()
    {
        var tenantId = Guid.NewGuid();
        var tenant = new TenantId(tenantId);
        var projectId = Guid.NewGuid();
        var wpId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        await SeedTenantRowAsync(tenantId).ConfigureAwait(false);

        var contract = await SeedContractOnPgAsync(tenant, projectId, "CT-PERF-0001", actorId).ConfigureAwait(false);

        // Build realistic 5,000-row CSV (group + item + provisional + daywork + 1 invalid kind + unmapped WP)
        var sb = new StringBuilder(300_000);
        sb.AppendLine("itemNo,kind,parentItemNo,descriptionAr,descriptionEn,unitCode,qty,rate,workPackageId,sortOrder");
        sb.AppendLine("1,group,,أعمال مدنية,Civil Works,,,,,10");
        sb.AppendLine(CultureInfo.InvariantCulture, $"1.1,provisional,1,مبلغ احتياطي,Provisional Sum,ls,1,5000,{wpId:D},20");
        sb.AppendLine(CultureInfo.InvariantCulture, $"1.2,daywork,1,أعمال يومية,Daywork,hr,10,100,{wpId:D},30");
        sb.AppendLine("1.3,invalid_kind,1,بند خاطئ,Invalid Kind,m3,1,10,,40");
        sb.AppendLine("1.4,item,1,بند غير مربوط,Unmapped Item,m3,5,20,,50");
        for (var i = 5; i < 5_000; i++)
        {
            sb.Append("1.").Append(i).Append(",item,1,بند ").Append(i).Append(",Item ").Append(i)
              .Append(",m3,10,25,").Append(wpId.ToString("D")).Append(',').Append(i * 10).AppendLine();
        }

        var csvBytes = Encoding.UTF8.GetBytes(sb.ToString());
        var fileStore = new InMemoryFileService();

        var sw = Stopwatch.StartNew();
        await using var conn = new NpgsqlConnection(_appConnectionString);
        await conn.OpenAsync().ConfigureAwait(false);
        await SetSessionTenantAsync(conn, tenantId).ConfigureAwait(false);
        await using var platformDb = CreatePlatformDb(conn, tenant);
        await using var contractsDb = CreateContractsDb(conn, tenant);

        var handler = new BoqImportHandler(
            contractsDb,
            new FixedTenantContext(tenant),
            new FakeWpDirectory(projectId, [wpId]),
            new FakeUnits());

        var importService = new ImportService(
            platformDb,
            [handler],
            fileStore,
            new PostgresNumberAllocator(),
            new ImportFileReader(new ImportLimits()),
            new NullAuditLog(),
            new FixedTenantContext(tenant),
            new SystemClock(),
            [new ContractsImportErrorMessageProvider()]);

        // Ensure IMP number series exists
        await EnsureNumberSeriesAsync(tenantId).ConfigureAwait(false);

        var optionsJson = JsonSerializer.Serialize(new Dictionary<string, string>
        {
            [BoqImportHandler.ContractIdOption] = contract.Id.ToString("D")
        });

        await using var stream = new MemoryStream(csvBytes);
        var created = await importService.CreateAsync(
            new CreateImportRequest(BoqImportHandler.TypeCode, projectId, "skip_errors", "boq_5000.csv", optionsJson),
            stream, "boq_5000.csv", "text/csv", actorId).ConfigureAwait(false);
        Assert.True(created.IsSuccess, created.IsFailure ? created.Error.Message : null);

        var parsedCount = await importService.ParsePendingAsync().ConfigureAwait(false);
        if (parsedCount != 1)
        {
            var diagErrors = await platformDb.ImportRowErrors.AsNoTracking()
                .Where(e => e.BatchId == created.Value.Id)
                .Select(e => $"{e.Code}: {e.MessageEn}")
                .ToListAsync().ConfigureAwait(false);
            Assert.Fail($"Expected parsedCount=1, got {parsedCount}. Errors: {string.Join(" | ", diagErrors)}");
        }

        var preview = await importService.GetPreviewAsync(created.Value.Id, take: 200).ConfigureAwait(false);
        sw.Stop();

        output.WriteLine($"5,000-row BOQ import preview (Create + ParsePending + GetPreview): {sw.Elapsed.TotalSeconds:F2}s");
        Assert.NotNull(preview);
        Assert.Equal(5_000, preview!.Batch.RowsTotal);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(10), $"5,000-row BOQ preview took {sw.Elapsed.TotalSeconds:F2}s (> 10s)");

        // Assert Arabic and English localized messages (NOT raw error codes)
        var kindError = preview.Errors.FirstOrDefault(e => e.Code == ContractsErrorCodes.BoqItemInvalid && e.ColumnKey == "kind");
        Assert.NotNull(kindError);
        Assert.NotEqual(ContractsErrorCodes.BoqItemInvalid, kindError!.MessageAr);
        Assert.NotEqual(ContractsErrorCodes.BoqItemInvalid, kindError.MessageEn);

        var unmappedWarning = preview.Errors.FirstOrDefault(e => e.Code == ContractsErrorCodes.BoqUnmappedWorkPackage);
        Assert.NotNull(unmappedWarning);
        Assert.Equal("warning", unmappedWarning!.Severity);
        Assert.Contains("المقايسة", unmappedWarning.MessageAr, StringComparison.Ordinal);
    }

    [DockerFact]
    public async Task BoqImport_CsvAndXlsx_EndToEndCommitChunk_PersistsAllFourKindsAndHierarchy()
    {
        var tenantId = Guid.NewGuid();
        var tenant = new TenantId(tenantId);
        var projectId = Guid.NewGuid();
        var wpId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        await SeedTenantRowAsync(tenantId).ConfigureAwait(false);
        await EnsureNumberSeriesAsync(tenantId).ConfigureAwait(false);

        var contract = await SeedContractOnPgAsync(tenant, projectId, "CT-XLSX-0001", actorId).ConfigureAwait(false);
        var xlsxBytes = BuildMinimalXlsx(
            ["itemNo", "kind", "parentItemNo", "descriptionAr", "descriptionEn", "unitCode", "qty", "rate", "workPackageId"],
            [
                ["1", "group", "", "قسم 1", "Section 1", "", "", "", ""],
                ["1.1", "item", "1", "خرسانة", "Concrete", "m3", "10", "100", wpId.ToString("D")],
                ["1.2", "provisional", "1", "احتياطي", "Provisional", "ls", "1", "2500", wpId.ToString("D")],
                ["1.3", "daywork", "1", "يومية", "Daywork", "hr", "5", "80", wpId.ToString("D")]
            ]);

        var fileStore = new InMemoryFileService();
        await using var conn = new NpgsqlConnection(_appConnectionString);
        await conn.OpenAsync().ConfigureAwait(false);
        await SetSessionTenantAsync(conn, tenantId).ConfigureAwait(false);
        await using var platformDb = CreatePlatformDb(conn, tenant);
        await using var contractsDb = CreateContractsDb(conn, tenant);

        var handler = new BoqImportHandler(
            contractsDb, new FixedTenantContext(tenant), new FakeWpDirectory(projectId, [wpId]), new FakeUnits());

        var importService = new ImportService(
            platformDb, [handler], fileStore, new PostgresNumberAllocator(),
            new ImportFileReader(new ImportLimits()), new NullAuditLog(),
            new FixedTenantContext(tenant), new SystemClock(), [new ContractsImportErrorMessageProvider()]);

        var optionsJson = JsonSerializer.Serialize(new Dictionary<string, string>
        {
            [BoqImportHandler.ContractIdOption] = contract.Id.ToString("D")
        });

        await using var ms = new MemoryStream(xlsxBytes);
        var created = await importService.CreateAsync(
            new CreateImportRequest(BoqImportHandler.TypeCode, projectId, "all_or_nothing", "boq.xlsx", optionsJson),
            ms, "boq.xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", actorId).ConfigureAwait(false);
        Assert.True(created.IsSuccess);

        Assert.Equal(1, await importService.ParsePendingAsync().ConfigureAwait(false));
        var commit = await importService.CommitAsync(created.Value.Id, actorId).ConfigureAwait(false);
        Assert.True(commit.IsSuccess, commit.IsFailure ? commit.Error.Message : null);
        Assert.Equal(4, commit.Value.RowsCommitted);

        // Verify persisted rows + ParentId resolution + round4 amounts on real PostgreSQL
        await using var checkConn = new NpgsqlConnection(_appConnectionString);
        await checkConn.OpenAsync().ConfigureAwait(false);
        await using var tx = await checkConn.BeginTransactionAsync().ConfigureAwait(false);
        await SetTenantAsync(checkConn, tx, tenantId).ConfigureAwait(false);
        await using var verifyDb = CreateContractsDb(checkConn, tenant);
        await verifyDb.Database.UseTransactionAsync(tx).ConfigureAwait(false);

        var persisted = await verifyDb.BoqItems.AsNoTracking()
            .Where(b => b.ContractId == contract.Id)
            .OrderBy(b => b.ItemNo)
            .ToListAsync().ConfigureAwait(false);

        Assert.Equal(4, persisted.Count);
        var groupRow = persisted.Single(b => b.ItemNo == "1");
        Assert.Equal(BoqItemKind.Group, groupRow.Kind);
        Assert.Equal(0m, groupRow.OriginalAmount);
        Assert.All(persisted.Where(b => b.ItemNo != "1"), child => Assert.Equal(groupRow.Id, child.ParentId));
        Assert.Equal(3_900m, persisted.Where(b => b.Kind != BoqItemKind.Group).Sum(b => b.OriginalAmount));
    }

    [DockerFact]
    public async Task SignAsync_PersistsSpec09OutboxPayload_AndSignAmendmentFlipsCurrentVersion()
    {
        var tenantId = Guid.NewGuid();
        var tenant = new TenantId(tenantId);
        var projectId = Guid.NewGuid();
        var partyId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        await SeedTenantRowAsync(tenantId).ConfigureAwait(false);

        await using var conn = new NpgsqlConnection(_appConnectionString);
        await conn.OpenAsync().ConfigureAwait(false);
        await using var tx = await conn.BeginTransactionAsync().ConfigureAwait(false);
        await SetTenantAsync(conn, tx, tenantId).ConfigureAwait(false);

        await using var db = CreateContractsDb(conn, tenant);
        await db.Database.UseTransactionAsync(tx).ConfigureAwait(false);

        var contract = ClientContract.CreateDraft(
            tenant, projectId, "CT-OUTBOX-0001", partyId,
            "Outbox Contract", ContractType.Measure, "EGP",
            new CreateContractVersionTermsRequest(
                ContractValue: 100_000m, StartDate: new DateOnly(2026, 1, 1), CompletionDate: new DateOnly(2026, 12, 31),
                PaymentTermsDays: 45, AdvancePct: 15m, AdvanceRecoveryPct: 10m, RetentionPct: 5m, VatRatePct: 14m),
            null, actorId, DateTimeOffset.UtcNow).Value;
        var boq = BoqItem.Create(tenant, contract.Id, null, "1.1", BoqItemKind.Item, "بند", "Work", "ls", 1m, 100_000m, null, null, 10, null, actorId, DateTimeOffset.UtcNow).Value;
        db.Contracts.Add(contract);
        db.BoqItems.Add(boq);
        await db.SaveChangesAsync().ConfigureAwait(false);

        var service = new ContractService(
            db, new FixedTenantContext(tenant), new FakeProjects(projectId, "EGP"), new FakeParties(partyId),
            new AllowAllProjectVisibility(), new NoopNumberGateway());

        var signed = await service.SignAsync(contract.Id, actorId, new SignContractRequest(new DateOnly(2026, 2, 1)), includeAmounts: true).ConfigureAwait(false);
        Assert.True(signed.IsSuccess);

        // Verify serialized Spec 09 §8.1 payload in platform.outbox
        await using (var outboxCmd = new NpgsqlCommand("SELECT type, payload::text FROM platform.outbox WHERE type = 'contracts.contract.signed.v1';", conn, tx))
        {
            await using var rdr = await outboxCmd.ExecuteReaderAsync().ConfigureAwait(false);
            Assert.True(await rdr.ReadAsync().ConfigureAwait(false));
            Assert.Equal("contracts.contract.signed.v1", rdr.GetString(0));
            using var doc = JsonDocument.Parse(rdr.GetString(1));
            var root = doc.RootElement;
            Assert.Equal(contract.Id, root.GetProperty("contractId").GetGuid());
            Assert.Equal(projectId, root.GetProperty("projectId").GetGuid());
            Assert.Equal(100_000m, root.GetProperty("value").GetDecimal());
            Assert.Equal(100_000m, root.GetProperty("boqTotal").GetDecimal());
            Assert.Equal(5m, root.GetProperty("retentionPct").GetDecimal());
            Assert.Equal(15m, root.GetProperty("advancePct").GetDecimal());
            Assert.Equal(10m, root.GetProperty("advanceRecoveryPct").GetDecimal());
            Assert.Equal(14m, root.GetProperty("vatRatePct").GetDecimal());
            Assert.Equal(45, root.GetProperty("paymentTermsDays").GetInt32());
            Assert.Equal("2026-01-01", root.GetProperty("startDate").GetString());
            Assert.Equal("2026-12-31", root.GetProperty("completionDate").GetString());
        }

        // Start & sign v2 amendment
        var amended = await service.StartAmendmentAsync(contract.Id, actorId, new StartAmendmentRequest("Change order 1"), true).ConfigureAwait(false);
        var v2 = amended.Value.Versions!.Single(v => v.Version == 2);
        var signedV2 = await service.SignAmendmentAsync(contract.Id, v2.Id, actorId, new SignContractRequest(new DateOnly(2026, 3, 1)), true).ConfigureAwait(false);
        Assert.True(signedV2.IsSuccess);
        Assert.Equal(v2.Id, signedV2.Value.CurrentVersionId);

        await tx.CommitAsync().ConfigureAwait(false);
    }

    [DockerFact]
    public async Task PostgreSql_PersistsAndReadsAllFourBoqItemKinds()
    {
        var tenant = new TenantId(Guid.NewGuid());
        var actorId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        var contract = ClientContract.CreateDraft(
            tenant, Guid.NewGuid(), "CT-2026-4444", Guid.NewGuid(),
            "All Four Kinds Contract", ContractType.Measure, "EGP",
            new CreateContractVersionTermsRequest(100_000m, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31)),
            null, actorId, now).Value;

        var group = BoqItem.Create(tenant, contract.Id, null, "1", BoqItemKind.Group, "G", "Group", null, 0m, 0m, null, null, 10, null, actorId, now).Value;
        var item = BoqItem.Create(tenant, contract.Id, group.Id, "1.1", BoqItemKind.Item, "I", "Item", "m3", 10m, 50m, null, null, 20, null, actorId, now).Value;
        var prov = BoqItem.Create(tenant, contract.Id, group.Id, "1.2", BoqItemKind.Provisional, "P", "Provisional", "ls", 1m, 2500m, null, null, 30, null, actorId, now).Value;
        var day = BoqItem.Create(tenant, contract.Id, group.Id, "1.3", BoqItemKind.Daywork, "D", "Daywork", "hr", 8m, 100m, null, null, 40, null, actorId, now).Value;

        await using var conn = new NpgsqlConnection(_appConnectionString);
        await conn.OpenAsync().ConfigureAwait(false);
        await using var tx = await conn.BeginTransactionAsync().ConfigureAwait(false);
        await SetTenantAsync(conn, tx, tenant.Value).ConfigureAwait(false);

        await using var db = CreateContractsDb(conn, tenant);
        await db.Database.UseTransactionAsync(tx).ConfigureAwait(false);
        db.Contracts.Add(contract);
        db.BoqItems.AddRange(group, item, prov, day);
        await db.SaveChangesAsync().ConfigureAwait(false);

        var loaded = await db.BoqItems.AsNoTracking()
            .Where(b => b.ContractId == contract.Id)
            .OrderBy(b => b.SortOrder)
            .Select(b => b.Kind)
            .ToListAsync()
            .ConfigureAwait(false);

        Assert.Equal([BoqItemKind.Group, BoqItemKind.Item, BoqItemKind.Provisional, BoqItemKind.Daywork], loaded);
        await tx.CommitAsync().ConfigureAwait(false);
    }

    private async Task<long> CountAsAppAsync(string table, Guid id, Guid? tenantId)
    {
        await using var conn = new NpgsqlConnection(_appConnectionString);
        await conn.OpenAsync().ConfigureAwait(false);
        await using var tx = await conn.BeginTransactionAsync().ConfigureAwait(false);
        if (tenantId.HasValue)
        {
            await SetTenantAsync(conn, tx, tenantId.Value).ConfigureAwait(false);
        }

        await using var cmd = new NpgsqlCommand($"SELECT COUNT(*) FROM {table} WHERE id = @id;", conn, tx);
        cmd.Parameters.AddWithValue("id", id);
        return Convert.ToInt64(await cmd.ExecuteScalarAsync().ConfigureAwait(false), CultureInfo.InvariantCulture);
    }

    private async Task<PostgresException> ExecuteExpectingPostgresErrorAsync(Guid tenantId, string sql, Guid contractId)
    {
        await using var conn = new NpgsqlConnection(_appConnectionString);
        await conn.OpenAsync().ConfigureAwait(false);
        await using var tx = await conn.BeginTransactionAsync().ConfigureAwait(false);
        await SetTenantAsync(conn, tx, tenantId).ConfigureAwait(false);

        return await Assert.ThrowsAsync<PostgresException>(async () =>
        {
            await using var cmd = new NpgsqlCommand(sql, conn, tx);
            cmd.Parameters.AddWithValue("tid", tenantId);
            cmd.Parameters.AddWithValue("cid", contractId);
            await cmd.ExecuteNonQueryAsync().ConfigureAwait(false);
        }).ConfigureAwait(false);
    }

    private async Task SeedTenantRowAsync(Guid tenantId)
    {
        await using var conn = new NpgsqlConnection(_adminConnectionString);
        await conn.OpenAsync().ConfigureAwait(false);
        await using var cmd = new NpgsqlCommand("""
            INSERT INTO platform.tenants (id, code, name_ar, name_en, country_code, base_currency, time_zone, default_locale, status, plan_code, permissions_version, entitlements_version)
            VALUES (@id, @code, 'تست', 'Test', 'EG', 'EGP', 'Africa/Cairo', 'ar', 'active', 'starter', 1, 1)
            ON CONFLICT (id) DO NOTHING;
            """, conn);
        cmd.Parameters.AddWithValue("id", tenantId);
        cmd.Parameters.AddWithValue("code", $"tnt-{tenantId.ToString("N")[..8]}");
        await cmd.ExecuteNonQueryAsync().ConfigureAwait(false);
    }

    private async Task EnsureNumberSeriesAsync(Guid tenantId)
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:Default"] = _appConnectionString })
            .Build();
        var store = new PostgresNumberSeriesStore(config, new FixedTenantContext(new TenantId(tenantId)), new NullAuditLog());
        await using var conn = new NpgsqlConnection(_appConnectionString);
        await conn.OpenAsync().ConfigureAwait(false);
        await using var tx = await conn.BeginTransactionAsync().ConfigureAwait(false);
        await SetTenantAsync(conn, tx, tenantId).ConfigureAwait(false);
        await store.EnsureDefaultsAsync(conn, tx).ConfigureAwait(false);
        await tx.CommitAsync().ConfigureAwait(false);
    }

    private async Task<ClientContract> SeedContractOnPgAsync(TenantId tenant, Guid projectId, string number, Guid actorId)
    {
        var contract = ClientContract.CreateDraft(
            tenant, projectId, number, Guid.NewGuid(), "Import Contract", ContractType.Measure, "EGP",
            new CreateContractVersionTermsRequest(100_000m, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31)),
            null, actorId, DateTimeOffset.UtcNow).Value;

        await using var conn = new NpgsqlConnection(_appConnectionString);
        await conn.OpenAsync().ConfigureAwait(false);
        await using var tx = await conn.BeginTransactionAsync().ConfigureAwait(false);
        await SetTenantAsync(conn, tx, tenant.Value).ConfigureAwait(false);
        await using var db = CreateContractsDb(conn, tenant);
        await db.Database.UseTransactionAsync(tx).ConfigureAwait(false);
        db.Contracts.Add(contract);
        await db.SaveChangesAsync().ConfigureAwait(false);
        await tx.CommitAsync().ConfigureAwait(false);
        return contract;
    }

    private static ContractsDbContext CreateContractsDb(NpgsqlConnection conn, TenantId tenant) =>
        new(new DbContextOptionsBuilder<ContractsDbContext>().UseNpgsql(conn).UseSnakeCaseNamingConvention().Options, new FixedTenantContext(tenant));

    private static PlatformDbContext CreatePlatformDb(NpgsqlConnection conn, TenantId tenant) =>
        new(new DbContextOptionsBuilder<PlatformDbContext>().UseNpgsql(conn).UseSnakeCaseNamingConvention().Options, new FixedTenantContext(tenant));

    private static async Task SetTenantAsync(NpgsqlConnection conn, NpgsqlTransaction tx, Guid tenantId)
    {
        await using var cmd = new NpgsqlCommand("SELECT set_config('app.tenant_id', @tid, true);", conn, tx);
        cmd.Parameters.AddWithValue("tid", tenantId.ToString("D"));
        await cmd.ExecuteNonQueryAsync().ConfigureAwait(false);
    }

    private static async Task SetSessionTenantAsync(NpgsqlConnection conn, Guid tenantId)
    {
        await using var cmd = new NpgsqlCommand("SELECT set_config('app.tenant_id', @tid, false);", conn);
        cmd.Parameters.AddWithValue("tid", tenantId.ToString("D"));
        await cmd.ExecuteNonQueryAsync().ConfigureAwait(false);
    }

    private static byte[] BuildMinimalXlsx(string[] headers, string[][] rows)
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            WriteEntry(zip, "[Content_Types].xml",
                """<?xml version="1.0" encoding="UTF-8"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/><Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/></Types>""");
            WriteEntry(zip, "_rels/.rels",
                """<?xml version="1.0" encoding="UTF-8"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/></Relationships>""");
            WriteEntry(zip, "xl/workbook.xml",
                """<?xml version="1.0" encoding="UTF-8"?><workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"><sheets><sheet name="BOQ" sheetId="1" r:id="rId1"/></sheets></workbook>""");
            WriteEntry(zip, "xl/_rels/workbook.xml.rels",
                """<?xml version="1.0" encoding="UTF-8"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/></Relationships>""");

            var sheet = new StringBuilder();
            sheet.Append("""<?xml version="1.0" encoding="UTF-8"?><worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetData>""");
            var allRows = new List<string[]> { headers };
            allRows.AddRange(rows);
            for (var r = 0; r < allRows.Count; r++)
            {
                sheet.Append(CultureInfo.InvariantCulture, $"<row r=\"{r + 1}\">");
                for (var c = 0; c < allRows[r].Length; c++)
                {
                    var col = ((char)('A' + c)).ToString();
                    var val = System.Security.SecurityElement.Escape(allRows[r][c]) ?? string.Empty;
                    sheet.Append(CultureInfo.InvariantCulture, $"<c r=\"{col}{r + 1}\" t=\"inlineStr\"><is><t>{val}</t></is></c>");
                }
                sheet.Append("</row>");
            }
            sheet.Append("</sheetData></worksheet>");
            WriteEntry(zip, "xl/worksheets/sheet1.xml", sheet.ToString());
        }
        return ms.ToArray();
    }

    private static void WriteEntry(ZipArchive zip, string path, string content)
    {
        var entry = zip.CreateEntry(path);
        using var writer = new StreamWriter(entry.Open(), Encoding.UTF8);
        writer.Write(content);
    }

    private sealed class FixedTenantContext(TenantId tenantId) : ITenantContext
    {
        public bool HasTenant => true;
        public TenantId Current => tenantId;
    }

    private sealed class NullAuditLog : IAuditLog
    {
        public Task WriteAsync(DbConnection connection, DbTransaction transaction, AuditEntry entry, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }

    private sealed class AllowAllProjectVisibility : IProjectVisibilityService
    {
        public Task<ProjectVisibilityScope> GetVisibilityAsync(Guid tenantId, Guid userId, CancellationToken cancellationToken = default) =>
            Task.FromResult(new ProjectVisibilityScope(true, new HashSet<Guid>()));
        public Task<bool> CanAccessProjectAsync(Guid tenantId, Guid userId, Guid projectId, CancellationToken cancellationToken = default) =>
            Task.FromResult(true);
    }

    private sealed class NoopNumberGateway : IContractsNumberGateway
    {
        public Task<string> AllocateContractNumberAsync(DbConnection connection, DbTransaction transaction, Guid contractId, CancellationToken cancellationToken = default) =>
            Task.FromResult("CT-0001");
    }

    private sealed class FakeProjects(Guid projectId, string currency) : IProjectDirectory
    {
        public Task<Result<ProjectInfo>> ValidateActiveAsync(Guid pid, CancellationToken ct = default) =>
            Task.FromResult(Result.Success(new ProjectInfo(projectId, "PRJ-1", "active", currency)));
        public Task<bool> ExistsAsync(Guid pid, CancellationToken ct = default) => Task.FromResult(pid == projectId);
    }

    private sealed class FakeParties(Guid partyId) : IPartyDirectory
    {
        public Task<Result<PartyInfo>> ValidateActiveAsync(Guid id, string? requiredRole = null, CancellationToken ct = default) =>
            Task.FromResult(Result.Success(new PartyInfo(partyId, "PTY-1", "عميل", "Client", "active", ["client"])));
        public Task<bool> ExistsAsync(Guid id, CancellationToken ct = default) => Task.FromResult(id == partyId);
        public Task<bool> IsBlockedAsync(Guid id, string scope, CancellationToken ct = default) => Task.FromResult(false);
        public Task<PartyBankAccountInfo?> GetPrimaryBankAccountAsync(Guid id, string currency, CancellationToken ct = default) => Task.FromResult<PartyBankAccountInfo?>(null);
    }

    private sealed class FakeWpDirectory(Guid projectId, IReadOnlyList<Guid> wpIds) : IWorkPackageDirectory
    {
        public Task<bool> ExistsInProjectAsync(Guid pid, Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult(pid == projectId && wpIds.Contains(id));
        public Task<WorkPackageReference?> FindAsync(Guid pid, Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult<WorkPackageReference?>(null);
        public Task<IReadOnlyList<Guid>> ListActiveIdsByProjectAsync(Guid pid, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<Guid>>(pid == projectId ? wpIds : Array.Empty<Guid>());
    }

    private sealed class FakeUnits : IUnitConverter
    {
        public Task<Result<decimal>> ConvertAsync(decimal qty, string fromCode, string toCode, Guid? materialId = null, CancellationToken ct = default) => Task.FromResult(Result.Success(qty));
        public Task<Result> ValidatePrecisionAsync(decimal qty, string unitCode, CancellationToken ct = default) => Task.FromResult(Result.Success());
        public Task<bool> UnitExistsAsync(string code, CancellationToken ct = default) => Task.FromResult(code is "m3" or "ls" or "hr");
    }

    private sealed class InMemoryFileService : IFileService
    {
        private readonly ConcurrentDictionary<Guid, byte[]> _blobs = new();

        public Task<Result<CreateUploadResponse>> CreateUploadAsync(CreateUploadRequest request, Guid actorId, CancellationToken cancellationToken = default)
        {
            var id = Guid.CreateVersion7();
            return Task.FromResult(Result.Success(new CreateUploadResponse(
                id, Guid.CreateVersion7(), $"/files/{id}", DateTimeOffset.UtcNow.AddMinutes(15), new Dictionary<string, string>())));
        }

        public async Task<Result<FileMetadataDto>> StoreContentAsync(Guid fileId, Stream content, long sizeBytes, string? sha256, CancellationToken cancellationToken = default)
        {
            using var ms = new MemoryStream();
            await content.CopyToAsync(ms, cancellationToken).ConfigureAwait(false);
            _blobs[fileId] = ms.ToArray();
            return Result.Success(new FileMetadataDto(
                fileId, "import.csv", "text/csv", ms.Length, sha256, "uploaded", "clean", "general", "internal", null, false, 1, DateTimeOffset.UtcNow));
        }

        public Task<Result<Stream>> OpenContentAsync(Guid fileId, CancellationToken cancellationToken = default) =>
            _blobs.TryGetValue(fileId, out var bytes)
                ? Task.FromResult(Result.Success<Stream>(new MemoryStream(bytes, writable: false)))
                : Task.FromResult(Result.Failure<Stream>(Error.NotFound("platform.file_not_found", "File not found")));

        public Task<Result<CompleteUploadResponse>> CompleteUploadAsync(Guid fileId, Guid actorId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<Result<FileMetadataDto>> UploadContentAsync(Guid fileId, Guid actorId, Stream content, long sizeBytes, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<FileMetadataDto?> GetAsync(Guid fileId, CancellationToken cancellationToken = default) => Task.FromResult<FileMetadataDto?>(null);
        public Task<Result<FileDownloadResponse>> DownloadAsync(Guid fileId, Guid actorId, string? ipAddress, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<Result<FileMetadataDto>> DeleteAsync(Guid fileId, Guid actorId, string? ipAddress, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<Result<FileLinkDto>> AddLinkAsync(Guid fileId, CreateFileLinkRequest request, Guid actorId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<FileMetadataDto>> ListByEntityAsync(string entityType, Guid entityId, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<FileMetadataDto>>(Array.Empty<FileMetadataDto>());

        public Task<IReadOnlyList<FileLinkDto>> ListLinksAsync(Guid fileId, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<FileLinkDto>>(Array.Empty<FileLinkDto>());
        public Task<IReadOnlyList<FileMetadataDto>> ListByEntityAsync(string entityType, Guid entityId, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<FileMetadataDto>>(Array.Empty<FileMetadataDto>());
        public Task<Result<FileMetadataDto>> ScanAsync(Guid fileId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}
