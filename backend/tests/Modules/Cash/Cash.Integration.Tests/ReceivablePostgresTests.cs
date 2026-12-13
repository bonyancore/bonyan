using Construction.Cash.Core.Domain;
using Construction.Cash.Infrastructure.Persistence;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Persistence.Tenancy;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace Construction.Cash.Integration.Tests;

/// <summary>
/// CSH-201: Proves cash.receivables schema, RLS, unique source constraint, and MarkReceived.
/// </summary>
public sealed class ReceivablePostgresTests(CashPostgresFixture fixture) : IClassFixture<CashPostgresFixture>
{
    private static readonly IClock Clock = new SystemClock();

    private CashDbContext BuildContext(Guid tenantId)
    {
        var options = new DbContextOptionsBuilder<CashDbContext>()
            .UseNpgsql(fixture.AdminConnectionString,
                n => n.MigrationsHistoryTable("__ef_migrations_history", CashDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .Options;
        var tenantContext = new SettableTenantContext();
        tenantContext.SetTenant(new TenantId(tenantId));
        var ctx = new CashDbContext(options, tenantContext);
        return ctx;
    }

    // ── T1: migration creates tables ─────────────────────────────────────────

    [CashPostgresFact]
    public async Task Migration_CreatesBothTables()
    {
        if (!fixture.Enabled) return;

        await using var conn = await fixture.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT COUNT(*) FROM information_schema.tables
            WHERE table_schema = 'cash'
              AND table_name IN ('receivables', 'payables');
            """;
        var count = (long)(await cmd.ExecuteScalarAsync())!;
        Assert.Equal(2, count);
    }

    // ── T2: RLS hides another tenant's row ───────────────────────────────────

    [CashPostgresFact]
    public async Task RLS_TenantB_CannotReadTenantA_Receivables()
    {
        if (!fixture.Enabled) return;

        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();

        // Insert a receivable as tenant A
        await using var connA = await fixture.OpenAsync();
        await using var txA = await connA.BeginTransactionAsync();
        await SetTenantAsync(connA, txA, tenantA);
        await InsertReceivableAsync(connA, txA, tenantA, Guid.NewGuid());
        await txA.CommitAsync();

        // Query as app role with tenant B — should see 0 rows
        await using var connB = new NpgsqlConnection(fixture.AppConnectionString);
        await connB.OpenAsync();
        await using var txB = await connB.BeginTransactionAsync();
        await SetTenantAsync(connB, txB, tenantB);
        await using var cmd = connB.CreateCommand();
        cmd.Transaction = txB;
        cmd.CommandText = "SELECT COUNT(*) FROM cash.receivables WHERE tenant_id = @tid;";
        cmd.Parameters.AddWithValue("tid", tenantA);
        var count = (long)(await cmd.ExecuteScalarAsync())!;
        await txB.CommitAsync();

        Assert.Equal(0, count);
    }

    // ── T3: unique source constraint prevents duplicates ──────────────────────

    [CashPostgresFact]
    public async Task UniqueSource_DuplicateSourceIdAndType_ThrowsOnSecondInsert()
    {
        if (!fixture.Enabled) return;

        var tenantId = Guid.NewGuid();
        var sourceId = Guid.NewGuid();

        await using var conn = await fixture.OpenAsync();
        await using var tx1 = await conn.BeginTransactionAsync();
        await SetTenantAsync(conn, tx1, tenantId);
        await InsertReceivableAsync(conn, tx1, tenantId, sourceId);
        await tx1.CommitAsync();

        await using var tx2 = await conn.BeginTransactionAsync();
        await SetTenantAsync(conn, tx2, tenantId);
        await Assert.ThrowsAsync<PostgresException>(() =>
            InsertReceivableAsync(conn, tx2, tenantId, sourceId));
        await tx2.RollbackAsync();
    }

    // ── T4: MarkReceived persists via EF Core ────────────────────────────────

    [CashPostgresFact]
    public async Task MarkReceived_PersistsCorrectly()
    {
        if (!fixture.Enabled) return;

        var tenantId = Guid.NewGuid();
        var actorId = Guid.NewGuid();

        var receivable = Receivable.Create(tenantId, Guid.NewGuid(), "payment_cert",
            Guid.NewGuid(), 1, DateOnly.FromDateTime(DateTime.UtcNow.AddDays(30)),
            100_000m, "SAR", 85, actorId, Clock);

        await using var ctx = BuildContext(tenantId);
        ctx.Receivables.Add(receivable);
        await ctx.SaveChangesAsync();

        receivable.MarkReceived(DateOnly.FromDateTime(DateTime.UtcNow), 98_000m, actorId, Clock);
        ctx.Receivables.Update(receivable);
        await ctx.SaveChangesAsync();

        await using var ctx2 = BuildContext(tenantId);
        var loaded = await ctx2.Receivables.FindAsync(receivable.Id);
        Assert.NotNull(loaded);
        Assert.True(loaded!.Received);
        Assert.Equal(98_000m, loaded.ReceivedAmountBase);
        Assert.Equal(1, loaded.RowVersion);
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    private static async Task SetTenantAsync(NpgsqlConnection conn, NpgsqlTransaction tx, Guid tenantId)
    {
        await using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "SELECT set_config('app.tenant_id', @tid, true);";
        cmd.Parameters.AddWithValue("tid", tenantId.ToString());
        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task InsertReceivableAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, Guid tenantId, Guid sourceId)
    {
        await using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            INSERT INTO cash.receivables
                (id, tenant_id, project_id, source_type, source_id, source_version,
                 expected_date, amount_base, currency, probability_pct, confidence,
                 created_by, updated_by)
            VALUES (gen_random_uuid(), @tid, gen_random_uuid(), 'payment_cert', @src, 1,
                    CURRENT_DATE + 30, 100000, 'SAR', 85, 'high',
                    gen_random_uuid(), gen_random_uuid());
            """;
        cmd.Parameters.AddWithValue("tid", tenantId);
        cmd.Parameters.AddWithValue("src", sourceId);
        await cmd.ExecuteNonQueryAsync();
    }
}
