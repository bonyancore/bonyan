using System.Text.Json;
using Npgsql;

namespace Construction.Tenant.Isolation.Tests.Seed;

internal sealed record ContractsSeedResult(
    Guid ContractId,
    Guid ContractVersionId,
    Guid BoqItemId,
    Guid BoqImportBatchId,
    Guid MeasurementSheetId,
    Guid PaymentApplicationId,
    Guid CertificateId,
    Guid VariationId,
    Guid GuaranteeId);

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
        var measurementSheetId = Guid.NewGuid();
        var measurementLineId = Guid.NewGuid();
        var paymentApplicationId = Guid.NewGuid();
        var paymentApplicationLineId = Guid.NewGuid();
        var certificateId = Guid.NewGuid();
        var variationId = Guid.NewGuid();
        var guaranteeId = Guid.NewGuid();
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

        await using (var cmd = new NpgsqlCommand("""
            INSERT INTO contracts.measurement_sheets
                (id, tenant_id, contract_id, sheet_number, period_no, period_start, period_end,
                 status, verified_by, verified_at, locked_by_application_id, row_version,
                 created_at, created_by, updated_at, updated_by)
            VALUES
                (@id, @tid, @cid, @num, 1, DATE '2026-01-01', DATE '2026-01-31',
                 'locked', @actor, now(), @appId, 1,
                 now(), @actor, now(), @actor);
            """, conn, tx))
        {
            cmd.Parameters.AddWithValue("id", measurementSheetId);
            cmd.Parameters.AddWithValue("tid", tenantId);
            cmd.Parameters.AddWithValue("cid", contractId);
            cmd.Parameters.AddWithValue("num", $"MS-{marker[..Math.Min(marker.Length, 8)]}");
            cmd.Parameters.AddWithValue("actor", actorId);
            cmd.Parameters.AddWithValue("appId", paymentApplicationId);
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        await using (var cmd = new NpgsqlCommand("""
            INSERT INTO contracts.measurement_lines
                (id, tenant_id, sheet_id, boq_item_id, previous_qty, current_qty, cumulative_qty,
                 unit_code, is_correction, is_verified, over_boq, row_version)
            VALUES
                (@id, @tid, @sid, @bid, 0.0000, 10.0000, 10.0000,
                 'M3', false, true, false, 1);
            """, conn, tx))
        {
            cmd.Parameters.AddWithValue("id", measurementLineId);
            cmd.Parameters.AddWithValue("tid", tenantId);
            cmd.Parameters.AddWithValue("sid", measurementSheetId);
            cmd.Parameters.AddWithValue("bid", boqItemId);
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        await using (var cmd = new NpgsqlCommand("""
            INSERT INTO contracts.payment_applications
                (id, tenant_id, contract_id, project_id, application_number, revision_no, period_no,
                 measurement_sheet_id, period_start, period_end, status, currency,
                 period_work_total, variation_total, gross_amount, advance_recovery_amount, retention_amount,
                 deductions_total, net_amount, vat_rate_pct, vat_amount, payable_amount,
                 cumulative_work_to_date, previous_certified_gross,
                 calc_formula_version, calc_inputs_json, calc_at, prepared_by,
                 is_over_boq_acknowledged, row_version, created_at, created_by, updated_at, updated_by)
            VALUES
                (@id, @tid, @cid, @pid, @num, 0, 1,
                 @sid, DATE '2026-01-01', DATE '2026-01-31', 'certified', 'EGP',
                 10000.0000, 0.0000, 10000.0000, 0.0000, 500.0000,
                 0.0000, 9500.0000, 14.0000, 1330.0000, 10830.0000,
                 10000.0000, 0.0000,
                 'CC-CERT-1', '{}'::jsonb, now(), @actor,
                 false, 1, now(), @actor, now(), @actor);
            """, conn, tx))
        {
            cmd.Parameters.AddWithValue("id", paymentApplicationId);
            cmd.Parameters.AddWithValue("tid", tenantId);
            cmd.Parameters.AddWithValue("cid", contractId);
            cmd.Parameters.AddWithValue("pid", projectId);
            cmd.Parameters.AddWithValue("num", $"PA-{marker[..Math.Min(marker.Length, 8)]}");
            cmd.Parameters.AddWithValue("sid", measurementSheetId);
            cmd.Parameters.AddWithValue("actor", actorId);
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        await using (var cmd = new NpgsqlCommand("""
            INSERT INTO contracts.payment_application_lines
                (id, tenant_id, application_id, boq_item_id, work_package_id, rate, unit_code,
                 previous_qty, current_qty, cumulative_qty, previous_amount, current_amount, cumulative_amount,
                 boq_qty, over_boq, progress_verified)
            VALUES
                (@id, @tid, @aid, @bid, @wpid, 1000.0000, 'M3',
                 0.0000, 10.0000, 10.0000, 0.0000, 10000.0000, 10000.0000,
                 100.0000, false, true);
            """, conn, tx))
        {
            cmd.Parameters.AddWithValue("id", paymentApplicationLineId);
            cmd.Parameters.AddWithValue("tid", tenantId);
            cmd.Parameters.AddWithValue("aid", paymentApplicationId);
            cmd.Parameters.AddWithValue("bid", boqItemId);
            cmd.Parameters.AddWithValue("wpid", Guid.NewGuid());
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        await using (var cmd = new NpgsqlCommand("""
            INSERT INTO contracts.certificates
                (id, tenant_id, application_id, contract_id, project_id, certificate_number,
                 certified_date, received_date, due_date,
                 certified_work_total, certified_variation_total, certified_gross,
                 certified_advance_recovery, certified_retention, certified_deductions,
                 certified_net, certified_vat, certified_payable,
                 difference_gross, difference_payable, recorded_by)
            VALUES
                (@id, @tid, @aid, @cid, @pid, @num,
                 DATE '2026-02-05', DATE '2026-02-06', DATE '2026-03-07',
                 10000.0000, 0.0000, 10000.0000,
                 0.0000, 500.0000, 0.0000,
                 9500.0000, 1330.0000, 10830.0000,
                 0.0000, 0.0000, @actor);
            """, conn, tx))
        {
            cmd.Parameters.AddWithValue("id", certificateId);
            cmd.Parameters.AddWithValue("tid", tenantId);
            cmd.Parameters.AddWithValue("aid", paymentApplicationId);
            cmd.Parameters.AddWithValue("cid", contractId);
            cmd.Parameters.AddWithValue("pid", projectId);
            cmd.Parameters.AddWithValue("num", $"CRT-{marker[..Math.Min(marker.Length, 8)]}");
            cmd.Parameters.AddWithValue("actor", actorId);
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        await using (var cmd = new NpgsqlCommand("""
            INSERT INTO contracts.variation_orders
                (id, tenant_id, variation_number, contract_id, project_id, title, variation_type, status,
                 estimated_amount, approved_amount, currency, created_at, created_by, updated_at, updated_by)
            VALUES
                (@id, @tid, @num, @cid, @pid, @title, 'addition', 'approved',
                 1000.0000, 1000.0000, 'EGP', now(), @actor, now(), @actor);
            """, conn, tx))
        {
            cmd.Parameters.AddWithValue("id", variationId);
            cmd.Parameters.AddWithValue("tid", tenantId);
            cmd.Parameters.AddWithValue("num", $"VO-{marker[..Math.Min(marker.Length, 8)]}");
            cmd.Parameters.AddWithValue("cid", contractId);
            cmd.Parameters.AddWithValue("pid", projectId);
            cmd.Parameters.AddWithValue("title", $"Variation {marker}");
            cmd.Parameters.AddWithValue("actor", actorId);
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        await using (var cmd = new NpgsqlCommand("""
            INSERT INTO contracts.guarantees
                (id, tenant_id, guarantee_number, contract_id, project_id, guarantee_type,
                 bank_party_id, bank_ref, amount, currency, issue_date, expiry_date, status,
                 reduces_with_advance, current_amount, created_at, created_by, updated_at, updated_by)
            VALUES
                (@id, @tid, @num, @cid, @pid, 'performance',
                 @party, @ref, 10000.0000, 'EGP', DATE '2026-01-01', DATE '2026-12-31', 'active',
                 false, 10000.0000, now(), @actor, now(), @actor);
            """, conn, tx))
        {
            cmd.Parameters.AddWithValue("id", guaranteeId);
            cmd.Parameters.AddWithValue("tid", tenantId);
            cmd.Parameters.AddWithValue("num", $"GUA-{marker[..Math.Min(marker.Length, 8)]}");
            cmd.Parameters.AddWithValue("cid", contractId);
            cmd.Parameters.AddWithValue("pid", projectId);
            cmd.Parameters.AddWithValue("party", partyId);
            cmd.Parameters.AddWithValue("ref", $"BANK-{marker}");
            cmd.Parameters.AddWithValue("actor", actorId);
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        await tx.CommitAsync(ct).ConfigureAwait(false);
        return new ContractsSeedResult(
            contractId, versionId, boqItemId, boqImportBatchId,
            measurementSheetId, paymentApplicationId, certificateId, variationId, guaranteeId);
    }
}
