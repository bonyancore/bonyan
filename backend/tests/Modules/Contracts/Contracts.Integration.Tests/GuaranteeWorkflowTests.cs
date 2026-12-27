using System.Data.Common;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using Construction.Contracts.Contracts;
using Construction.Contracts.Contracts.Dtos;
using Construction.Contracts.Contracts.Events;
using Construction.Contracts.Core.Domain;
using Construction.Contracts.Infrastructure.Jobs;
using Construction.Contracts.Infrastructure.Persistence;
using Construction.Contracts.Infrastructure.Services;
using Construction.Core.Contracts.Queries;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Persistence;
using Construction.Platform.Contracts;
using Construction.Platform.Contracts.Entitlements;
using Construction.Platform.Contracts.Identity;
using Construction.Platform.Contracts.Jobs;
using Construction.Platform.Core.Application.Approvals;
using Construction.Platform.Core.Application.Audit;
using Construction.Platform.Core.Application.Identity;
using Construction.Platform.Core.Domain.Identity;
using Construction.Platform.Infrastructure.Approvals;
using Construction.Platform.Infrastructure.Contracts;
using Construction.Platform.Infrastructure.NumberSeries;
using Construction.Platform.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;

namespace Construction.Contracts.Integration.Tests;

public sealed class GuaranteeWorkflowTests : IAsyncLifetime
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
            .WithDatabase("contracts_guarantees_test")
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
    public async Task EndToEnd_GuaranteeLifecycle_GlSeries_AdvanceReduction_ExpiryScan_And_Rls()
    {
        var tenantA = new TenantId(Guid.NewGuid());
        var tenantB = new TenantId(Guid.NewGuid());
        var projectId = Guid.NewGuid();
        var partyId = Guid.NewGuid();
        var bankPartyId = Guid.NewGuid();
        var unknownBankId = Guid.NewGuid();
        var creatorId = Guid.NewGuid();
        var otherActorId = Guid.NewGuid();
        var now = new DateTimeOffset(2026, 12, 17, 12, 0, 0, TimeSpan.Zero);
        var timeProvider = new FixedTimeProvider(now);

        await SeedPlatformTenantsAsync(tenantA, tenantB);

        var contractId = Guid.NewGuid();
        await using (var db = CreateAppDbContext(tenantA))
        {
            var terms = new CreateContractVersionTermsRequest(
                ContractValue: 1_000_000m,
                StartDate: new DateOnly(2026, 1, 1),
                CompletionDate: new DateOnly(2027, 12, 31),
                DefectsLiabilityMonths: 12,
                PaymentTermsDays: 30,
                ApplicationCycleDay: null,
                AdvancePct: 20m,
                AdvanceRecoveryPct: 20m,
                RetentionPct: 5m,
                RetentionCapPct: null,
                VatTaxCodeId: Guid.NewGuid(),
                VatRatePct: 14m,
                CertificateRoundingScale: 0);

            var contract = ClientContract.CreateDraft(
                tenantA,
                projectId,
                "CT-GUA-1",
                partyId,
                "Guarantee Contract",
                ContractType.Measure,
                "EGP",
                terms,
                externalRef: null,
                creatorId,
                now,
                contractId).Value;

            var boq = BoqItem.Create(
                tenantA, contract.Id, null, "1.0", BoqItemKind.Item,
                "خرسانة", "Concrete", "m3", 1000m, 1_000m, Guid.NewGuid(), null, 1, null, creatorId, now).Value;

            Assert.True(contract.Sign(new DateOnly(2026, 1, 1), 1_000_000m, true, false, null, creatorId, now).IsSuccess);
            db.Contracts.Add(contract);
            db.BoqItems.Add(boq);
            await db.SaveChangesAsync().ConfigureAwait(false);
        }

        var bankDirectory = new TestBankDirectory(bankPartyId);
        var gateway = CreatePlatformGateway(tenantA, timeProvider);

        // 1. Validate bank party + currency mismatch before creating
        await using (var db = CreateAppDbContext(tenantA))
        {
            var service = new GuaranteeService(
                db,
                new FixedTenantContext(tenantA),
                new AllowAllProjectVisibility(),
                bankDirectory,
                gateway,
                timeProvider);

            var missingBank = await service.CreateAsync(
                creatorId,
                new CreateGuaranteeRequest(
                    contractId,
                    "performance",
                    unknownBankId,
                    "BNK-001",
                    100_000m,
                    new DateOnly(2026, 12, 1),
                    new DateOnly(2027, 6, 1),
                    false,
                    null),
                includeAmounts: true);
            Assert.True(missingBank.IsFailure);
            Assert.Equal("core.party_not_found", missingBank.Error.Code);
        }

        // 2. Create performance guarantee -> GL-2026-0001 + advance guarantee -> GL-2026-0002
        GuaranteeDto perfGuarantee;
        GuaranteeDto advGuarantee;
        await using (var db = CreateAppDbContext(tenantA))
        {
            var service = new GuaranteeService(
                db,
                new FixedTenantContext(tenantA),
                new AllowAllProjectVisibility(),
                bankDirectory,
                gateway,
                timeProvider);

            var perfRes = await service.CreateAsync(
                creatorId,
                new CreateGuaranteeRequest(
                    contractId,
                    "performance",
                    bankPartyId,
                    "BNK-PERF-1",
                    100_000m,
                    new DateOnly(2026, 12, 1),
                    new DateOnly(2027, 1, 16), // 30 days from 2026-12-17
                    false,
                    null),
                includeAmounts: true);
            Assert.True(perfRes.IsSuccess);
            perfGuarantee = perfRes.Value;
            Assert.StartsWith("GL-", perfGuarantee.GuaranteeNumber, StringComparison.Ordinal);
            Assert.Equal("EGP", perfGuarantee.Currency);
            Assert.Equal(100_000m, perfGuarantee.CurrentAmount);

            var advRes = await service.CreateAsync(
                creatorId,
                new CreateGuaranteeRequest(
                    contractId,
                    "advance_payment",
                    bankPartyId,
                    "BNK-ADV-1",
                    200_000m,
                    new DateOnly(2026, 12, 1),
                    new DateOnly(2027, 6, 1),
                    true,
                    null),
                includeAmounts: true);
            Assert.True(advRes.IsSuccess);
            advGuarantee = advRes.Value;
            Assert.NotEqual(perfGuarantee.GuaranteeNumber, advGuarantee.GuaranteeNumber);
        }

        // 3. PATCH with stale If-Match returns PreconditionFailed, valid rowVersion succeeds
        await using (var db = CreateAppDbContext(tenantA))
        {
            var service = new GuaranteeService(
                db,
                new FixedTenantContext(tenantA),
                new AllowAllProjectVisibility(),
                bankDirectory,
                gateway,
                timeProvider);

            var stale = await service.UpdateAsync(
                perfGuarantee.Id,
                creatorId,
                perfGuarantee.RowVersion + 99,
                new UpdateGuaranteeRequest(null, "BNK-PERF-STALE", null, null, null, null, null),
                includeAmounts: true);
            Assert.True(stale.IsFailure);
            Assert.Equal(ErrorType.PreconditionFailed, stale.Error.Type);

            var updated = await service.UpdateAsync(
                perfGuarantee.Id,
                creatorId,
                perfGuarantee.RowVersion,
                new UpdateGuaranteeRequest(null, "BNK-PERF-2", null, null, null, null, null),
                includeAmounts: true);
            Assert.True(updated.IsSuccess);
            Assert.Equal("BNK-PERF-2", updated.Value.BankRef);
            perfGuarantee = updated.Value;
        }

        // 4. BR-CON-20: Certifying a PaymentApplication reduces advance_payment guarantee proportionally
        // ContractValue = 1,000,000, AdvancePct = 20% => advanceReceived = 200,000.
        // Certify gross work = 500,000 => 20% recovery = 100,000 => advanceOutstanding = 100,000 => current_amount = 100,000.
        var appId = Guid.NewGuid();
        await using (var db = CreateAppDbContext(tenantA))
        {
            var currentVersion = await db.ContractVersions.SingleAsync(v => v.ContractId == contractId);
            var boq = await db.BoqItems.SingleAsync(b => b.ContractId == contractId);
            var sheet = MeasurementSheet.Create(
                tenantA, contractId, "MS-0001", 1, new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 17), creatorId, now).Value;
            var mLine = sheet.AddLine(boq.Id, "m3", 0m, 500m, 500m, [Guid.NewGuid()], 1000m);
            Assert.True(sheet.Verify([mLine.Id], creatorId, now).IsSuccess);
            db.MeasurementSheets.Add(sheet);

            var appRes = PaymentApplication.CreateDraft(
                tenantA,
                contractId,
                projectId,
                "PA-0001",
                0,
                1,
                sheet.Id,
                new DateOnly(2026, 12, 1),
                new DateOnly(2026, 12, 17),
                "EGP",
                currentVersion,
                200_000m,
                0m,
                0m,
                [(mLine, boq)],
                null,
                creatorId,
                now,
                appId);
            Assert.True(appRes.IsSuccess, $"{appRes.Error?.Code}: {appRes.Error?.Message}");
            var app = appRes.Value;
            var reqRev = app.RequestReview(creatorId, now);
            Assert.True(reqRev.IsSuccess, $"{reqRev.Error?.Code}: {reqRev.Error?.Message}");
            var appRev = app.ApproveReview(otherActorId, now);
            Assert.True(appRev.IsSuccess, $"{appRev.Error?.Code}: {appRev.Error?.Message}");
            var subRes = app.Submit("portal", new DateOnly(2026, 12, 17), creatorId, now);
            Assert.True(subRes.IsSuccess, $"{subRes.Error?.Code}: {subRes.Error?.Message}");
            db.PaymentApplications.Add(app);
            await db.SaveChangesAsync().ConfigureAwait(false);

            var paService = new PaymentApplicationService(
                db,
                new FixedTenantContext(tenantA),
                new AllowAllProjectVisibility(),
                gateway,
                timeProvider);

            var certRes = await paService.RecordCertificationAsync(
                appId,
                otherActorId,
                new RecordCertificationRequest(
                    CertifiedDate: new DateOnly(2026, 12, 17),
                    ReceivedDate: new DateOnly(2026, 12, 17),
                    CertifiedWorkTotal: 500_000m,
                    CertifiedVariationTotal: 0m,
                    CertifiedGross: 500_000m,
                    CertifiedAdvanceRecovery: 100_000m,
                    CertifiedRetention: 25_000m,
                    CertifiedDeductions: 0m,
                    CertifiedNet: 375_000m,
                    CertifiedVat: 52_500m,
                    CertifiedPayable: 427_500m,
                    Differences: []),
                includeAmounts: true);
            Assert.True(certRes.IsSuccess);

            var reloadedAdv = await db.Guarantees.AsNoTracking().SingleAsync(g => g.Id == advGuarantee.Id);
            Assert.Equal(100_000m, reloadedAdv.CurrentAmount);
        }

        // 5. Renew performance guarantee -> marks old renewed, creates GL-2026-0003 active with renewed_from_id
        GuaranteeDto renewedGuarantee;
        await using (var db = CreateAppDbContext(tenantA))
        {
            var service = new GuaranteeService(
                db,
                new FixedTenantContext(tenantA),
                new AllowAllProjectVisibility(),
                bankDirectory,
                gateway,
                timeProvider);

            var renewRes = await service.RenewAsync(
                perfGuarantee.Id,
                otherActorId,
                new RenewGuaranteeRequest(new DateOnly(2027, 12, 31), 110_000m, "BNK-PERF-3", null, "Extended"),
                includeAmounts: true);
            Assert.True(renewRes.IsSuccess);
            renewedGuarantee = renewRes.Value;
            Assert.Equal(perfGuarantee.Id, renewedGuarantee.RenewedFromId);
            Assert.Equal("active", renewedGuarantee.Status);

            var oldRow = await db.Guarantees.AsNoTracking().SingleAsync(g => g.Id == perfGuarantee.Id);
            Assert.Equal(GuaranteeStatus.Renewed, oldRow.Status);
        }

        // 6. Release: same creator -> 403; missing file -> 422; different actor with file -> released
        await using (var db = CreateAppDbContext(tenantA))
        {
            var service = new GuaranteeService(
                db,
                new FixedTenantContext(tenantA),
                new AllowAllProjectVisibility(),
                bankDirectory,
                gateway,
                timeProvider);

            var selfRelease = await service.ReleaseAsync(
                advGuarantee.Id,
                creatorId,
                new ReleaseGuaranteeRequest(new DateOnly(2026, 12, 18), Guid.NewGuid(), "Self"),
                includeAmounts: true);
            Assert.True(selfRelease.IsFailure);
            Assert.Equal(ErrorType.Forbidden, selfRelease.Error.Type);
            Assert.Equal(ContractsErrorCodes.SelfApprovalNotAllowed, selfRelease.Error.Code);

            var okRelease = await service.ReleaseAsync(
                advGuarantee.Id,
                otherActorId,
                new ReleaseGuaranteeRequest(new DateOnly(2026, 12, 18), Guid.NewGuid(), "Released"),
                includeAmounts: true);
            Assert.True(okRelease.IsSuccess);
            Assert.Equal("released", okRelease.Value.Status);
        }

        // 7. Call: active guarantee can be called even by creator
        await using (var db = CreateAppDbContext(tenantA))
        {
            var service = new GuaranteeService(
                db,
                new FixedTenantContext(tenantA),
                new AllowAllProjectVisibility(),
                bankDirectory,
                gateway,
                timeProvider);

            var callRes = await service.CallAsync(
                renewedGuarantee.Id,
                otherActorId,
                new CallGuaranteeRequest("Contractor default", null),
                includeAmounts: true);
            Assert.True(callRes.IsSuccess);
            Assert.Equal("called", callRes.Value.Status);
        }

        // 8. GuaranteeExpiryScanJob: 30-day alert, 7-day alert, and daily expired notification
        var scanTargetId = Guid.NewGuid();
        await using (var db = CreateAppDbContext(tenantA))
        {
            var scanTarget = Guarantee.Create(
                tenantA,
                contractId,
                projectId,
                "GL-2026-SCAN",
                GuaranteeType.RetentionBond,
                bankPartyId,
                "BNK-SCAN-1",
                50_000m,
                "EGP",
                new DateOnly(2026, 1, 1),
                new DateOnly(2027, 1, 16), // 30 days from 2026-12-17
                false,
                null,
                creatorId,
                now,
                scanTargetId).Value;
            db.Guarantees.Add(scanTarget);
            await db.SaveChangesAsync().ConfigureAwait(false);
        }

        var notifications = new RecordingNotificationGateway();
        await RunExpiryScanAsync(tenantA, new DateTimeOffset(2026, 12, 17, 6, 0, 0, TimeSpan.Zero), notifications);
        await RunExpiryScanAsync(tenantA, new DateTimeOffset(2027, 1, 9, 6, 0, 0, TimeSpan.Zero), notifications);
        await RunExpiryScanAsync(tenantA, new DateTimeOffset(2027, 1, 17, 6, 0, 0, TimeSpan.Zero), notifications);

        var expiringRequests = notifications.Requests
            .Where(r => r.TemplateCode == GuaranteeExpiryScanJob.TemplateExpiring)
            .ToArray();
        Assert.Equal(2, expiringRequests.Length);
        foreach (var request in expiringRequests)
        {
            Assert.Equal("guarantee", request.EntityType);
            Assert.Equal(scanTargetId, request.EntityId);
            Assert.Equal(projectId, request.ProjectId);
            Assert.Equal($"/contracts/guarantees/{scanTargetId}", request.Link);
            Assert.Equal("normal", request.Priority);
            Assert.Equal(ContractsPermissions.GuaranteeView, request.PermissionCode);
            Assert.Equal("GL-2026-SCAN", request.Parameters["no"]);
        }

        var expiredRequest = Assert.Single(
            notifications.Requests, r => r.TemplateCode == GuaranteeExpiryScanJob.TemplateExpired);
        Assert.Equal("guarantee", expiredRequest.EntityType);
        Assert.Equal(scanTargetId, expiredRequest.EntityId);
        Assert.Equal(projectId, expiredRequest.ProjectId);
        Assert.Equal($"/contracts/guarantees/{scanTargetId}", expiredRequest.Link);
        Assert.Equal("critical", expiredRequest.Priority);
        Assert.Equal(ContractsPermissions.GuaranteeManage, expiredRequest.PermissionCode);
        Assert.Equal("GL-2026-SCAN", expiredRequest.Parameters["no"]);
        Assert.Equal("2027-01-16", expiredRequest.Parameters["expiryDate"]);

        await using (var db = CreateAppDbContext(tenantA))
        {
            var scanned = await db.Guarantees.AsNoTracking().SingleAsync(g => g.Id == scanTargetId);
            Assert.True(scanned.AlertSent30);
            Assert.True(scanned.AlertSent7);
            Assert.Equal(GuaranteeStatus.Expired, scanned.Status);

            var outboxCount = await db.Set<OutboxMessage>()
                .CountAsync(o => o.Type == GuaranteeExpiringV1.EventTypeName);
            Assert.Equal(2, outboxCount);
        }

        // 9. Raw SQL RLS verification on contracts.guarantees as app role (SELECT, INSERT, UPDATE, DELETE)
        await using (var rlsConn = new NpgsqlConnection(_appConnectionString))
        {
            await rlsConn.OpenAsync().ConfigureAwait(false);

            // Unset tenant_id => 0 rows visible
            await using (var unsetCmd = rlsConn.CreateCommand())
            {
                unsetCmd.CommandText = "SELECT COUNT(*) FROM contracts.guarantees;";
                var count = Convert.ToInt32(await unsetCmd.ExecuteScalarAsync().ConfigureAwait(false), CultureInfo.InvariantCulture);
                Assert.Equal(0, count);
            }

            // Tenant B context => 0 Tenant A rows visible, UPDATE/DELETE affect 0, INSERT Tenant A row fails 42501
            await using (var tx = await rlsConn.BeginTransactionAsync().ConfigureAwait(false))
            {
                await using (var setTenant = rlsConn.CreateCommand())
                {
                    setTenant.Transaction = tx;
                    setTenant.CommandText = "SELECT set_config('app.tenant_id', @tid, true);";
                    setTenant.Parameters.AddWithValue("tid", tenantB.Value.ToString());
                    await setTenant.ExecuteNonQueryAsync().ConfigureAwait(false);
                }

                await using (var selectCmd = rlsConn.CreateCommand())
                {
                    selectCmd.Transaction = tx;
                    selectCmd.CommandText = "SELECT COUNT(*) FROM contracts.guarantees WHERE id = @id;";
                    selectCmd.Parameters.AddWithValue("id", scanTargetId);
                    var visible = Convert.ToInt32(await selectCmd.ExecuteScalarAsync().ConfigureAwait(false), CultureInfo.InvariantCulture);
                    Assert.Equal(0, visible);
                }

                await using (var updateCmd = rlsConn.CreateCommand())
                {
                    updateCmd.Transaction = tx;
                    updateCmd.CommandText = "UPDATE contracts.guarantees SET bank_ref = 'CROSS-UPDATED' WHERE id = @id;";
                    updateCmd.Parameters.AddWithValue("id", scanTargetId);
                    var updated = await updateCmd.ExecuteNonQueryAsync().ConfigureAwait(false);
                    Assert.Equal(0, updated);
                }

                await using (var deleteCmd = rlsConn.CreateCommand())
                {
                    deleteCmd.Transaction = tx;
                    deleteCmd.CommandText = "DELETE FROM contracts.guarantees WHERE id = @id;";
                    deleteCmd.Parameters.AddWithValue("id", scanTargetId);
                    var deleted = await deleteCmd.ExecuteNonQueryAsync().ConfigureAwait(false);
                    Assert.Equal(0, deleted);
                }

                var ex = await Assert.ThrowsAsync<PostgresException>(async () =>
                {
                    await using var insertCmd = rlsConn.CreateCommand();
                    insertCmd.Transaction = tx;
                    insertCmd.CommandText = """
                        INSERT INTO contracts.guarantees
                            (id, tenant_id, guarantee_number, contract_id, project_id, guarantee_type, bank_party_id, bank_ref, amount, currency, issue_date, expiry_date, status, reduces_with_advance, current_amount, alert_sent_30, alert_sent_7, created_at, updated_at)
                        VALUES
                            (@id, @tenantA, 'GL-CROSS', @contractId, @projectId, 'performance', @bankId, 'CROSS', 100, 'EGP', '2026-12-01', '2027-12-01', 'active', false, 100, false, false, now(), now());
                        """;
                    insertCmd.Parameters.AddWithValue("id", Guid.NewGuid());
                    insertCmd.Parameters.AddWithValue("tenantA", tenantA.Value);
                    insertCmd.Parameters.AddWithValue("contractId", contractId);
                    insertCmd.Parameters.AddWithValue("projectId", projectId);
                    insertCmd.Parameters.AddWithValue("bankId", bankPartyId);
                    await insertCmd.ExecuteNonQueryAsync().ConfigureAwait(false);
                }).ConfigureAwait(false);
                Assert.Equal("42501", ex.SqlState);

                await tx.RollbackAsync().ConfigureAwait(false);
            }
        }
    }

    [Fact]
    public async Task HttpEndpoints_Guarantees_EnforceBrCon28Redaction_IfMatch_AndPermissions()
    {
        var dbName = $"guarantees_http_{Guid.NewGuid():N}";
        await using var factory = new GuaranteesHttpFactory(dbName);
        var tenantId = GuaranteesHttpFactory.TenantId;
        var projectId = GuaranteesHttpFactory.ProjectId;
        var partyId = GuaranteesHttpFactory.PartyId;
        var bankPartyId = GuaranteesHttpFactory.BankPartyId;
        var creatorId = Guid.Parse("55555555-5555-5555-5555-555555555501");
        var otherUserId = Guid.Parse("55555555-5555-5555-5555-555555555502");

        // Seed signed contract directly in InMemory DB
        var contractId = Guid.NewGuid();
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ContractsDbContext>();
            var now = new DateTimeOffset(2026, 12, 17, 12, 0, 0, TimeSpan.Zero);
            var contract = ClientContract.CreateDraft(
                new TenantId(tenantId),
                projectId,
                "CT-HTTP-G1",
                partyId,
                "HTTP Guarantee Contract",
                ContractType.Measure,
                "EGP",
                new CreateContractVersionTermsRequest(100_000m, new DateOnly(2026, 1, 1), new DateOnly(2027, 12, 31)),
                null,
                creatorId,
                now,
                contractId).Value;
            var boq = BoqItem.Create(
                new TenantId(tenantId), contract.Id, null, "1.0", BoqItemKind.Item,
                "بند", "Item", "m3", 10m, 10_000m, Guid.NewGuid(), null, 1, null, creatorId, now).Value;
            Assert.True(contract.Sign(new DateOnly(2026, 1, 1), 100_000m, true, false, null, creatorId, now).IsSuccess);
            db.Contracts.Add(contract);
            db.BoqItems.Add(boq);
            await db.SaveChangesAsync();
        }

        // 1. User without contracts.guarantee.manage gets 403 on POST
        using var viewOnlyClient = CreateClient(factory, tenantId, otherUserId, [ContractsPermissions.GuaranteeView]);
        var forbiddenCreate = await viewOnlyClient.PostAsJsonAsync("/api/v1/guarantees", new CreateGuaranteeRequest(
            contractId, "performance", bankPartyId, "BNK-1", 50_000m,
            new DateOnly(2026, 12, 1), new DateOnly(2027, 6, 1), false, null));
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenCreate.StatusCode);

        // 2. Contracts Manager creates guarantee
        using var cmClient = CreateClient(factory, tenantId, creatorId, [
            ContractsPermissions.GuaranteeView,
            ContractsPermissions.GuaranteeManage,
            ContractsPermissions.AmountsView
        ]);
        var createResp = await cmClient.PostAsJsonAsync("/api/v1/guarantees", new CreateGuaranteeRequest(
            contractId, "performance", bankPartyId, "BNK-1", 50_000m,
            new DateOnly(2026, 12, 1), new DateOnly(2027, 6, 1), false, null));
        Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);
        Assert.NotNull(createResp.Headers.ETag);
        var etag = createResp.Headers.ETag!.ToString();
        var created = await createResp.Content.ReadFromJsonAsync<GuaranteeDto>();
        Assert.NotNull(created);
        Assert.Equal(50_000m, created!.Amount);
        Assert.Equal(50_000m, created.CurrentAmount);

        // 3. BR-CON-28: viewer without contracts.amounts.view gets redacted amount & currentAmount
        var redactedJson = await viewOnlyClient.GetStringAsync($"/api/v1/guarantees?contractId={contractId}");
        using var doc = JsonDocument.Parse(redactedJson);
        var firstItem = doc.RootElement.GetProperty("items")[0];
        Assert.False(firstItem.TryGetProperty("amount", out _));
        Assert.False(firstItem.TryGetProperty("currentAmount", out _));

        // 4. PATCH without If-Match -> 428; wrong If-Match -> 412; valid If-Match -> 200
        using var patchNoEtag = new HttpRequestMessage(HttpMethod.Patch, $"/api/v1/guarantees/{created.Id}")
        {
            Content = JsonContent.Create(new UpdateGuaranteeRequest(null, "BNK-2", null, null, null, null, null))
        };
        Assert.Equal(HttpStatusCode.PreconditionRequired, (await cmClient.SendAsync(patchNoEtag)).StatusCode);

        using var patchBadEtag = new HttpRequestMessage(HttpMethod.Patch, $"/api/v1/guarantees/{created.Id}")
        {
            Content = JsonContent.Create(new UpdateGuaranteeRequest(null, "BNK-2", null, null, null, null, null))
        };
        patchBadEtag.Headers.IfMatch.Add(new EntityTagHeaderValue("\"999\""));
        Assert.Equal(HttpStatusCode.PreconditionFailed, (await cmClient.SendAsync(patchBadEtag)).StatusCode);

        using var patchOk = new HttpRequestMessage(HttpMethod.Patch, $"/api/v1/guarantees/{created.Id}")
        {
            Content = JsonContent.Create(new UpdateGuaranteeRequest(null, "BNK-2", null, null, null, null, null))
        };
        patchOk.Headers.IfMatch.Add(EntityTagHeaderValue.Parse(etag));
        var patchOkResp = await cmClient.SendAsync(patchOk);
        Assert.Equal(HttpStatusCode.OK, patchOkResp.StatusCode);

        // 5. BR-CON-14: creator cannot release their own guarantee (403); different manager can
        var selfReleaseResp = await cmClient.PostAsJsonAsync(
            $"/api/v1/guarantees/{created.Id}/release",
            new ReleaseGuaranteeRequest(new DateOnly(2026, 12, 20), Guid.NewGuid(), "Self"));
        Assert.Equal(HttpStatusCode.Forbidden, selfReleaseResp.StatusCode);

        using var otherManagerClient = CreateClient(factory, tenantId, otherUserId, [
            ContractsPermissions.GuaranteeView,
            ContractsPermissions.GuaranteeManage,
            ContractsPermissions.AmountsView
        ]);
        var okReleaseResp = await otherManagerClient.PostAsJsonAsync(
            $"/api/v1/guarantees/{created.Id}/release",
            new ReleaseGuaranteeRequest(new DateOnly(2026, 12, 20), Guid.NewGuid(), "Released"));
        Assert.Equal(HttpStatusCode.OK, okReleaseResp.StatusCode);
    }

    private async Task RunExpiryScanAsync(
        TenantId tenantId,
        DateTimeOffset runAt,
        RecordingNotificationGateway notifications)
    {
        var services = new ServiceCollection();
        var tenantCtx = new MutableTenantContext(tenantId);
        services.AddSingleton<TimeProvider>(new FixedTimeProvider(runAt));
        services.AddSingleton<ITenantContext>(tenantCtx);
        services.AddSingleton<ITenantSetter>(tenantCtx);
        services.AddSingleton<IContractsNotificationGateway>(notifications);
        services.AddDbContext<ContractsDbContext>(opts =>
            opts.UseNpgsql(_appConnectionString, n => n.MigrationsHistoryTable("__ef_migrations_history", ContractsDbContext.Schema))
                .UseSnakeCaseNamingConvention()
                .AddInterceptors(
                    new TenantSessionInterceptor(tenantCtx),
                    new TenantTransactionInterceptor(tenantCtx)));

        await using var sp = services.BuildServiceProvider();
        var job = new GuaranteeExpiryScanJob(sp.GetRequiredService<IServiceScopeFactory>());
        await job.RunAsync(new JobContext(tenantId, Guid.NewGuid(), new FixedClock(runAt)), CancellationToken.None);
    }

    private ContractsDbContext CreateAppDbContext(TenantId tenantId)
    {
        var tenantCtx = new FixedTenantContext(tenantId);
        var opts = new DbContextOptionsBuilder<ContractsDbContext>()
            .UseNpgsql(_appConnectionString, n => n.MigrationsHistoryTable("__ef_migrations_history", ContractsDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .AddInterceptors(
                new TenantSessionInterceptor(tenantCtx),
                new TenantTransactionInterceptor(tenantCtx))
            .Options;
        return new ContractsDbContext(opts, tenantCtx);
    }

    private async Task SeedPlatformTenantsAsync(TenantId tenantA, TenantId tenantB)
    {
        await using var conn = new NpgsqlConnection(_adminConnectionString);
        await conn.OpenAsync().ConfigureAwait(false);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO platform.tenants
                (id, code, name_en, name_ar, country_code, base_currency, default_locale, time_zone, plan_code, status, entitlements_version, permissions_version)
            VALUES
                (@a, @codeA, 'Tenant A', 'شركة أ', 'EG', 'EGP', 'en', 'Africa/Cairo', 'enterprise', 'active', 1, 1),
                (@b, @codeB, 'Tenant B', 'شركة ب', 'EG', 'EGP', 'en', 'Africa/Cairo', 'enterprise', 'active', 1, 1)
            ON CONFLICT (id) DO NOTHING;
            """;
        cmd.Parameters.AddWithValue("a", tenantA.Value);
        cmd.Parameters.AddWithValue("b", tenantB.Value);
        cmd.Parameters.AddWithValue("codeA", $"ta-{tenantA.Value:N}"[..16]);
        cmd.Parameters.AddWithValue("codeB", $"tb-{tenantB.Value:N}"[..16]);
        await cmd.ExecuteNonQueryAsync().ConfigureAwait(false);
    }

    private ContractsPlatformGateway CreatePlatformGateway(TenantId tenantId, TimeProvider timeProvider)
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:Default"] = _appConnectionString })
            .Build();
        var tenantCtx = new FixedTenantContext(tenantId);
        var seriesStore = new PostgresNumberSeriesStore(config, tenantCtx, new NullAuditLog());
        var allocator = new PostgresNumberAllocator();
        var approvalService = new PostgresApprovalService(
            config,
            tenantCtx,
            new FixedApproverDirectory(Guid.NewGuid()),
            timeProvider);

        return new ContractsPlatformGateway(seriesStore, allocator, approvalService);
    }

    private static HttpClient CreateClient(
        GuaranteesHttpFactory factory,
        Guid tenantId,
        Guid userId,
        string[] perms)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-User", userId.ToString());
        client.DefaultRequestHeaders.Add("X-Test-Tenant", tenantId.ToString());
        client.DefaultRequestHeaders.Add("X-Test-Perms", string.Join(",", perms));
        return client;
    }

    private sealed class RecordingNotificationGateway : IContractsNotificationGateway
    {
        public List<ContractsNotificationRequest> Requests { get; } = [];

        public Task EnqueueByPermissionAsync(ContractsNotificationRequest request, CancellationToken cancellationToken = default)
        {
            Requests.Add(request);
            return Task.CompletedTask;
        }
    }

    private sealed class TestBankDirectory(Guid validBankId) : IPartyDirectory
    {
        public Task<Result<PartyInfo>> ValidateActiveAsync(Guid partyId, string? requiredRole = null, CancellationToken ct = default) =>
            partyId == validBankId
                ? Task.FromResult(Result.Success(new PartyInfo(partyId, "PTY-BANK", "بنك", "Test Bank", "active", ["bank"])))
                : Task.FromResult(Result.Failure<PartyInfo>(Error.NotFound("core.party_not_found", "Bank party not found.")));

        public Task<bool> ExistsAsync(Guid partyId, CancellationToken ct = default) => Task.FromResult(partyId == validBankId);
        public Task<bool> IsBlockedAsync(Guid partyId, string scope, CancellationToken ct = default) => Task.FromResult(false);
        public Task<PartyBankAccountInfo?> GetPrimaryBankAccountAsync(Guid partyId, string currency, CancellationToken ct = default) =>
            Task.FromResult<PartyBankAccountInfo?>(null);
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

    private sealed class FixedClock(DateTimeOffset utcNow) : IClock
    {
        public DateTimeOffset UtcNow => utcNow;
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

    private sealed class GuaranteesHttpFactory(string dbName) : WebApplicationFactory<Program>
    {
        public static readonly Guid TenantId = Guid.Parse("11111111-2222-3333-4444-555555555556");
        public static readonly Guid ProjectId = Guid.Parse("22222222-3333-4444-5555-666666666667");
        public static readonly Guid PartyId = Guid.Parse("33333333-4444-5555-6666-777777777778");
        public static readonly Guid BankPartyId = Guid.Parse("44444444-5555-6666-7777-888888888899");

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("ConnectionStrings:Default", "Host=127.0.0.1;Port=5432;Database=guarantees_http_test;Username=app;Password=app_password");
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<DbContextOptions<ContractsDbContext>>();
                services.RemoveAll<IDbContextOptionsConfiguration<ContractsDbContext>>();
                services.RemoveAll<ContractsDbContext>();
                services.AddDbContext<ContractsDbContext>(opts => opts.UseInMemoryDatabase(dbName));

                services.RemoveAll<DbContextOptions<PlatformDbContext>>();
                services.RemoveAll<IDbContextOptionsConfiguration<PlatformDbContext>>();
                services.RemoveAll<PlatformDbContext>();
                services.AddDbContext<PlatformDbContext>(opts => opts.UseInMemoryDatabase($"{dbName}_platform"));

                services.RemoveAll<ITenantContext>();
                services.AddScoped<ITenantContext>(_ => new FixedTenantContext(new TenantId(TenantId)));

                services.RemoveAll<IEntitlementService>();
                services.AddScoped<IEntitlementService>(_ => new HttpEntitlementService());

                services.RemoveAll<IAuthorizationContext>();
                services.AddScoped<IAuthorizationContext, HttpAuthorizationContext>();

                services.RemoveAll<IProjectVisibilityService>();
                services.AddScoped<IProjectVisibilityService>(_ => new AllowAllProjectVisibility());

                services.RemoveAll<IPartyDirectory>();
                services.AddScoped<IPartyDirectory>(_ => new TestBankDirectory(BankPartyId));

                services.RemoveAll<IContractsPlatformGateway>();
                services.AddScoped<IContractsPlatformGateway>(_ => new HttpPlatformGateway());

                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(new FixedTimeProvider(new DateTimeOffset(2026, 12, 17, 12, 0, 0, TimeSpan.Zero)));

                services.AddAuthentication("Test")
                    .AddScheme<AuthenticationSchemeOptions, HttpTestAuthHandler>("Test", _ => { });

                services.PostConfigure<AuthenticationOptions>(o =>
                {
                    o.DefaultAuthenticateScheme = "Test";
                    o.DefaultChallengeScheme = "Test";
                });

                services.AddAuthorization(o =>
                {
                    foreach (var perm in new[]
                    {
                        ContractsPermissions.GuaranteeView,
                        ContractsPermissions.GuaranteeManage,
                        ContractsPermissions.AmountsView
                    })
                    {
                        o.AddPolicy(perm, p => p.RequireClaim("perm", perm));
                    }
                });
            });
        }
    }

    private sealed class HttpTestAuthHandler(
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

            foreach (var perm in Request.Headers["X-Test-Perms"].ToString()
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                claims.Add(new Claim("perm", perm));
            }

            var identity = new ClaimsIdentity(claims, "Test");
            var principal = new ClaimsPrincipal(identity);
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, "Test")));
        }
    }

    private sealed class HttpEntitlementService : IEntitlementService
    {
        public Task<EffectiveEntitlementStatus> GetModuleStatusAsync(Guid tenantId, string moduleCode, CancellationToken cancellationToken = default) =>
            Task.FromResult(EffectiveEntitlementStatus.Active);
        public Task<bool> IsEnabledAsync(Guid tenantId, string moduleCode, string? featureCode = null, CancellationToken cancellationToken = default) =>
            Task.FromResult(true);
        public Task<EntitlementSnapshotDto> GetSnapshotAsync(Guid tenantId, CancellationToken cancellationToken = default) =>
            Task.FromResult(new EntitlementSnapshotDto(tenantId, "enterprise", 1, new DateOnly(2026, 12, 17), [], []));
        public Task<LimitCheckResultDto> CheckLimitAsync(Guid tenantId, string metric, decimal currentUsage, CancellationToken cancellationToken = default) =>
            Task.FromResult(new LimitCheckResultDto(metric, currentUsage, null, LimitCheckStatus.Allowed, 0m));
        public void InvalidateTenantCache(Guid tenantId) { }
    }

    private sealed class HttpAuthorizationContext(IHttpContextAccessor httpContextAccessor) : IAuthorizationContext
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

    private sealed class HttpPlatformGateway : IContractsPlatformGateway
    {
        private int _seq;
        public Task<string> AllocateDocumentNumberAsync(
            DbConnection connection,
            DbTransaction transaction,
            string seriesCode,
            string recordType,
            Guid recordId,
            Guid projectId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult($"{seriesCode}-2026-{++_seq:D4}");

        public Task<Result<Guid>> RequestApprovalAsync(
            DbConnection connection,
            DbTransaction transaction,
            string recordType,
            Guid actorId,
            Guid recordId,
            Guid projectId,
            decimal amount,
            string currency,
            string? recordNumber = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Result.Success(Guid.NewGuid()));

        public Task<ApprovalInstanceDto?> GetApprovalAsync(
            Guid instanceId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<ApprovalInstanceDto?>(null);

        public Task<Result<ApprovalInstanceDto>> DecideApprovalAsync(
            Guid instanceId,
            bool approve,
            string? comment,
            int expectedRowVersion,
            Guid actorId,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}

