using System.Data.Common;
using Construction.Contracts.Contracts;
using Construction.Contracts.Contracts.Dtos;
using Construction.Contracts.Contracts.Events;
using Construction.Contracts.Core.Domain;
using Construction.Contracts.Infrastructure.Consumers;
using Construction.Contracts.Infrastructure.Persistence;
using Construction.Contracts.Infrastructure.Services;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Persistence;
using Construction.Planning.Contracts.Events;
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

public sealed class PaymentApplicationWorkflowTests : IAsyncLifetime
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
            .WithDatabase("contracts_pa_test")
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
    public async Task EndToEnd_ProgressIngestion_Measurement_Approval_Submit_Revise_Certify_And_Rls()
    {
        var tenantA = new TenantId(Guid.NewGuid());
        var tenantB = new TenantId(Guid.NewGuid());
        var projectId = Guid.NewGuid();
        var wpId = Guid.NewGuid();
        var preparerId = Guid.NewGuid();
        var approverId = Guid.NewGuid();
        var partyId = Guid.NewGuid();
        var now = new DateTimeOffset(2026, 12, 17, 12, 0, 0, TimeSpan.Zero);

        // Seed Tenant & Users in platform for FK/approval policy matching
        await SeedPlatformTenantAndApprovalPolicyAsync(tenantA, projectId, preparerId, approverId);

        // 1. Ingest planning.progress.verified.v1 via ProgressFeedHandler (and verify idempotency)
        var progressRecordId = Guid.NewGuid();
        var progressEnvelope = new EventEnvelope<ProgressVerifiedV1>(
            EventId: Guid.NewGuid(),
            Type: ProgressVerifiedV1.EventTypeName,
            OccurredAt: now,
            TenantId: tenantA.Value,
            ProjectId: projectId,
            ActorId: preparerId,
            CorrelationId: Guid.NewGuid(),
            CausationId: null,
            Payload: new ProgressVerifiedV1(
                ProgressRecordId: progressRecordId,
                Version: 1,
                WorkPackageId: wpId,
                ActivityId: Guid.NewGuid(),
                ZoneId: null,
                EntryDate: new DateOnly(2026, 12, 10),
                VerifiedQty: 40m,
                VerifiedCumulativeQty: 40m,
                UnitCode: "m3",
                ActivityPctVerified: 40m,
                WpPctVerified: 40m,
                ProjectPctVerified: 40m,
                WeightBasis: "qty",
                AsOfDate: new DateOnly(2026, 12, 10),
                VerifiedBy: preparerId,
                SelfVerified: false,
                AutoVerified: false,
                SupersedesProgressRecordId: null));

        var consumer = new ProgressFeedHandler(
            new PgTestProcessedEventStore(_appConnectionString),
            new NoOpTenantSetter(),
            NullLogger<ProgressFeedHandler>.Instance);

        await consumer.HandleAsync(progressEnvelope, CancellationToken.None);
        await consumer.HandleAsync(progressEnvelope, CancellationToken.None); // idempotent replay

        // 2. Create & sign Contract + BOQ item
        await using var dbA = CreateContractsDb(tenantA);
        var contract = ClientContract.CreateDraft(
            tenantA, projectId, "CT-2026-0099", partyId, "Main Contract",
            ContractType.Measure, "EGP",
            new CreateContractVersionTermsRequest(
                ContractValue: 100_000m,
                StartDate: new DateOnly(2026, 12, 1),
                CompletionDate: new DateOnly(2027, 12, 31),
                DefectsLiabilityMonths: 12,
                PaymentTermsDays: 30,
                AdvancePct: 10m,
                AdvanceRecoveryPct: 10m,
                RetentionPct: 10m,
                RetentionCapPct: 5m,
                VatRatePct: 14m),
            null, preparerId, now).Value;

        var boq = BoqItem.Create(
            tenantA, contract.Id, null, "1.1", BoqItemKind.Item,
            "خرسانة", "Concrete", "m3", 100m, 1_000m, wpId, null, 1, null, preparerId, now).Value;

        Assert.True(contract.Sign(new DateOnly(2026, 12, 1), 100_000m, true, false, null, preparerId, now).IsSuccess);
        dbA.Contracts.Add(contract);
        dbA.BoqItems.Add(boq);
        await dbA.SaveChangesAsync();

        var gateway = CreatePlatformGateway(tenantA, approverId);
        var visibility = new AllowAllProjectVisibility();
        var msService = new MeasurementService(dbA, new FixedTenantContext(tenantA), visibility, gateway, TimeProvider.System);
        var paService = new PaymentApplicationService(dbA, new FixedTenantContext(tenantA), visibility, gateway, TimeProvider.System);

        // 3. Create & verify Measurement Sheet (period 1) - verifies SuggestedQty == 40 from ExecutedQuantityFacts
        var sheetRes = await msService.CreateAsync(contract.Id, preparerId, new CreateMeasurementSheetRequest(new DateOnly(2026, 12, 31)));
        Assert.True(sheetRes.IsSuccess);
        var sheet = sheetRes.Value;
        Assert.StartsWith("MS-", sheet.SheetNumber);
        Assert.Single(sheet.Lines!);
        Assert.Equal(40m, sheet.Lines![0].SuggestedQty);
        Assert.Equal(40m, sheet.Lines[0].CurrentQty);
        Assert.NotEmpty(sheet.Lines[0].SourceFactIds!);

        var verifyRes = await msService.VerifyAsync(sheet.Id, preparerId, new VerifyMeasurementSheetRequest());
        Assert.True(verifyRes.IsSuccess);
        Assert.Equal("verified", verifyRes.Value.Status);

        // 4. Create draft Payment Application, cancel it, and verify replacement for same period succeeds (filtered unique index)
        var paFirstRes = await paService.CreateAsync(
            contract.Id, preparerId,
            new CreatePaymentApplicationRequest(sheet.Id),
            canSkipSequence: false, includeAmounts: true);
        Assert.True(paFirstRes.IsSuccess);
        Assert.True((await paService.CancelAsync(paFirstRes.Value.Id, preparerId, new CancelPaymentApplicationRequest("Test cancel"), true)).IsSuccess);

        var paRes = await paService.CreateAsync(
            contract.Id, preparerId,
            new CreatePaymentApplicationRequest(sheet.Id),
            canSkipSequence: false, includeAmounts: true);
        Assert.True(paRes.IsSuccess);
        var app = paRes.Value;
        Assert.StartsWith("PA-", app.ApplicationNumber);
        Assert.Equal(40_000m, app.GrossAmount);
        Assert.Equal(4_000m, app.AdvanceRecoveryAmount);
        Assert.Equal(4_000m, app.RetentionAmount);
        Assert.Equal(32_000m, app.NetAmount);
        Assert.Equal(4_480m, app.VatAmount);
        Assert.Equal(36_480m, app.PayableAmount);

        // 5. Request review -> PLT-208 approval instance created
        var reqReviewRes = await paService.RequestReviewAsync(app.Id, preparerId, new RequestReviewRequest("Ready"), true);
        Assert.True(reqReviewRes.IsSuccess);
        Assert.Equal("pending_review", reqReviewRes.Value.Status);
        Assert.NotNull(reqReviewRes.Value.ApprovalInstanceId);

        // 6. Self-approval rejected
        var selfApproveRes = await paService.ApproveReviewAsync(app.Id, preparerId, new ReviewDecisionRequest("Self"), true);
        Assert.True(selfApproveRes.IsFailure);
        Assert.Equal(ContractsErrorCodes.SelfApprovalNotAllowed, selfApproveRes.Error.Code);

        // 7. Approver approves -> reviewed
        var approveRes = await paService.ApproveReviewAsync(app.Id, approverId, new ReviewDecisionRequest("LGTM"), true);
        Assert.True(approveRes.IsSuccess);
        Assert.Equal("reviewed", approveRes.Value.Status);

        // 8. Submit -> submitted + outbox event
        var submitRes = await paService.SubmitAsync(app.Id, preparerId, new SubmitPaymentApplicationRequest("portal", new DateOnly(2027, 1, 20)), true);
        Assert.True(submitRes.IsSuccess);
        Assert.Equal("submitted", submitRes.Value.Status);

        // 9. Return -> unlocks sheet; Revise -> Revision 1 -> Approve -> Submit -> Certify
        var returnRes = await paService.ReturnAsync(app.Id, approverId, new ReturnPaymentApplicationRequest("Minor adjustment"), true);
        Assert.True(returnRes.IsSuccess);
        Assert.Equal("returned", returnRes.Value.Status);

        var revRes = await paService.ReviseAsync(app.Id, preparerId, new RevisePaymentApplicationRequest("Rev 1"), true);
        Assert.True(revRes.IsSuccess);
        Assert.Equal(1, revRes.Value.RevisionNo);

        Assert.True((await paService.RequestReviewAsync(revRes.Value.Id, preparerId, null, true)).IsSuccess);
        Assert.True((await paService.ApproveReviewAsync(revRes.Value.Id, approverId, null, true)).IsSuccess);
        Assert.True((await paService.SubmitAsync(revRes.Value.Id, preparerId, new SubmitPaymentApplicationRequest("portal"), true)).IsSuccess);

        var certRes = await paService.RecordCertificationAsync(
            revRes.Value.Id, approverId,
            new RecordCertificationRequest(
                CertifiedDate: new DateOnly(2027, 1, 5),
                ReceivedDate: new DateOnly(2027, 1, 6),
                CertifiedWorkTotal: 38_000m,
                CertifiedVariationTotal: 0m,
                CertifiedGross: 38_000m,
                CertifiedAdvanceRecovery: 4_000m,
                CertifiedRetention: 4_000m,
                CertifiedDeductions: 0m,
                CertifiedNet: 30_000m,
                CertifiedVat: 4_200m,
                CertifiedPayable: 34_200m,
                Differences:
                [
                    new CertificateDifferenceInput(
                        "line", revRes.Value.Lines![0].Id, 40_000m, 38_000m, "quantity_not_accepted", "2m3 disputed", "disputed")
                ]),
            includeAmounts: true);
        Assert.True(certRes.IsSuccess);
        Assert.StartsWith("CRT-", certRes.Value.CertificateNumber);
        Assert.Equal(2_000m, certRes.Value.DifferenceGross);

        // Verify outbox contains both submitted and certified events
        await using (var conn = new NpgsqlConnection(_adminConnectionString))
        {
            await conn.OpenAsync();
            await using var outboxCmd = new NpgsqlCommand(
                "SELECT type FROM platform.outbox WHERE tenant_id = @tid;", conn);
            outboxCmd.Parameters.AddWithValue("tid", tenantA.Value);
            var types = new List<string>();
            await using var reader = await outboxCmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                types.Add(reader.GetString(0));
            }
            Assert.Contains(PaymentApplicationSubmittedV1.EventTypeName, types);
            Assert.Contains(PaymentApplicationCertifiedV1.EventTypeName, types);
        }

        // 10. Verify RLS on all 8 new tables under Tenant B (0 rows visible) and unset tenant_id (0 rows visible)
        var rlsTables = new[]
        {
            "executed_quantity_facts",
            "measurement_sheets",
            "measurement_lines",
            "payment_applications",
            "payment_application_lines",
            "payment_application_deductions",
            "certificates",
            "certificate_differences"
        };

        await using (var conn = new NpgsqlConnection(_appConnectionString))
        {
            await conn.OpenAsync();
            await using (var setB = new NpgsqlCommand("SELECT set_config('app.tenant_id', @tid, false);", conn))
            {
                setB.Parameters.AddWithValue("tid", tenantB.Value.ToString());
                await setB.ExecuteNonQueryAsync();
            }

            foreach (var table in rlsTables)
            {
                await using var q = new NpgsqlCommand($"SELECT COUNT(*) FROM contracts.{table};", conn);
                var count = (long)(await q.ExecuteScalarAsync())!;
                Assert.Equal(0L, count);
            }

            await using (var reset = new NpgsqlCommand("RESET app.tenant_id;", conn))
            {
                await reset.ExecuteNonQueryAsync();
            }

            foreach (var table in rlsTables)
            {
                await using var q = new NpgsqlCommand($"SELECT COUNT(*) FROM contracts.{table};", conn);
                var count = (long)(await q.ExecuteScalarAsync())!;
                Assert.Equal(0L, count);
            }
        }
    }

    private ContractsDbContext CreateContractsDb(TenantId tenant)
    {
        var accessor = new FixedTenantContext(tenant);
        var opts = new DbContextOptionsBuilder<ContractsDbContext>()
            .UseNpgsql(_appConnectionString, n => n.MigrationsHistoryTable("__ef_migrations_history", ContractsDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .AddInterceptors(
                new TenantSessionInterceptor(accessor),
                new TenantTransactionInterceptor(accessor))
            .Options;
        return new ContractsDbContext(opts, accessor);
    }

    private ContractsPlatformGateway CreatePlatformGateway(TenantId tenant, Guid approverId)
    {
        var accessor = new FixedTenantContext(tenant);
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = _appConnectionString
            })
            .Build();
        var numberStore = new PostgresNumberSeriesStore(config, accessor, new NullAuditLog());
        var approvalService = new PostgresApprovalService(config, accessor, new FixedApproverDirectory(approverId));
        return new ContractsPlatformGateway(numberStore, new PostgresNumberAllocator(), approvalService);
    }

    private async Task SeedPlatformTenantAndApprovalPolicyAsync(
        TenantId tenant, Guid projectId, Guid preparerId, Guid approverId)
    {
        await using var conn = new NpgsqlConnection(_adminConnectionString);
        await conn.OpenAsync();
        var policyId = Guid.NewGuid();
        var stepId = Guid.NewGuid();
        await using var cmd = new NpgsqlCommand("""
            INSERT INTO platform.tenants
                (id, code, name_en, name_ar, country_code, base_currency, default_locale, time_zone, plan_code, status, entitlements_version, permissions_version)
            VALUES
                (@tid, @code, 'Test Tenant', 'شركة اختبار', 'EG', 'EGP', 'en', 'Africa/Cairo', 'enterprise', 'active', 1, 1);

            INSERT INTO platform.users
                (id, tenant_id, email, full_name_ar, full_name_en, status, password_hash, created_at, updated_at)
            VALUES
                (@u1, @tid, 'prep@test.local', 'معد', 'Preparer', 'active', 'hash', now(), now()),
                (@u2, @tid, 'appv@test.local', 'معتمد', 'Approver', 'active', 'hash', now(), now());

            INSERT INTO platform.roles
                (id, tenant_id, code, name_ar, name_en, kind, audience, is_assignable, created_at, updated_at)
            VALUES
                (@roleId, @tid, 'contracts_reviewer', 'مراجع العقود', 'Contracts Reviewer', 'system', 'internal', true, now(), now());

            INSERT INTO platform.user_roles (id, tenant_id, user_id, role_id, assigned_at)
            VALUES (@urId, @tid, @u2, @roleId, now());

            INSERT INTO platform.approval_policies
                (id, tenant_id, code, record_type, min_amount, max_amount, currency, project_id, priority, is_active, effective_from, version, created_at)
            VALUES
                (@polId, @tid, 'PA_REVIEW', 'contracts.payment_application', 0, NULL, 'EGP', @pid, 1, true, DATE '2026-01-01', 1, now());

            INSERT INTO platform.approval_policy_steps
                (id, tenant_id, policy_id, step_order, approver_source, approver_ids, limit_amount)
            VALUES
                (@stepId, @tid, @polId, 1, 'contracts_reviewer', ARRAY[@u2]::uuid[], NULL);
            """, conn);

        cmd.Parameters.AddWithValue("tid", tenant.Value);
        cmd.Parameters.AddWithValue("code", $"tnt-{tenant.Value:N}"[..16]);
        cmd.Parameters.AddWithValue("u1", preparerId);
        cmd.Parameters.AddWithValue("u2", approverId);
        cmd.Parameters.AddWithValue("roleId", Guid.NewGuid());
        cmd.Parameters.AddWithValue("urId", Guid.NewGuid());
        cmd.Parameters.AddWithValue("pid", projectId);
        cmd.Parameters.AddWithValue("polId", policyId);
        cmd.Parameters.AddWithValue("stepId", stepId);
        await cmd.ExecuteNonQueryAsync();
    }

    private sealed class FixedTenantContext(TenantId tenant) : ITenantContext
    {
        public TenantId Current => tenant;
        public bool HasTenant => true;
    }

    private sealed class NoOpTenantSetter : ITenantSetter
    {
        public void SetTenant(TenantId tenantId) { }
        public IDisposable BeginScope(TenantId tenantId) => new NoOpScope();
        private sealed class NoOpScope : IDisposable { public void Dispose() { } }
    }

    private sealed class NullAuditLog : IAuditLog
    {
        public Task WriteAsync(DbConnection connection, DbTransaction transaction, AuditEntry entry, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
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

    private sealed class AllowAllProjectVisibility : IProjectVisibilityService
    {
        public Task<ProjectVisibilityScope> GetVisibilityAsync(Guid tenantId, Guid userId, CancellationToken cancellationToken = default) =>
            Task.FromResult(new ProjectVisibilityScope(true, new HashSet<Guid>()));
        public Task<bool> CanAccessProjectAsync(Guid tenantId, Guid userId, Guid projectId, CancellationToken cancellationToken = default) =>
            Task.FromResult(true);
    }

    private sealed class FixedApproverDirectory(Guid approverId) : IApproverDirectory
    {
        public Task<IReadOnlyList<ApproverCandidate>> ResolveAsync(ApprovalResolutionRequest request, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ApproverCandidate>>([new ApproverCandidate(approverId, "contracts_reviewer", true)]);
    }
}
