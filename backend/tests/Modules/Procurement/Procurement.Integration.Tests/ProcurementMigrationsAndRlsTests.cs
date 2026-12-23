using Npgsql;
using Xunit;

namespace Construction.Procurement.Integration.Tests;

public sealed class ProcurementMigrationsAndRlsTests(ProcurementPostgresFixture fixture)
    : IClassFixture<ProcurementPostgresFixture>
{
    private static readonly Guid TenantA = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid TenantB = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");

    [Fact]
    public async Task Migrations_CreateNewTablesColumnsConstraintsAndEnableForcedRls()
    {
        if (!fixture.Enabled) return;
        await using var conn = await fixture.OpenAdminAsync();

        foreach (var table in new[] { "return_notes", "return_note_lines", "purchase_order_line_balances" })
        {
            await using var exists = conn.CreateCommand();
            exists.CommandText = """
                SELECT c.relrowsecurity, c.relforcerowsecurity
                FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
                WHERE n.nspname = 'procurement' AND c.relname = @table;
                """;
            exists.Parameters.AddWithValue("table", table);
            await using var reader = await exists.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync(), $"procurement.{table} must exist");
            Assert.True(reader.GetBoolean(0), $"procurement.{table} must enable RLS");
            Assert.True(reader.GetBoolean(1), $"procurement.{table} must force RLS");
        }

        string[] invoiceColumns =
        [
            "document_type", "original_invoice_id", "tax_code", "withholding_rate_pct",
            "withholding_amount", "stamp_amount", "variance_accepted_by", "variance_accepted_at",
            "variance_acceptance_note", "dispute_resolution_note", "dispute_resolved_by", "dispute_resolved_at"
        ];
        foreach (var column in invoiceColumns)
        {
            await using var check = conn.CreateCommand();
            check.CommandText = """
                SELECT count(*) FROM information_schema.columns
                WHERE table_schema = 'procurement' AND table_name = 'supplier_invoices' AND column_name = @column;
                """;
            check.Parameters.AddWithValue("column", column);
            Assert.Equal(1L, (long)(await check.ExecuteScalarAsync())!);
        }

        await using var key = conn.CreateCommand();
        key.CommandText = """
            SELECT string_agg(a.attname, ',' ORDER BY k.ordinality)
            FROM pg_index i
            JOIN pg_class c ON c.oid = i.indrelid
            JOIN pg_namespace n ON n.oid = c.relnamespace
            JOIN LATERAL unnest(i.indkey) WITH ORDINALITY AS k(attnum, ordinality) ON true
            JOIN pg_attribute a ON a.attrelid = c.oid AND a.attnum = k.attnum
            WHERE n.nspname = 'procurement' AND c.relname = 'purchase_order_line_balances' AND i.indisprimary;
            """;
        Assert.Equal("tenant_id,purchase_order_id,line_no", (string)(await key.ExecuteScalarAsync())!);
    }

    [Fact]
    public async Task Rls_ReturnNotesAndLines_IsolateTenantsAndRejectCrossTenantWrites()
    {
        if (!fixture.Enabled) return;

        var noteA = Guid.NewGuid();
        var noteB = Guid.NewGuid();
        var grnA = Guid.NewGuid();
        var grnB = Guid.NewGuid();
        var lineA = Guid.NewGuid();
        var lineB = Guid.NewGuid();

        // Seed rows with FK triggers off so the RLS test focuses on tenant isolation.
        await using (var admin = await fixture.OpenAdminAsync())
        await using (var tx = await admin.BeginTransactionAsync())
        {
            await using var seed = admin.CreateCommand();
            seed.Transaction = tx;
            seed.CommandText = """
                SET LOCAL session_replication_role = replica;
                INSERT INTO procurement.return_notes
                    (id, tenant_id, return_number, project_id, purchase_order_id, goods_receipt_id, supplier_id, status,
                     return_date, reason, total_amount, created_at, created_by, updated_at)
                VALUES
                    (@noteA, @tenantA, 'RTN-A', @projectA, @poA, @grnA, @supplierA, 'posted', '2026-12-18', 'damaged', 100, now(), @actor, now()),
                    (@noteB, @tenantB, 'RTN-B', @projectB, @poB, @grnB, @supplierB, 'posted', '2026-12-18', 'wrong item', 200, now(), @actor, now());
                INSERT INTO procurement.return_note_lines
                    (id, tenant_id, return_note_id, line_no, goods_receipt_line_id, purchase_order_line_id,
                     purchase_order_line_no, quantity, unit_code, unit_price, line_amount)
                VALUES
                    (@lineA, @tenantA, @noteA, 1, @grnLineA, @poLineA, 1, 1, 'BAG', 100, 100),
                    (@lineB, @tenantB, @noteB, 1, @grnLineB, @poLineB, 1, 2, 'BAG', 100, 200);
                """;
            seed.Parameters.AddWithValue("noteA", noteA);
            seed.Parameters.AddWithValue("noteB", noteB);
            seed.Parameters.AddWithValue("tenantA", TenantA);
            seed.Parameters.AddWithValue("tenantB", TenantB);
            seed.Parameters.AddWithValue("projectA", Guid.NewGuid());
            seed.Parameters.AddWithValue("projectB", Guid.NewGuid());
            seed.Parameters.AddWithValue("poA", Guid.NewGuid());
            seed.Parameters.AddWithValue("poB", Guid.NewGuid());
            seed.Parameters.AddWithValue("grnA", grnA);
            seed.Parameters.AddWithValue("grnB", grnB);
            seed.Parameters.AddWithValue("supplierA", Guid.NewGuid());
            seed.Parameters.AddWithValue("supplierB", Guid.NewGuid());
            seed.Parameters.AddWithValue("actor", Guid.NewGuid());
            seed.Parameters.AddWithValue("lineA", lineA);
            seed.Parameters.AddWithValue("lineB", lineB);
            seed.Parameters.AddWithValue("grnLineA", Guid.NewGuid());
            seed.Parameters.AddWithValue("grnLineB", Guid.NewGuid());
            seed.Parameters.AddWithValue("poLineA", Guid.NewGuid());
            seed.Parameters.AddWithValue("poLineB", Guid.NewGuid());
            await seed.ExecuteNonQueryAsync();
            await tx.CommitAsync();
        }

        await using (var appA = await fixture.OpenAppAsync(TenantA.ToString()))
        {
            await using var read = appA.CreateCommand();
            read.CommandText = """
                SELECT
                    (SELECT count(*) FROM procurement.return_notes),
                    (SELECT count(*) FROM procurement.return_note_lines),
                    (SELECT count(*) FROM procurement.return_notes WHERE id = @noteB);
                """;
            read.Parameters.AddWithValue("noteB", noteB);
            await using var reader = await read.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            Assert.Equal(1L, reader.GetInt64(0));
            Assert.Equal(1L, reader.GetInt64(1));
            Assert.Equal(0L, reader.GetInt64(2));
        }

        await using (var appB = await fixture.OpenAppAsync(TenantB.ToString()))
        {
            await using var read = appB.CreateCommand();
            read.CommandText = "SELECT count(*) FROM procurement.return_notes WHERE id = @noteB;";
            read.Parameters.AddWithValue("noteB", noteB);
            Assert.Equal(1L, (long)(await read.ExecuteScalarAsync())!);

            await using var update = appB.CreateCommand();
            update.CommandText = "UPDATE procurement.return_notes SET reason = 'hacked' WHERE id = @noteA;";
            update.Parameters.AddWithValue("noteA", noteA);
            Assert.Equal(0, await update.ExecuteNonQueryAsync());

            await using var insert = appB.CreateCommand();
            insert.CommandText = """
                INSERT INTO procurement.return_notes
                    (id, tenant_id, return_number, project_id, purchase_order_id, goods_receipt_id, supplier_id, status,
                     return_date, reason, total_amount, created_at, created_by, updated_at)
                VALUES
                    (@id, @tenantA, NULL, @project, @po, @grn, @supplier, 'draft', '2026-12-18', 'x', 0, now(), @actor, now());
                """;
            insert.Parameters.AddWithValue("id", Guid.NewGuid());
            insert.Parameters.AddWithValue("tenantA", TenantA);
            insert.Parameters.AddWithValue("project", Guid.NewGuid());
            insert.Parameters.AddWithValue("po", Guid.NewGuid());
            insert.Parameters.AddWithValue("grn", Guid.NewGuid());
            insert.Parameters.AddWithValue("supplier", Guid.NewGuid());
            insert.Parameters.AddWithValue("actor", Guid.NewGuid());
            var ex = await Assert.ThrowsAsync<PostgresException>(() => insert.ExecuteNonQueryAsync());
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, ex.SqlState);
        }

        await using var noTenant = await fixture.OpenAppAsync();
        await using var none = noTenant.CreateCommand();
        none.CommandText = "SELECT count(*) FROM procurement.return_notes;";
        Assert.Equal(0L, (long)(await none.ExecuteScalarAsync())!);
    }
}
