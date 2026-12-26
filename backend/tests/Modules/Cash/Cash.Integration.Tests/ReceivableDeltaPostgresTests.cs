using Construction.Cash.Contracts;
using Construction.Cash.Core.Domain;
using Construction.Cash.Infrastructure.Application;
using Construction.Cash.Infrastructure.Persistence;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Persistence.Tenancy;
using Construction.Platform.Core.Application.Approvals;
using Construction.Platform.Infrastructure.Approvals;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Npgsql;
using Xunit;

namespace Construction.Cash.Integration.Tests;

/// <summary>CSH-207: real PostgreSQL overrides, follow-ups, write-off approvals and RLS.</summary>
public sealed class ReceivableDeltaPostgresTests(CashPostgresFixture fixture) : IClassFixture<CashPostgresFixture>
{
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 9, 0, 0, TimeSpan.Zero);
    private static readonly IClock Clock = new SystemClock(new FixedTimeProvider(Now));

    [CashPostgresFact]
    public async Task Override_CreatesHistoryAndUpdatesReceivable()
    {
        if (!fixture.Enabled) return;
        var tenantId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var receivable = BuildReceivable(tenantId, actorId);
        await using var db = BuildContext(tenantId);
        db.Receivables.Add(receivable);
        await db.SaveChangesAsync();

        var service = new ReceivableDeltaService(db, new FixedTimeProvider(Now));
        var entry = await service.OverrideExpectedDateAsync(
            tenantId, receivable.Id, receivable.ExpectedDate.AddDays(10), "Client delay", actorId);

        Assert.Equal(receivable.ExpectedDate.AddDays(-10), entry.OldExpectedDate);
        Assert.Equal(receivable.ExpectedDate, entry.NewExpectedDate);
        Assert.Equal(actorId, entry.ActorId);

        var saved = await db.Receivables.AsNoTracking().SingleAsync(x => x.Id == receivable.Id);
        Assert.Equal(receivable.ExpectedDate, saved.ExpectedDate);
        Assert.Equal(1, saved.RowVersion);

        var history = await service.ListDateOverridesAsync(tenantId, receivable.Id);
        var only = Assert.Single(history);
        Assert.Equal("Client delay", only.Reason);
    }

    [CashPostgresFact]
    public async Task FollowUp_CrudPersistsAndUsesFixedClock()
    {
        if (!fixture.Enabled) return;
        var tenantId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var receivable = BuildReceivable(tenantId, actorId);
        await using var db = BuildContext(tenantId);
        db.Receivables.Add(receivable);
        await db.SaveChangesAsync();

        var service = new ReceivableDeltaService(db, new FixedTimeProvider(Now));
        var followUp = await service.CreateFollowUpAsync(
            tenantId, receivable.Id, null, "Called the client",
            receivable.ExpectedDate.AddDays(-2), actorId);

        Assert.Equal(ReceivableFollowUpStatuses.Open, followUp.Status);
        Assert.Equal(Now, followUp.CreatedAt);

        var updated = await service.UpdateFollowUpAsync(
            tenantId, receivable.Id, followUp.Id, ReceivableFollowUpStatuses.Promised,
            "Promised to pay", receivable.ExpectedDate.AddDays(-1), false, actorId);
        Assert.Equal(ReceivableFollowUpStatuses.Promised, updated.Status);
        Assert.Equal(1, updated.RowVersion);

        var listed = await service.ListFollowUpsAsync(tenantId, receivable.Id);
        Assert.Single(listed);

        await service.DeleteFollowUpAsync(tenantId, receivable.Id, followUp.Id);
        Assert.Empty(await service.ListFollowUpsAsync(tenantId, receivable.Id));
    }

    [CashPostgresFact]
    public async Task OverridesAndFollowUps_AreIsolatedByRls()
    {
        if (!fixture.Enabled) return;
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var receivable = BuildReceivable(tenantA, actorId);

        await using (var db = BuildContext(tenantA))
        {
            db.Receivables.Add(receivable);
            await db.SaveChangesAsync();
            var service = new ReceivableDeltaService(db, new FixedTimeProvider(Now));
            await service.OverrideExpectedDateAsync(
                tenantA, receivable.Id, receivable.ExpectedDate.AddDays(3), "Delay", actorId);
            await service.CreateFollowUpAsync(
                tenantA, receivable.Id, null, "Called", null, actorId);
        }

        await using var conn = new NpgsqlConnection(fixture.AppConnectionString);
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        await SetTenantAsync(conn, tx, tenantB);

        Assert.Equal(0L, await CountAsync(conn, tx, "cash.receivable_date_overrides", tenantA));
        Assert.Equal(0L, await CountAsync(conn, tx, "cash.receivable_follow_ups", tenantA));
        await tx.CommitAsync();

        await using var txA = await conn.BeginTransactionAsync();
        await SetTenantAsync(conn, txA, tenantA);
        Assert.Equal(1L, await CountAsync(conn, txA, "cash.receivable_date_overrides", tenantA));
        Assert.Equal(1L, await CountAsync(conn, txA, "cash.receivable_follow_ups", tenantA));
        await txA.CommitAsync();
    }

    [CashPostgresFact]
    public async Task WriteOff_SubmitsToApprovalAndRejectsUnapprovedExecution()
    {
        if (!fixture.Enabled) return;
        var tenantId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var approverId = Guid.NewGuid();
        var receivable = BuildReceivable(tenantId, actorId);
        await using var db = BuildContext(tenantId);
        db.Receivables.Add(receivable);
        await db.SaveChangesAsync();

        await InsertApprovalPolicyAsync(tenantId, approverId, receivable.Currency);
        var tenantContext = new SettableTenantContext();
        tenantContext.SetTenant(new TenantId(tenantId));
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Default"] = fixture.AdminConnectionString
        }).Build();
        var approvals = new PostgresApprovalService(
            config, tenantContext, new FixedApproverDirectory(approverId), new FixedTimeProvider(Now));
        var service = new ReceivableDeltaService(db, new FixedTimeProvider(Now), approvals);

        var result = await service.CreateWriteOffRequestAsync(
            tenantId, receivable.Id, 500m, "Uncollectible", null, actorId);
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Message : null);
        var writeOff = result.Value;
        Assert.Equal(ReceivableWriteOffStatuses.Pending, writeOff.Status);
        Assert.NotNull(writeOff.ApprovalInstanceId);

        var approval = await approvals.GetAsync(writeOff.ApprovalInstanceId!.Value);
        Assert.NotNull(approval);
        Assert.Equal("pending", approval!.Status);
        Assert.False((await db.Receivables.AsNoTracking().SingleAsync(x => x.Id == receivable.Id)).WrittenOff);

        var ex = await Assert.ThrowsAsync<DomainRuleViolation>(() =>
            service.ExecuteWriteOffAsync(tenantId, writeOff.Id, actorId));
        Assert.Equal(CashErrorCodes.ReceivableWriteOffNotApproved, ex.Code);

        var tracked = await db.ReceivableWriteOffs.SingleAsync(x => x.Id == writeOff.Id);
        Assert.True(tracked.ApplyApprovalOutcome(true, approverId, "approved", Now));
        await db.SaveChangesAsync();

        await service.ExecuteWriteOffAsync(tenantId, writeOff.Id, actorId);
        var savedReceivable = await db.Receivables.AsNoTracking().SingleAsync(x => x.Id == receivable.Id);
        Assert.True(savedReceivable.WrittenOff);
        Assert.Equal(500m, savedReceivable.WrittenOffAmountBase);
        Assert.Equal(
            ReceivableWriteOffStatuses.Executed,
            (await db.ReceivableWriteOffs.AsNoTracking().SingleAsync(x => x.Id == writeOff.Id)).Status);
    }

    private static Receivable BuildReceivable(Guid tenantId, Guid actorId) =>
        Receivable.Create(
            tenantId, Guid.NewGuid(), "payment_cert", Guid.NewGuid(), 1,
            new DateOnly(2026, 12, 25), 1000m, "EGP", 80, actorId, Clock);

    private CashDbContext BuildContext(Guid tenantId)
    {
        var options = new DbContextOptionsBuilder<CashDbContext>()
            .UseNpgsql(fixture.AdminConnectionString,
                n => n.MigrationsHistoryTable("__ef_migrations_history", CashDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .Options;
        var tenantContext = new SettableTenantContext();
        tenantContext.SetTenant(new TenantId(tenantId));
        return new CashDbContext(options, tenantContext);
    }

    private async Task InsertApprovalPolicyAsync(Guid tenantId, Guid approverId, string currency)
    {
        await using var conn = await fixture.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO platform.approval_policies
                (id, tenant_id, code, record_type, min_amount, max_amount, currency, project_id, trade,
                 priority, is_active, effective_from, effective_to, version)
            VALUES
                (@policyId, @tid, @code, 'cash.write_off', 0, NULL, @currency, NULL, NULL,
                 100, true, DATE '2026-12-01', NULL, 1);
            INSERT INTO platform.approval_policy_steps
                (id, tenant_id, policy_id, step_order, approver_source, approver_ids, limit_amount)
            VALUES
                (@stepId, @tid, @policyId, 1, 'role', ARRAY[@approver]::uuid[], NULL);
            """;
        cmd.Parameters.AddWithValue("policyId", Guid.NewGuid());
        cmd.Parameters.AddWithValue("stepId", Guid.NewGuid());
        cmd.Parameters.AddWithValue("tid", tenantId);
        cmd.Parameters.AddWithValue("code", $"cash.write_off_{Guid.NewGuid():N}");
        cmd.Parameters.AddWithValue("currency", currency);
        cmd.Parameters.AddWithValue("approver", approverId);
        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task SetTenantAsync(NpgsqlConnection conn, NpgsqlTransaction tx, Guid tenantId)
    {
        await using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "SELECT set_config('app.tenant_id', @tid, true);";
        cmd.Parameters.AddWithValue("tid", tenantId.ToString());
        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task<long> CountAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, string table, Guid tenantId)
    {
        await using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = $"SELECT COUNT(*) FROM {table} WHERE tenant_id = @tid;";
        cmd.Parameters.AddWithValue("tid", tenantId);
        return (long)(await cmd.ExecuteScalarAsync())!;
    }

    private sealed class FixedApproverDirectory(Guid approverId) : IApproverDirectory
    {
        public Task<IReadOnlyList<ApproverCandidate>> ResolveAsync(
            ApprovalResolutionRequest request,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ApproverCandidate>>(
                [new ApproverCandidate(approverId, "finance_controller")]);
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
