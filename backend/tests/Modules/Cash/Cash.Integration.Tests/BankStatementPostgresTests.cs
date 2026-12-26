using Construction.Cash.Contracts;
using Construction.Cash.Core.Domain;
using Construction.Cash.Infrastructure.Application;
using Construction.Cash.Infrastructure.Persistence;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Persistence.Tenancy;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace Construction.Cash.Integration.Tests;

/// <summary>CSH-212: real PostgreSQL CSV import, matching, reconciliation, export and RLS.</summary>
public sealed class BankStatementPostgresTests(CashPostgresFixture fixture) : IClassFixture<CashPostgresFixture>
{
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly StatementDate = new(2026, 12, 15);
    private static readonly IClock Clock = new SystemClock(new FixedTimeProvider(Now));

    [CashPostgresFact]
    public async Task Import_AutoMatchesAndReconcilesBalancedStatement()
    {
        if (!fixture.Enabled) return;
        var tenantId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        await using var db = BuildContext(tenantId);
        var account = BuildAccount(tenantId, actorId);
        db.BankAccounts.Add(account);
        await db.SaveChangesAsync();

        var payable = BuildPaidPayable(tenantId, actorId);
        var receivable = BuildReceivedReceivable(tenantId, actorId);
        db.Payables.Add(payable);
        db.Receivables.Add(receivable);
        await db.SaveChangesAsync();

        var service = new BankStatementService(db, new FixedTimeProvider(Now));
        var result = await service.ImportAsync(tenantId, new Construction.Cash.Contracts.Dtos.ImportBankStatementRequest(
            account.Id, StatementDate, 1000m, 1125m,
            """
            date,description,reference,amount
            2026-12-15,Supplier payment,INV-1,-500.00
            2026-12-15,Client receipt,RC-1,1200.00
            2026-12-15,Bank fee,FEE-1,-75.00
            2026-12-15,Duplicate supplier line,INV-1,-500.00
            """), actorId);

        // Opening 1000 + (-500 + 1200 - 75 - 500) = 1125.

        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Message : null);
        var statement = result.Value;
        Assert.True(statement.IsReconciled);
        Assert.Equal(0m, statement.Variance);
        Assert.Equal(125m, statement.NetAmount);
        Assert.Equal(4, statement.LineCount);

        var payableLine = statement.Lines.Single(x => x.Description == "Supplier payment");
        Assert.Equal(payable.Id, payableLine.MatchedPayableId);
        Assert.Equal(BankStatementMatchTypes.Auto, payableLine.MatchType);

        var receivableLine = statement.Lines.Single(x => x.Description == "Client receipt");
        Assert.Equal(receivable.Id, receivableLine.MatchedReceivableId);

        var duplicateLine = statement.Lines.Single(x => x.Description == "Duplicate supplier line");
        Assert.Null(duplicateLine.MatchedPayableId);

        var duplicateMatch = await service.ManualMatchAsync(
            tenantId, statement.Id, duplicateLine.Id,
            new Construction.Cash.Contracts.Dtos.ManualMatchBankStatementLineRequest(PayableId: payable.Id),
            actorId);
        Assert.True(duplicateMatch.IsFailure);
        Assert.Equal(CashErrorCodes.BankStatementTargetAlreadyMatched, duplicateMatch.Error.Code);

        var alreadyMatched = await service.ManualMatchAsync(
            tenantId, statement.Id, payableLine.Id,
            new Construction.Cash.Contracts.Dtos.ManualMatchBankStatementLineRequest(PayableId: payable.Id),
            actorId);
        Assert.True(alreadyMatched.IsFailure);
        Assert.Equal(CashErrorCodes.BankStatementLineAlreadyMatched, alreadyMatched.Error.Code);

        var csv = await service.ExportAsync(tenantId, statement.Id, "csv");
        Assert.True(csv.IsSuccess);
        Assert.Equal("text/csv", csv.Value.ContentType);
        Assert.Contains("StatementId", System.Text.Encoding.UTF8.GetString(csv.Value.Content));

        var pdf = await service.ExportAsync(tenantId, statement.Id, "pdf");
        Assert.True(pdf.IsSuccess);
        Assert.Equal("application/pdf", pdf.Value.ContentType);
        Assert.Equal("%PDF-", System.Text.Encoding.ASCII.GetString(pdf.Value.Content, 0, 5));
    }

    [CashPostgresFact]
    public async Task Import_ImbalancedStatementSurfacesExactVariance()
    {
        if (!fixture.Enabled) return;
        var tenantId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        await using var db = BuildContext(tenantId);
        var account = BuildAccount(tenantId, actorId);
        db.BankAccounts.Add(account);
        await db.SaveChangesAsync();

        var service = new BankStatementService(db, new FixedTimeProvider(Now));
        var result = await service.ImportAsync(tenantId, new Construction.Cash.Contracts.Dtos.ImportBankStatementRequest(
            account.Id, StatementDate, 1000m, 1700m,
            """
            date,description,amount
            2026-12-15,Unmatched inflow,625.00
            """), actorId);

        Assert.True(result.IsSuccess);
        Assert.False(result.Value.IsReconciled);
        Assert.Equal(75m, result.Value.Variance);
        Assert.Equal(1625m, result.Value.ComputedClosingBalance);
    }

    [CashPostgresFact]
    public async Task BankStatements_AreIsolatedByRls()
    {
        if (!fixture.Enabled) return;
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        await using (var db = BuildContext(tenantA))
        {
            var account = BuildAccount(tenantA, actorId);
            db.BankAccounts.Add(account);
            await db.SaveChangesAsync();
            var service = new BankStatementService(db, new FixedTimeProvider(Now));
            var imported = await service.ImportAsync(tenantA, new Construction.Cash.Contracts.Dtos.ImportBankStatementRequest(
                account.Id, StatementDate, 0m, 100m,
                """
                date,description,amount
                2026-12-15,Inflow,100.00
                """), actorId);
            Assert.True(imported.IsSuccess);
        }

        await using var conn = new NpgsqlConnection(fixture.AppConnectionString);
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        await SetTenantAsync(conn, tx, tenantB);
        Assert.Equal(0L, await CountAsync(conn, tx, "cash.bank_statements", tenantA));
        Assert.Equal(0L, await CountAsync(conn, tx, "cash.bank_statement_lines", tenantA));
        await tx.CommitAsync();

        await using var txA = await conn.BeginTransactionAsync();
        await SetTenantAsync(conn, txA, tenantA);
        Assert.Equal(1L, await CountAsync(conn, txA, "cash.bank_statements", tenantA));
        Assert.Equal(1L, await CountAsync(conn, txA, "cash.bank_statement_lines", tenantA));
        await txA.CommitAsync();
    }

    private static BankAccount BuildAccount(Guid tenantId, Guid actorId) =>
        BankAccount.Create(
            tenantId, "Main account", "CIB", "EGP", $"ACC-{Guid.NewGuid():N}"[..20], null, null,
            0m, null, false, null, actorId, Clock);

    private static Payable BuildPaidPayable(Guid tenantId, Guid actorId)
    {
        var payable = Payable.Create(
            tenantId, Guid.NewGuid(), "supplier_invoice", Guid.NewGuid(), 1,
            StatementDate, 500m, "EGP", actorId, Clock);
        payable.MarkPaid(StatementDate, 500m, actorId, Clock);
        return payable;
    }

    private static Receivable BuildReceivedReceivable(Guid tenantId, Guid actorId)
    {
        var receivable = Receivable.Create(
            tenantId, Guid.NewGuid(), "payment_cert", Guid.NewGuid(), 1,
            StatementDate, 1200m, "EGP", 90, actorId, Clock);
        receivable.RecordReceipt(StatementDate, 1200m, actorId, Clock);
        return receivable;
    }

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

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
