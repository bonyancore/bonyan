using System.Data.Common;
using System.Globalization;
using Construction.Contracts.Contracts;
using Construction.Contracts.Contracts.Dtos;
using Construction.Contracts.Contracts.Events;
using Construction.Closeout.Contracts.Events;
using Construction.Contracts.Core.Domain;
using Construction.Contracts.Infrastructure.Consumers;
using Construction.Contracts.Infrastructure.Persistence;
using Construction.Contracts.Infrastructure.Services;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Persistence;
using Construction.Platform.Contracts;
using Construction.Platform.Contracts.Identity;
using Construction.Platform.Core.Application.Approvals;
using Construction.Platform.Core.Application.Audit;
using Construction.Platform.Infrastructure.Approvals;
using Construction.Platform.Infrastructure.Contracts;
using Construction.Platform.Infrastructure.NumberSeries;
using Construction.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;

namespace Construction.Contracts.Integration.Tests;

public sealed class RetentionWorkflowTests : IAsyncLifetime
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
            .WithDatabase("contracts_retention_test")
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
    public async Task EndToEnd_RetentionHold_CloseoutGate_ReleaseApproval_LedgerTrigger_And_Rls()
    {
        var tenantA = new TenantId(Guid.NewGuid());
        var tenantB = new TenantId(Guid.NewGuid());
        var projectId = Guid.NewGuid();
        var partyId = Guid.NewGuid();
        var requesterId = Guid.NewGuid();
        var approverId = Guid.NewGuid();
        var now = new DateTimeOffset(2026, 12, 17, 12, 0, 0, TimeSpan.Zero);
        var timeProvider = new FixedTimeProvider(now);

        await SeedPlatformTenantAndApprovalPolicyAsync(tenantA, projectId, requesterId, approverId);

        // 1. Seed signed contract with G7 retention rules (50% preliminary_handover, 50% after_dlp)
        //    and a certified payment application with 612,275 held in retention_ledger.
        var contractId = Guid.NewGuid();
        var appId = Guid.NewGuid();
        await using (var db = CreateAppDbContext(tenantA))
        {
            var terms = new CreateContractVersionTermsRequest(
                ContractValue: 20_000_000m,
                StartDate: new DateOnly(2026, 1, 1),
                CompletionDate: new DateOnly(2027, 12, 31),
                DefectsLiabilityMonths: 12,
                PaymentTermsDays: 30,
                ApplicationCycleDay: null,
                AdvancePct: 10m,
                AdvanceRecoveryPct: 10m,
                RetentionPct: 5m,
                RetentionCapPct: null,
                VatTaxCodeId: Guid.NewGuid(),
                VatRatePct: 14m,
                CertificateRoundingScale: 0,
                RetentionReleaseRules:
                [
                    new RetentionReleaseRuleInput("preliminary_handover", 50m, true, null),
                    new RetentionReleaseRuleInput("after_dlp", 50m, true, 12)
                ]);

            var contract = ClientContract.CreateDraft(
                tenantA,
                projectId,
                "CT-G7",
                partyId,
                "G7 Retention Contract",
                ContractType.Measure,
                "EGP",
                terms,
                externalRef: null,
                requesterId,
                now,
                contractId).Value;

            var boq = BoqItem.Create(
                tenantA, contract.Id, null, "1.0", BoqItemKind.Item,
                "خرسانة", "Concrete", "m3", 1000m, 20_000m, Guid.NewGuid(), null, 1, null, requesterId, now).Value;

            var signRes = contract.Sign(
                new DateOnly(2026, 1, 1), 20_000_000m, true, false, null, requesterId, now);
            Assert.True(signRes.IsSuccess);
            Assert.True(contract.Start(requesterId, now).IsSuccess);

            db.Contracts.Add(contract);
            db.BoqItems.Add(boq);

            var held = RetentionLedgerEntry.CreateHeld(
                tenantA, contract.Id, appId, 612_275m, 0m, new DateOnly(2026, 12, 1), requesterId, now).Value;
            db.RetentionLedgerEntries.Add(held);

            await db.SaveChangesAsync();
        }

        // 2. Before handover, requesting release fails with release_gate_not_met
        await using (var db = CreateAppDbContext(tenantA))
        {
            var svc = CreateRetentionService(db, tenantA, approverId, timeProvider);
            var blocked = await svc.RequestReleaseAsync(
                contractId,
                requesterId,
                new RequestRetentionReleaseRequest("preliminary_handover", 306_138m),
                includeAmounts: true);
            Assert.True(blocked.IsFailure);
            Assert.Equal(ContractsErrorCodes.ReleaseGateNotMet, blocked.Error.Code);
        }

        // 3. Consume closeout.handover.completed.v1 (preliminary, 2 critical punch -> still blocked)
        await DispatchConsumerEventAsync(
            tenantA,
            new EventEnvelope<CloseoutHandoverCompletedV1>(
                Guid.NewGuid(),
                CloseoutHandoverCompletedV1.EventTypeName,
                now,
                tenantA.Value,
                projectId,
                requesterId,
                Guid.NewGuid(),
                null,
                new CloseoutHandoverCompletedV1(
                    Guid.NewGuid(),
                    "HP-001",
                    projectId,
                    contractId,
                    "preliminary",
                    new DateOnly(2026, 12, 10),
                    OpenCriticalCount: 2,
                    OpenCount: 4)),
            (store, setter) => new CloseoutHandoverCompletedConsumer(
                store, setter, timeProvider, NullLogger<CloseoutHandoverCompletedConsumer>.Instance));

        await using (var db = CreateAppDbContext(tenantA))
        {
            var svc = CreateRetentionService(db, tenantA, approverId, timeProvider);
            var blockedByPunch = await svc.RequestReleaseAsync(
                contractId,
                requesterId,
                new RequestRetentionReleaseRequest("preliminary_handover", 306_138m),
                includeAmounts: true);
            Assert.True(blockedByPunch.IsFailure);
            Assert.Equal(ContractsErrorCodes.ReleaseGateNotMet, blockedByPunch.Error.Code);
        }

        // 4. Consume closeout.punch_item.closed.v1 (pre_handover -> 0 open critical punch -> gate opens!)
        await DispatchConsumerEventAsync(
            tenantA,
            new EventEnvelope<CloseoutPunchItemClosedV1>(
                Guid.NewGuid(),
                CloseoutPunchItemClosedV1.EventTypeName,
                now.AddMinutes(5),
                tenantA.Value,
                projectId,
                requesterId,
                Guid.NewGuid(),
                null,
                new CloseoutPunchItemClosedV1(
                    Guid.NewGuid(),
                    "PI-002",
                    projectId,
                    Guid.NewGuid(),
                    "critical",
                    true,
                    "pre_handover",
                    "fixed",
                    OpenCount: 0,
                    OpenCriticalCount: 0)),
            (store, setter) => new CloseoutPunchItemClosedConsumer(
                store, setter, timeProvider, NullLogger<CloseoutPunchItemClosedConsumer>.Instance));

        Guid releaseId;
        await using (var db = CreateAppDbContext(tenantA))
        {
            var svc = CreateRetentionService(db, tenantA, approverId, timeProvider);

            var summary = await svc.GetSummaryAsync(contractId, requesterId, includeAmounts: true);
            Assert.True(summary.IsSuccess);
            Assert.Equal(612_275m, summary.Value.TotalHeld);
            Assert.Equal(0m, summary.Value.TotalReleased);
            Assert.Equal(612_275m, summary.Value.CurrentBalance);
            Assert.True(summary.Value.Stages[0].GateMet);
            Assert.Equal(306_138m, summary.Value.Stages[0].ReleasableAmount);

            // Over-balance rejected
            var over = await svc.RequestReleaseAsync(
                contractId,
                requesterId,
                new RequestRetentionReleaseRequest("preliminary_handover", 306_139m),
                includeAmounts: true);
            Assert.True(over.IsFailure);
            Assert.Equal(ContractsErrorCodes.ReleaseExceedsBalance, over.Error.Code);

            // Valid request allocates RRL number + starts approval
            var requested = await svc.RequestReleaseAsync(
                contractId,
                requesterId,
                new RequestRetentionReleaseRequest("preliminary_handover", 306_138m, "Stage 1 release"),
                includeAmounts: true);
            Assert.True(requested.IsSuccess);
            Assert.StartsWith("RRL-", requested.Value.ReleaseNumber, StringComparison.Ordinal);
            Assert.Equal("requested", requested.Value.Status);
            Assert.NotNull(requested.Value.ApprovalInstanceId);
            releaseId = requested.Value.Id;

            // Duplicate active stage blocked
            var duplicate = await svc.RequestReleaseAsync(
                contractId,
                requesterId,
                new RequestRetentionReleaseRequest("preliminary_handover", 100m),
                includeAmounts: true);
            Assert.True(duplicate.IsFailure);
            Assert.Equal(ContractsErrorCodes.ReleaseStageTaken, duplicate.Error.Code);

            // Self-approval blocked
            var selfApprove = await svc.ApproveAsync(
                releaseId,
                requesterId,
                new ApproveRetentionReleaseRequest(),
                includeAmounts: true);
            Assert.True(selfApprove.IsFailure);
        }

        // 5. Approve by different user -> released ledger entry + outbox event
        await using (var db = CreateAppDbContext(tenantA))
        {
            var svc = CreateRetentionService(db, tenantA, approverId, timeProvider);
            var approved = await svc.ApproveAsync(
                releaseId,
                approverId,
                new ApproveRetentionReleaseRequest(Reason: "Verified preliminary handover"),
                includeAmounts: true);
            Assert.True(approved.IsSuccess);
            Assert.Equal("approved", approved.Value.Status);
            Assert.Equal(306_138m, approved.Value.ApprovedAmount);

            var ledger = await db.RetentionLedgerEntries
                .Where(e => e.ContractId == contractId)
                .OrderBy(e => e.CreatedAt)
                .ToListAsync();
            Assert.Equal(2, ledger.Count);
            Assert.Equal(RetentionLedgerEntryType.Released, ledger[1].EntryType);
            Assert.Equal(306_137m, ledger[1].BalanceAfter);

            var outboxMessages = await db.Set<OutboxMessage>()
                .AsNoTracking()
                .Where(o => o.ProjectId == projectId && o.Type == RetentionReleasedV1.EventTypeName)
                .ToListAsync();
            Assert.Contains(outboxMessages, o => o.Payload.Contains(releaseId.ToString(), StringComparison.OrdinalIgnoreCase));
        }

        // 6. Duplicate closeout event delivery & duplicate approval outcome delivery remain idempotent
        var dupHandoverEventId = Guid.NewGuid();
        var dupHandoverEnvelope = new EventEnvelope<CloseoutHandoverCompletedV1>(
            dupHandoverEventId,
            CloseoutHandoverCompletedV1.EventTypeName,
            now.AddMinutes(10),
            tenantA.Value,
            projectId,
            requesterId,
            Guid.NewGuid(),
            null,
            new CloseoutHandoverCompletedV1(
                Guid.NewGuid(),
                "HP-001",
                projectId,
                contractId,
                "preliminary",
                new DateOnly(2026, 12, 10),
                OpenCriticalCount: 0,
                OpenCount: 0));
        await DispatchConsumerEventAsync(
            tenantA,
            dupHandoverEnvelope,
            (store, setter) => new CloseoutHandoverCompletedConsumer(
                store, setter, timeProvider, NullLogger<CloseoutHandoverCompletedConsumer>.Instance));
        await DispatchConsumerEventAsync(
            tenantA,
            dupHandoverEnvelope,
            (store, setter) => new CloseoutHandoverCompletedConsumer(
                store, setter, timeProvider, NullLogger<CloseoutHandoverCompletedConsumer>.Instance));

        var approvalOutcomeEnvelope = new EventEnvelope<ApprovalOutcomeEvent>(
            Guid.NewGuid(),
            "platform.approval.approved.v1",
            now.AddMinutes(11),
            tenantA.Value,
            projectId,
            approverId,
            Guid.NewGuid(),
            null,
            new ApprovalOutcomeEvent(
                Guid.NewGuid(),
                ContractsApprovalRecordTypes.RetentionRelease,
                releaseId,
                "approved",
                306_138m,
                "EGP",
                "Duplicate outcome"));
        await DispatchConsumerEventAsync(
            tenantA,
            approvalOutcomeEnvelope,
            (store, setter) => new ContractsApprovalOutcomeConsumer(
                store, setter, timeProvider, NullLogger<ContractsApprovalOutcomeConsumer>.Instance));
        await DispatchConsumerEventAsync(
            tenantA,
            approvalOutcomeEnvelope,
            (store, setter) => new ContractsApprovalOutcomeConsumer(
                store, setter, timeProvider, NullLogger<ContractsApprovalOutcomeConsumer>.Instance));

        await using (var db = CreateAppDbContext(tenantA))
        {
            var releaseEntryCount = await db.RetentionLedgerEntries
                .CountAsync(e => e.ContractId == contractId && e.EntryType == RetentionLedgerEntryType.Released);
            Assert.Equal(1, releaseEntryCount);
        }

        // 7. Reversal of held and released entries + duplicate reversal prevention
        await using (var db = CreateAppDbContext(tenantA))
        {
            var entries = await db.RetentionLedgerEntries
                .Where(e => e.ContractId == contractId)
                .OrderBy(e => e.CreatedAt)
                .ToListAsync();
            var heldEntry = entries.First(e => e.EntryType == RetentionLedgerEntryType.Held);
            var releasedEntry = entries.First(e => e.EntryType == RetentionLedgerEntryType.Released);

            var revReleased = RetentionLedgerEntry.CreateReversal(
                tenantA, releasedEntry, entries[^1].BalanceAfter, new DateOnly(2026, 12, 18), approverId, now.AddDays(1)).Value;
            var revHeld = RetentionLedgerEntry.CreateReversal(
                tenantA, heldEntry, revReleased.BalanceAfter, new DateOnly(2026, 12, 18), approverId, now.AddDays(1)).Value;
            Assert.Equal(612_275m, revReleased.BalanceAfter);
            Assert.Equal(0m, revHeld.BalanceAfter);

            db.RetentionLedgerEntries.AddRange(revReleased, revHeld);
            await db.SaveChangesAsync();

            var dupRev = RetentionLedgerEntry.CreateReversal(
                tenantA, releasedEntry, 612_275m, new DateOnly(2026, 12, 19), approverId, now.AddDays(2)).Value;
            db.RetentionLedgerEntries.Add(dupRev);
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }

        // 8. Concurrent release requests on final_handover cannot exceed balance or create duplicate active stage
        await DispatchConsumerEventAsync(
            tenantA,
            new EventEnvelope<CloseoutHandoverCompletedV1>(
                Guid.NewGuid(),
                CloseoutHandoverCompletedV1.EventTypeName,
                now.AddDays(2),
                tenantA.Value,
                projectId,
                requesterId,
                Guid.NewGuid(),
                null,
                new CloseoutHandoverCompletedV1(
                    Guid.NewGuid(),
                    "HP-002",
                    projectId,
                    contractId,
                    "final",
                    new DateOnly(2025, 1, 1),
                    OpenCriticalCount: 0,
                    OpenCount: 0)),
            (store, setter) => new CloseoutHandoverCompletedConsumer(
                store, setter, timeProvider, NullLogger<CloseoutHandoverCompletedConsumer>.Instance));

        await using (var db = CreateAppDbContext(tenantA))
        {
            var restoreHeld = RetentionLedgerEntry.CreateHeld(
                tenantA, contractId, Guid.NewGuid(), 100_000m, 0m, new DateOnly(2026, 12, 19), requesterId, now.AddDays(2)).Value;
            db.RetentionLedgerEntries.Add(restoreHeld);
            await db.SaveChangesAsync();
        }

        var t1 = Task.Run(async () =>
        {
            await using var db1 = CreateAppDbContext(tenantA);
            var svc1 = CreateRetentionService(db1, tenantA, approverId, timeProvider);
            return await svc1.RequestReleaseAsync(
                contractId, requesterId, new RequestRetentionReleaseRequest("after_dlp", 50_000m), includeAmounts: true);
        });
        var t2 = Task.Run(async () =>
        {
            await using var db2 = CreateAppDbContext(tenantA);
            var svc2 = CreateRetentionService(db2, tenantA, approverId, timeProvider);
            return await svc2.RequestReleaseAsync(
                contractId, requesterId, new RequestRetentionReleaseRequest("after_dlp", 50_000m), includeAmounts: true);
        });
        var concurrentResults = await Task.WhenAll(t1, t2);
        Assert.Equal(1, concurrentResults.Count(r => r.IsSuccess));
        Assert.Equal(1, concurrentResults.Count(r => r.IsFailure && r.Error.Code == ContractsErrorCodes.ReleaseStageTaken));

        // 9. Append-only immutability trigger on contracts.retention_ledger
        await using (var adminConn = new NpgsqlConnection(_adminConnectionString))
        {
            await adminConn.OpenAsync();
            await using var updateCmd = adminConn.CreateCommand();
            updateCmd.CommandText = "UPDATE contracts.retention_ledger SET amount = 1 WHERE contract_id = @cid;";
            updateCmd.Parameters.AddWithValue("cid", contractId);
            await Assert.ThrowsAsync<PostgresException>(() => updateCmd.ExecuteNonQueryAsync());

            await using var deleteCmd = adminConn.CreateCommand();
            deleteCmd.CommandText = "DELETE FROM contracts.retention_ledger WHERE contract_id = @cid;";
            deleteCmd.Parameters.AddWithValue("cid", contractId);
            await Assert.ThrowsAsync<PostgresException>(() => deleteCmd.ExecuteNonQueryAsync());
        }

        // 10. RLS isolation: Tenant B cannot SELECT, INSERT, UPDATE, or DELETE Tenant A rows across all 4 new tables
        await using (var appConn = new NpgsqlConnection(_appConnectionString))
        {
            await appConn.OpenAsync();
            await using var setTenant = appConn.CreateCommand();
            setTenant.CommandText = "SELECT set_config('app.tenant_id', @tid, false);";
            setTenant.Parameters.AddWithValue("tid", tenantB.Value.ToString());
            await setTenant.ExecuteNonQueryAsync();

            var countQueries = new[]
            {
                "SELECT COUNT(*) FROM contracts.contract_retention_release_rules;",
                "SELECT COUNT(*) FROM contracts.retention_ledger;",
                "SELECT COUNT(*) FROM contracts.retention_releases;",
                "SELECT COUNT(*) FROM contracts.closeout_gate_facts;"
            };
            foreach (var sql in countQueries)
            {
                await using var countCmd = appConn.CreateCommand();
                countCmd.CommandText = sql;
                var count = Convert.ToInt64(await countCmd.ExecuteScalarAsync(), CultureInfo.InvariantCulture);
                Assert.Equal(0L, count);
            }

            await using var crossInsert = appConn.CreateCommand();
            crossInsert.CommandText = """
                INSERT INTO contracts.closeout_gate_facts
                    (id, tenant_id, project_id, handover_type, open_critical_punch_count, open_punch_count, as_of, last_event_id)
                VALUES
                    (gen_random_uuid(), @tidA, @pid, 'preliminary', 0, 0, now(), gen_random_uuid());
                """;
            crossInsert.Parameters.AddWithValue("tidA", tenantA.Value);
            crossInsert.Parameters.AddWithValue("pid", projectId);
            await Assert.ThrowsAsync<PostgresException>(() => crossInsert.ExecuteNonQueryAsync());

            await using var crossUpdate = appConn.CreateCommand();
            crossUpdate.CommandText = "UPDATE contracts.retention_releases SET note = 'hacked' WHERE contract_id = @cid;";
            crossUpdate.Parameters.AddWithValue("cid", contractId);
            Assert.Equal(0, await crossUpdate.ExecuteNonQueryAsync());

            await using var crossDelete = appConn.CreateCommand();
            crossDelete.CommandText = "DELETE FROM contracts.closeout_gate_facts WHERE project_id = @pid;";
            crossDelete.Parameters.AddWithValue("pid", projectId);
            Assert.Equal(0, await crossDelete.ExecuteNonQueryAsync());
        }
    }

    private ContractsDbContext CreateAppDbContext(TenantId tenantId)
    {
        var opts = new DbContextOptionsBuilder<ContractsDbContext>()
            .UseNpgsql(_appConnectionString)
            .UseSnakeCaseNamingConvention()
            .AddInterceptors(
                new TenantSessionInterceptor(new FixedTenantContext(tenantId)),
                new TenantTransactionInterceptor(new FixedTenantContext(tenantId)))
            .Options;

        return new ContractsDbContext(opts, new FixedTenantContext(tenantId));
    }

    private RetentionService CreateRetentionService(ContractsDbContext db, TenantId tenantId, Guid approverId, TimeProvider timeProvider)
    {
        var accessor = new FixedTenantContext(tenantId);
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = _appConnectionString
            })
            .Build();
        var series = new PostgresNumberSeriesStore(config, accessor, new NullAuditLog());
        var allocator = new PostgresNumberAllocator();
        var approvals = new PostgresApprovalService(config, accessor, new FixedApproverDirectory(approverId), timeProvider);

        return new RetentionService(
            db,
            accessor,
            new AllowAllProjectVisibility(),
            new ContractsPlatformGateway(series, allocator, approvals),
            timeProvider,
            new NullRetentionReleaseReceivableQuery());
    }

    private async Task DispatchConsumerEventAsync<TEvent>(
        TenantId tenantId,
        EventEnvelope<TEvent> envelope,
        Func<IProcessedEventStore, ITenantSetter, IdempotentConsumer<TEvent>> factory)
    {
        var store = new PgTestProcessedEventStore(_adminConnectionString);
        var setter = new MutableTenantContext(tenantId);
        var consumer = factory(store, setter);
        await consumer.HandleAsync(envelope, CancellationToken.None);
    }

    private async Task SeedPlatformTenantAndApprovalPolicyAsync(
        TenantId tenantId,
        Guid projectId,
        Guid requesterId,
        Guid approverId)
    {
        await using var conn = new NpgsqlConnection(_adminConnectionString);
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO platform.tenants
                (id, code, name_en, name_ar, country_code, base_currency, default_locale, time_zone, plan_code, status, entitlements_version, permissions_version)
            VALUES
                (@tid, @code, 'G7 Tenant', 'شركة اختبار', 'EG', 'EGP', 'en', 'Africa/Cairo', 'enterprise', 'active', 1, 1)
            ON CONFLICT (id) DO NOTHING;

            INSERT INTO platform.users
                (id, tenant_id, email, full_name_ar, full_name_en, status, password_hash, created_at, updated_at)
            VALUES
                (@req, @tid, @reqEmail, 'مقدم الطلب', 'Requester', 'active', 'hash', now(), now()),
                (@app, @tid, @appEmail, 'المعتمد', 'Approver', 'active', 'hash', now(), now())
            ON CONFLICT (id) DO NOTHING;

            INSERT INTO platform.roles
                (id, tenant_id, code, name_ar, name_en, kind, audience, is_assignable, created_at, updated_at)
            VALUES
                (@roleId, @tid, 'contracts_reviewer', 'مراجع العقود', 'Contracts Reviewer', 'system', 'internal', true, now(), now())
            ON CONFLICT DO NOTHING;

            INSERT INTO platform.user_roles (id, tenant_id, user_id, role_id, assigned_at)
            VALUES (@urId, @tid, @app, @roleId, now())
            ON CONFLICT DO NOTHING;

            INSERT INTO platform.approval_policies
                (id, tenant_id, code, record_type, min_amount, max_amount, currency, project_id, priority, is_active, effective_from, version, created_at)
            VALUES
                (@polId, @tid, 'RRL-DEFAULT', 'contracts.retention_release', 0, NULL, 'EGP', @pid, 1, true, DATE '2026-01-01', 1, now())
            ON CONFLICT DO NOTHING;

            INSERT INTO platform.approval_policy_steps
                (id, tenant_id, policy_id, step_order, approver_source, approver_ids, limit_amount)
            VALUES
                (@stepId, @tid, @polId, 1, 'contracts_reviewer', ARRAY[@app]::uuid[], NULL);
            """;
        cmd.Parameters.AddWithValue("tid", tenantId.Value);
        cmd.Parameters.AddWithValue("code", $"g7-{tenantId.Value:N}"[..16]);
        cmd.Parameters.AddWithValue("req", requesterId);
        cmd.Parameters.AddWithValue("app", approverId);
        cmd.Parameters.AddWithValue("roleId", Guid.NewGuid());
        cmd.Parameters.AddWithValue("urId", Guid.NewGuid());
        cmd.Parameters.AddWithValue("reqEmail", $"req-{requesterId:N}@test.local");
        cmd.Parameters.AddWithValue("appEmail", $"app-{approverId:N}@test.local");
        cmd.Parameters.AddWithValue("polId", Guid.NewGuid());
        cmd.Parameters.AddWithValue("stepId", Guid.NewGuid());
        cmd.Parameters.AddWithValue("pid", projectId);
        await cmd.ExecuteNonQueryAsync();
    }

    private sealed class FixedTenantContext(TenantId tenantId) : ITenantContext
    {
        public TenantId Current => tenantId;
        public bool HasTenant => true;
    }

    private sealed class MutableTenantContext(TenantId tenantId) : ITenantContext, ITenantSetter
    {
        public TenantId Current { get; private set; } = tenantId;
        public bool HasTenant { get; private set; } = true;
        public void SetTenant(TenantId id) { Current = id; HasTenant = true; }
        public IDisposable BeginScope(TenantId id) => new Scope(this, Current, HasTenant, id);

        private sealed class Scope : IDisposable
        {
            private readonly MutableTenantContext _owner;
            private readonly TenantId _prev;
            private readonly bool _prevHas;

            public Scope(MutableTenantContext owner, TenantId prev, bool prevHas, TenantId next)
            {
                _owner = owner;
                _prev = prev;
                _prevHas = prevHas;
                _owner.SetTenant(next);
            }

            public void Dispose()
            {
                if (_prevHas) _owner.SetTenant(_prev);
                else _owner.HasTenant = false;
            }
        }
    }

    private sealed class AllowAllProjectVisibility : IProjectVisibilityService
    {
        public Task<ProjectVisibilityScope> GetVisibilityAsync(Guid tenantId, Guid userId, CancellationToken cancellationToken = default) =>
            Task.FromResult(new ProjectVisibilityScope(true, new HashSet<Guid>()));
        public Task<bool> CanAccessProjectAsync(Guid tenantId, Guid userId, Guid projectId, CancellationToken cancellationToken = default) =>
            Task.FromResult(true);
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private sealed class NullAuditLog : IAuditLog
    {
        public Task WriteAsync(DbConnection connection, DbTransaction transaction, AuditEntry entry, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }

    private sealed class FixedApproverDirectory(Guid approverId) : IApproverDirectory
    {
        public Task<IReadOnlyList<ApproverCandidate>> ResolveAsync(ApprovalResolutionRequest request, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ApproverCandidate>>([new ApproverCandidate(approverId, "contracts_reviewer", true)]);
    }

    private sealed class PgTestProcessedEventStore(string connectionString) : IProcessedEventStore
    {
        private readonly HashSet<(string, Guid)> _seen = [];

        public async Task<IConsumerTransactionContext> BeginTransactionAsync(CancellationToken cancellationToken = default)
        {
            var conn = new NpgsqlConnection(connectionString);
            await conn.OpenAsync(cancellationToken).ConfigureAwait(false);
            var tx = await conn.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
            return new TestConsumerTxContext(conn, tx, _seen);
        }

        private sealed class TestConsumerTxContext(
            NpgsqlConnection conn,
            NpgsqlTransaction tx,
            HashSet<(string, Guid)> seen) : IConsumerTransactionContext
        {
            public DbConnection? DbConnection => conn;
            public DbTransaction? DbTransaction => tx;

            public Task<bool> TryRecordProcessedAsync(string consumer, Guid eventId, CancellationToken cancellationToken = default) =>
                Task.FromResult(seen.Add((consumer, eventId)));

            public Task CommitAsync(CancellationToken cancellationToken = default) => tx.CommitAsync(cancellationToken);
            public Task RollbackAsync(CancellationToken cancellationToken = default) => tx.RollbackAsync(cancellationToken);
            public void Dispose() { tx.Dispose(); conn.Dispose(); }
            public async ValueTask DisposeAsync() { await tx.DisposeAsync(); await conn.DisposeAsync(); }
        }
    }
}
