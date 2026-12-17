using System.Text.Json;
using Npgsql;

namespace Construction.Tenant.Isolation.Tests.Seed;

internal sealed record ContractsSeedResult(
    Guid ContractId,
    Guid ContractVersionId,
    Guid BoqItemId,
    Guid BoqImportBatchId);

internal static class ContractsTenantSeeder
{
    public static async Task<ContractsSeedResult> SeedAsync(
        TenantIsolationFixture fixture,
        Guid tenantId,
        Guid actorId,
        Guid projectId,
        Guid partyId,
        Guid sourceFileId,
        string marker,
        CancellationToken ct = default)
    {
        var contractId = Guid.NewGuid();
        var versionId = Guid.NewGuid();
        var boqItemId = Guid.NewGuid();
        var boqImportBatchId = Guid.NewGuid();
        var contractNumber = $"CT-{marker[..Math.Min(marker.Length, 8)]}";
        var optionsJson = JsonSerializer.Serialize(new Dictionary<string, string>
        {
            ["contractId"] = contractId.ToString("D")
        });

        await using var conn = await fixture.OpenAdminConnectionAsync(ct).ConfigureAwait(false);
        await using var tx = await conn.BeginTransactionAsync(ct).ConfigureAwait(false);

        await using (var setTenant = new NpgsqlCommand("SELECT set_config('app.tenant_id', @tid, true);", conn, tx))
        {
            setTenant.Parameters.AddWithValue("tid", tenantId.ToString("D"));
            await setTenant.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        await using (var cmd = new NpgsqlCommand("""
            INSERT INTO platform.import_batches
                (id, tenant_id, number, import_type, mode, status, verification_status, project_id, source_file_id,
                 options, rows_total, rows_ok, rows_error, rows_warning, rows_committed, created_by, created_at, updated_at)
            VALUES
                (@batchId, @tid, @impNumber, 'contracts.boq', 'skip_errors', 'preview_ready', 'unverified', @pid, @fileId,
                 @options::jsonb, 1, 1, 0, 0, 0, @actor, now(), now());
            """, conn, tx))
        {
            cmd.Parameters.AddWithValue("batchId", boqImportBatchId);
            cmd.Parameters.AddWithValue("tid", tenantId);
            cmd.Parameters.AddWithValue("impNumber", $"IMP-BOQ-{marker[..Math.Min(marker.Length, 8)]}");
            cmd.Parameters.AddWithValue("pid", projectId);
            cmd.Parameters.AddWithValue("fileId", sourceFileId);
            cmd.Parameters.AddWithValue("options", optionsJson);
            cmd.Parameters.AddWithValue("actor", actorId);
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        await using (var cmd = new NpgsqlCommand("""
            INSERT INTO contracts.contracts
                (id, tenant_id, project_id, contract_number, client_party_id, title, contract_type, status,
                 current_version_id, currency, original_contract_value, current_contract_value, import_batch_id,
                 created_at, created_by, updated_at, updated_by)
            VALUES
                (@id, @tid, @pid, @num, @party, @title, 'measure', 'draft',
                 NULL, 'EGP', 100000.0000, 100000.0000, @batchId,
                 now(), @actor, now(), @actor);
            """, conn, tx))
        {
            cmd.Parameters.AddWithValue("id", contractId);
            cmd.Parameters.AddWithValue("tid", tenantId);
            cmd.Parameters.AddWithValue("pid", projectId);
            cmd.Parameters.AddWithValue("num", contractNumber);
            cmd.Parameters.AddWithValue("party", partyId);
            cmd.Parameters.AddWithValue("title", $"Contract {marker}");
            cmd.Parameters.AddWithValue("batchId", boqImportBatchId);
            cmd.Parameters.AddWithValue("actor", actorId);
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        await using (var cmd = new NpgsqlCommand("""
            INSERT INTO contracts.contract_versions
                (id, tenant_id, contract_id, version, is_current, status, contract_value,
                 start_date, completion_date, defects_liability_months, payment_terms_days,
                 advance_pct, advance_recovery_pct, retention_pct, vat_tax_code_id, vat_rate_pct,
                 certificate_rounding_scale, vo_cumulative_alert_pct, created_at, created_by, updated_at, updated_by)
            VALUES
                (@id, @tid, @cid, 1, false, 'draft', 100000.0000,
                 DATE '2026-01-01', DATE '2026-12-31', 12, 30,
                 0.00, 10.00, 5.00, '00000000-0000-0000-0000-000000000000'::uuid, 14.00,
                 0, 10.00, now(), @actor, now(), @actor);
            """, conn, tx))
        {
            cmd.Parameters.AddWithValue("id", versionId);
            cmd.Parameters.AddWithValue("tid", tenantId);
            cmd.Parameters.AddWithValue("cid", contractId);
            cmd.Parameters.AddWithValue("actor", actorId);
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        await using (var cmd = new NpgsqlCommand("""
            INSERT INTO contracts.boq_items
                (id, tenant_id, contract_id, parent_id, item_no, kind, description_ar, description_en,
                 unit_code, original_qty, current_qty, original_rate, current_rate, original_amount, current_amount,
                 work_package_id, sort_order, import_batch_id, created_at, created_by, updated_at, updated_by, is_deleted)
            VALUES
                (@id, @tid, @cid, NULL, '1.1', 'item', 'بند', @desc,
                 'm3', 100.0000, 100.0000, 1000.0000, 1000.0000, 100000.0000, 100000.0000,
                 NULL, 10, @batchId, now(), @actor, now(), @actor, false);
            """, conn, tx))
        {
            cmd.Parameters.AddWithValue("id", boqItemId);
            cmd.Parameters.AddWithValue("tid", tenantId);
            cmd.Parameters.AddWithValue("cid", contractId);
            cmd.Parameters.AddWithValue("desc", $"BOQ Item {marker}");
            cmd.Parameters.AddWithValue("batchId", boqImportBatchId);
            cmd.Parameters.AddWithValue("actor", actorId);
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        await tx.CommitAsync(ct).ConfigureAwait(false);
        return new ContractsSeedResult(contractId, versionId, boqItemId, boqImportBatchId);
    }
}
