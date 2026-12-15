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
/// CSH-201: closes deferred PayablePostgresTests gap — proves RLS, unique source constraint,
/// and MarkPaid persistence for cash.payables.
/// </summary>
public sealed class PayablePostgresTests(CashPostgresFixture fixture) : IClassFixture<CashPostgresFixture>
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
        return new CashDbContext(options, tenantContext);
    }

    [CashPostgresFact]
    public async Task RLS_TenantB_CannotReadTenantA_Payables()
    {
        if (!fixture.Enabled) return;

        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        var payable = Payable.Create(tenantA, Guid.NewGuid(), "supplier_invoice",
            Guid.NewGuid(), 1, DateOnly.FromDateTime(DateTime.UtcNow.AddDays(30)),
            50_000m, "SAR", Guid.NewGuid(), Clock);

        await using (var ctx = BuildContext(tenantA))
        {
            ctx.Payables.Add(payable);
            await ctx.SaveChangesAsync();
        }

        await using var conn = new NpgsqlConnection(fixture.AppConnectionString);
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        await using (var set = conn.CreateCommand())
        {
            set.Transaction = tx;
            set.CommandText = "SELECT set_config('app.tenant_id', @tid, true);";
            set.Parameters.AddWithValue("tid", tenantB.ToString());
            await set.ExecuteNonQueryAsync();
        }

        await using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "SELECT COUNT(*) FROM cash.payables WHERE tenant_id = @tid;";
        cmd.Parameters.AddWithValue("tid", tenantA);
        var count = (long)(await cmd.ExecuteScalarAsync())!;
        await tx.CommitAsync();

        Assert.Equal(0, count);
    }

    [CashPostgresFact]
    public async Task UniqueSource_DuplicateSourceIdAndType_ThrowsOnSecondInsert()
    {
        if (!fixture.Enabled) return;

        var tenantId = Guid.NewGuid();
        var projectId = Guid.NewGuid();
        var sourceId = Guid.NewGuid();
        var dueDate = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(30));

        await using var ctx = BuildContext(tenantId);
        ctx.Payables.Add(Payable.Create(tenantId, projectId, "supplier_invoice",
            sourceId, 1, dueDate, 10_000m, "SAR", Guid.NewGuid(), Clock));
        await ctx.SaveChangesAsync();

        ctx.Payables.Add(Payable.Create(tenantId, projectId, "supplier_invoice",
            sourceId, 1, dueDate, 10_000m, "SAR", Guid.NewGuid(), Clock));
        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => ctx.SaveChangesAsync());
        Assert.IsType<PostgresException>(ex.InnerException);
    }

    [CashPostgresFact]
    public async Task MarkPaid_PersistsCorrectly()
    {
        if (!fixture.Enabled) return;

        var tenantId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var payable = Payable.Create(tenantId, Guid.NewGuid(), "supplier_invoice",
            Guid.NewGuid(), 1, DateOnly.FromDateTime(DateTime.UtcNow.AddDays(30)),
            75_000m, "SAR", actorId, Clock);

        await using (var ctx = BuildContext(tenantId))
        {
            ctx.Payables.Add(payable);
            await ctx.SaveChangesAsync();
        }

        await using (var ctx = BuildContext(tenantId))
        {
            var loaded = await ctx.Payables.FindAsync(payable.Id);
            Assert.NotNull(loaded);
            loaded!.MarkPaid(DateOnly.FromDateTime(DateTime.UtcNow), 74_000m, actorId, Clock);
            ctx.Payables.Update(loaded);
            await ctx.SaveChangesAsync();
        }

        await using (var ctx = BuildContext(tenantId))
        {
            var loaded = await ctx.Payables.FindAsync(payable.Id);
            Assert.NotNull(loaded);
            Assert.True(loaded!.Paid);
            Assert.Equal(74_000m, loaded.PaidAmountBase);
            Assert.Equal(1, loaded.RowVersion);
        }
    }
}
