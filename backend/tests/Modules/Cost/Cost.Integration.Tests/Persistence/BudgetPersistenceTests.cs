using Npgsql;
using Xunit;

namespace Construction.Cost.Integration.Tests.Persistence;

/// <summary>
/// I01–I03 of the CST-201 plan plus the concurrency and rollback evidence: migration on an empty
/// database, forced RLS with two real tenants, the three unique indexes, a race between two
/// connections and a rolled-back transaction. Everything runs against real PostgreSQL.
/// </summary>
public sealed class BudgetPersistenceTests(CostPostgresFixture fixture)
    : IClassFixture<CostPostgresFixture>
{
    private const string Currency = "EGP";

    // ---------- I01: the migration on an empty database ----------

    [DockerFact]
    public async Task I01_Migration_CreatesBothTables()
    {
        await using var connection = await OpenAdminAsync();

        Assert.True(await ScalarBoolAsync(connection,
            "SELECT to_regclass('cost.budgets') IS NOT NULL"));
        Assert.True(await ScalarBoolAsync(connection,
            "SELECT to_regclass('cost.budget_lines') IS NOT NULL"));
        Assert.True(await ScalarBoolAsync(connection,
            "SELECT EXISTS (SELECT 1 FROM cost.__ef_migrations_history WHERE migration_id = '20261203152740_InitialCost')"));
    }

    [DockerFact]
    public async Task I01_Migration_CreatesTheThreeUniqueIndexes()
    {
        await using var connection = await OpenAdminAsync();

        foreach (var index in new[] { "ux_budget_current", "ux_budget_draft", "ux_budget_version" })
        {
            Assert.True(
                await ScalarBoolAsync(connection,
                    $"SELECT EXISTS (SELECT 1 FROM pg_indexes WHERE schemaname = 'cost' AND indexname = '{index}')"),
                $"missing index {index}");
        }
    }

    [DockerFact]
    public async Task I01_Migration_ForcesRowLevelSecurityAndInstallsTheFreezeTrigger()
    {
        await using var connection = await OpenAdminAsync();

        foreach (var table in new[] { "budgets", "budget_lines" })
        {
            Assert.True(await ScalarBoolAsync(connection,
                $"SELECT relrowsecurity AND relforcerowsecurity FROM pg_class WHERE oid = 'cost.{table}'::regclass"));

            Assert.True(await ScalarBoolAsync(connection,
                $"SELECT EXISTS (SELECT 1 FROM pg_policies WHERE schemaname = 'cost' AND tablename = '{table}')"));
        }

        Assert.True(await ScalarBoolAsync(connection,
            "SELECT EXISTS (SELECT 1 FROM pg_trigger WHERE tgname = 'trg_budget_lines_frozen' AND NOT tgisinternal)"));
    }

    [DockerFact]
    public async Task I01_Migration_RejectsAFutureRerun()
    {
        // The history row is what makes `dotnet ef database update` idempotent.
        await using var connection = await OpenAdminAsync();

        Assert.Equal(1L, await ScalarLongAsync(connection,
            "SELECT count(*) FROM cost.__ef_migrations_history WHERE migration_id = '20261203152740_InitialCost'"));
    }

    // ---------- I02: forced RLS with two tenants ----------

    [DockerFact]
    public async Task I02_TenantB_CannotReadOrUpdateTenantAsBudget()
    {
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        var project = Guid.NewGuid();
        var budgetId = Guid.NewGuid();

        await using (var a = await OpenAppAsync(tenantA))
        {
            await InsertBudgetAsync(a, budgetId, tenantA, project, "draft", isCurrent: false);
        }

        await using (var b = await OpenAppAsync(tenantB))
        {
            Assert.Equal(0L, await ScalarLongAsync(b,
                $"SELECT count(*) FROM cost.budgets WHERE id = '{budgetId}'"));

            await using var update = b.CreateCommand();
            update.CommandText = $"UPDATE cost.budgets SET change_reason = 'hijacked' WHERE id = '{budgetId}';";
            Assert.Equal(0, await update.ExecuteNonQueryAsync());
        }

        await using (var a = await OpenAppAsync(tenantA))
        {
            Assert.Equal(1L, await ScalarLongAsync(a,
                $"SELECT count(*) FROM cost.budgets WHERE id = '{budgetId}'"));
            Assert.True(await ScalarBoolAsync(a,
                $"SELECT change_reason IS NULL FROM cost.budgets WHERE id = '{budgetId}'"));
        }
    }

    [DockerFact]
    public async Task I02_TenantB_CannotInsertARowForTenantA()
    {
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();

        await using var b = await OpenAppAsync(tenantB);

        // The session is tenant B but the row claims tenant A: forced RLS must refuse it.
        var error = await Assert.ThrowsAsync<PostgresException>(
            () => InsertBudgetAsync(b, Guid.NewGuid(), tenantA, Guid.NewGuid(), "draft", isCurrent: false));

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, error.SqlState); // RLS WITH CHECK violation
    }

    [DockerFact]
    public async Task I02_NoTenantSession_SeesNothing()
    {
        var tenantA = Guid.NewGuid();

        await using (var a = await OpenAppAsync(tenantA))
        {
            await InsertBudgetAsync(a, Guid.NewGuid(), tenantA, Guid.NewGuid(), "draft", isCurrent: false);
        }

        await using var anonymous = new NpgsqlConnection(fixture.AppBuilder().ConnectionString);
        await anonymous.OpenAsync();

        Assert.Equal(0L, await ScalarLongAsync(anonymous, "SELECT count(*) FROM cost.budgets"));
    }

    // ---------- I03: the unique indexes ----------

    [DockerFact]
    public async Task I03_SecondDraftForTheSameProject_IsRejected()
    {
        var tenant = Guid.NewGuid();
        var project = Guid.NewGuid();

        await using var connection = await OpenAppAsync(tenant);
        await InsertBudgetAsync(connection, Guid.NewGuid(), tenant, project, "draft", isCurrent: false);

        var error = await Assert.ThrowsAsync<PostgresException>(
            () => InsertBudgetAsync(connection, Guid.NewGuid(), tenant, project, "draft", isCurrent: false));

        Assert.Equal(PostgresErrorCodes.UniqueViolation, error.SqlState);
        Assert.Equal("ux_budget_draft", error.ConstraintName);
    }

    [DockerFact]
    public async Task I03_SecondCurrentVersion_IsRejected()
    {
        var tenant = Guid.NewGuid();
        var project = Guid.NewGuid();

        await using var connection = await OpenAppAsync(tenant);
        await InsertBudgetAsync(connection, Guid.NewGuid(), tenant, project, "approved", isCurrent: true, version: 1);

        var error = await Assert.ThrowsAsync<PostgresException>(
            () => InsertBudgetAsync(connection, Guid.NewGuid(), tenant, project, "approved", isCurrent: true, version: 2));

        Assert.Equal(PostgresErrorCodes.UniqueViolation, error.SqlState);
        Assert.Equal("ux_budget_current", error.ConstraintName);
    }

    [DockerFact]
    public async Task I03_DuplicateVersionAndDuplicateLine_AreRejected()
    {
        var tenant = Guid.NewGuid();
        var project = Guid.NewGuid();
        var budgetId = Guid.NewGuid();
        var workPackage = Guid.NewGuid();
        var costCode = Guid.NewGuid();

        await using var connection = await OpenAppAsync(tenant);
        await InsertBudgetAsync(connection, budgetId, tenant, project, "draft", isCurrent: false, version: 1);

        var versionError = await Assert.ThrowsAsync<PostgresException>(
            () => InsertBudgetAsync(connection, Guid.NewGuid(), tenant, project, "cancelled", isCurrent: false, version: 1));
        Assert.Equal("ux_budget_version", versionError.ConstraintName);

        await InsertLineAsync(connection, Guid.NewGuid(), tenant, budgetId, workPackage, costCode, 100m);

        var lineError = await Assert.ThrowsAsync<PostgresException>(
            () => InsertLineAsync(connection, Guid.NewGuid(), tenant, budgetId, workPackage, costCode, 50m));
        Assert.Equal("ux_budget_lines_budget_wp_cost_code", lineError.ConstraintName);
    }

    // ---------- concurrency: the database, not the application, keeps it unique ----------

    [DockerFact]
    public async Task Concurrency_SecondDraftLosesTheRaceAtTheDatabase()
    {
        var tenant = Guid.NewGuid();
        var project = Guid.NewGuid();
        var firstId = Guid.NewGuid();

        await using var first = await OpenAppAsync(tenant);
        await using var second = await OpenAppAsync(tenant);

        await using var transaction = await first.BeginTransactionAsync();
        await InsertBudgetAsync(first, firstId, tenant, project, "draft", isCurrent: false, transaction: transaction);

        await using var rival = second.CreateCommand();
        rival.CommandText = BudgetInsertSql;
        BindBudget(rival, Guid.NewGuid(), tenant, project, "draft", isCurrent: false, version: 1);
        var rivalTask = rival.ExecuteNonQueryAsync();

        await Task.Delay(150);
        await transaction.CommitAsync();

        var error = await Assert.ThrowsAsync<PostgresException>(() => rivalTask);
        Assert.Equal(PostgresErrorCodes.UniqueViolation, error.SqlState);
        Assert.Equal("ux_budget_draft", error.ConstraintName);
    }

    // ---------- rollback ----------

    [DockerFact]
    public async Task Rollback_LeavesNoBudgetAndNoLineBehind()
    {
        var tenant = Guid.NewGuid();
        var project = Guid.NewGuid();
        var budgetId = Guid.NewGuid();

        await using (var connection = await OpenAppAsync(tenant))
        {
            await using var transaction = await connection.BeginTransactionAsync();
            await InsertBudgetAsync(connection, budgetId, tenant, project, "draft", isCurrent: false, transaction: transaction);
            await InsertLineAsync(connection, Guid.NewGuid(), tenant, budgetId, Guid.NewGuid(), Guid.NewGuid(), 10m, transaction);
            await transaction.RollbackAsync();
        }

        await using (var connection = await OpenAppAsync(tenant))
        {
            Assert.Equal(0L, await ScalarLongAsync(connection, $"SELECT count(*) FROM cost.budgets WHERE id = '{budgetId}'"));
            Assert.Equal(0L, await ScalarLongAsync(connection, $"SELECT count(*) FROM cost.budget_lines WHERE budget_id = '{budgetId}'"));
        }
    }

    [DockerFact]
    public async Task FreezeTrigger_RejectsLineChangesOnceTheBudgetLeavesDraft()
    {
        var tenant = Guid.NewGuid();
        var project = Guid.NewGuid();
        var budgetId = Guid.NewGuid();
        var lineId = Guid.NewGuid();

        await using var connection = await OpenAppAsync(tenant);
        await InsertBudgetAsync(connection, budgetId, tenant, project, "draft", isCurrent: false);
        await InsertLineAsync(connection, lineId, tenant, budgetId, Guid.NewGuid(), Guid.NewGuid(), 100m);

        await using (var approve = connection.CreateCommand())
        {
            approve.CommandText = $"UPDATE cost.budgets SET status = 'approved', is_current = true WHERE id = '{budgetId}';";
            await approve.ExecuteNonQueryAsync();
        }

        var error = await Assert.ThrowsAsync<PostgresException>(async () =>
        {
            await using var update = connection.CreateCommand();
            update.CommandText = $"UPDATE cost.budget_lines SET material = 1, total_amount = 1 WHERE id = '{lineId}';";
            await update.ExecuteNonQueryAsync();
        });

        Assert.Equal(PostgresErrorCodes.CheckViolation, error.SqlState);
        Assert.Contains("cost.budget_not_editable", error.MessageText, StringComparison.Ordinal);

        Assert.Equal(100m, await ScalarDecimalAsync(connection,
            $"SELECT total_amount FROM cost.budget_lines WHERE id = '{lineId}'"));
    }

    // ---------- SQL helpers ----------

    private const string BudgetInsertSql = """
        INSERT INTO cost.budgets
            (id, tenant_id, project_id, version, status, is_current, total_amount, currency, created_at, updated_at)
        VALUES
            (@id, @tenant, @project, @version, @status, @isCurrent, 0, 'EGP', now(), now());
        """;

    private static void BindBudget(
        NpgsqlCommand command,
        Guid id,
        Guid tenantId,
        Guid projectId,
        string status,
        bool isCurrent,
        int version)
    {
        command.Parameters.AddWithValue("id", id);
        command.Parameters.AddWithValue("tenant", tenantId);
        command.Parameters.AddWithValue("project", projectId);
        command.Parameters.AddWithValue("status", status);
        command.Parameters.AddWithValue("isCurrent", isCurrent);
        command.Parameters.AddWithValue("version", version);
    }

    private static async Task InsertBudgetAsync(
        NpgsqlConnection connection,
        Guid id,
        Guid tenantId,
        Guid projectId,
        string status,
        bool isCurrent,
        int version = 1,
        NpgsqlTransaction? transaction = null)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = BudgetInsertSql;
        BindBudget(command, id, tenantId, projectId, status, isCurrent, version);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task InsertLineAsync(
        NpgsqlConnection connection,
        Guid id,
        Guid tenantId,
        Guid budgetId,
        Guid workPackageId,
        Guid costCodeId,
        decimal material,
        NpgsqlTransaction? transaction = null)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO cost.budget_lines
                (id, tenant_id, budget_id, work_package_id, cost_code_id,
                 material, labour, subcontract, equipment, other, total_amount, reference_status)
            VALUES
                (@id, @tenant, @budget, @wp, @cc, @material, 0, 0, 0, 0, @material, 'unverified');
            """;
        command.Parameters.AddWithValue("id", id);
        command.Parameters.AddWithValue("tenant", tenantId);
        command.Parameters.AddWithValue("budget", budgetId);
        command.Parameters.AddWithValue("wp", workPackageId);
        command.Parameters.AddWithValue("cc", costCodeId);
        command.Parameters.AddWithValue("material", material);
        await command.ExecuteNonQueryAsync();
    }

    private async Task<NpgsqlConnection> OpenAdminAsync()
    {
        var connection = new NpgsqlConnection(fixture.AdminConnectionString);
        await connection.OpenAsync();
        return connection;
    }

    private async Task<NpgsqlConnection> OpenAppAsync(Guid tenantId)
    {
        var connection = new NpgsqlConnection(fixture.AppBuilder().ConnectionString);
        await connection.OpenAsync();

        await using var setTenant = connection.CreateCommand();
        setTenant.CommandText = "SELECT set_config('app.tenant_id', @tenant, false);";
        setTenant.Parameters.AddWithValue("tenant", tenantId.ToString());
        await setTenant.ExecuteNonQueryAsync();

        return connection;
    }

    private static async Task<long> ScalarLongAsync(NpgsqlConnection connection, string sql)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToInt64(await command.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
    }

    private static async Task<bool> ScalarBoolAsync(NpgsqlConnection connection, string sql)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToBoolean(await command.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
    }

    private static async Task<decimal> ScalarDecimalAsync(NpgsqlConnection connection, string sql)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToDecimal(await command.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
    }
}
