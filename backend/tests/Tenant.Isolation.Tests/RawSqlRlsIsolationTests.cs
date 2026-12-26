using System.Text.RegularExpressions;
using Construction.Cash.Infrastructure.Persistence;
using Construction.Core.Core.Application.Ports;
using Construction.Core.Infrastructure.Persistence;
using Construction.Cost.Infrastructure.Persistence;
using Construction.Docs.Infrastructure.Persistence;
using Construction.Kernel.Persistence;
using Construction.Kernel.Tenancy;
using Construction.Planning.Infrastructure.Persistence;
using Construction.Platform.Infrastructure.Persistence;
using Construction.Procurement.Infrastructure.Persistence;
using Construction.Reporting.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;
using Xunit.Abstractions;

namespace Construction.Tenant.Isolation.Tests;

[Collection(TenantIsolationTestGroup.Name)]
public sealed partial class RawSqlRlsIsolationTests(
    TenantIsolationFixture fixture,
    ITestOutputHelper output)
{
    private static readonly string[] ActiveModuleSchemas =
    [
        "cash", "contracts", "core", "cost", "docs", "planning", "platform", "procurement", "reporting"
    ];

    private static readonly string[] RequiredBehaviorallySeededTables =
    [
        "platform.users",
        "platform.roles",
        "platform.user_roles",
        "platform.role_permissions",
        "platform.role_limits",
        "platform.tenant_module_entitlements",
        "platform.audit_log",
        "core.projects",
        "planning.daily_reports",
        "procurement.purchase_requests",
        "cost.cost_periods",
        "cash.receivables",
        "docs.documents",
        "reporting.rm_project",
        "platform.plan_downgrade_reviews",
        "procurement.payment_batches",
        "procurement.payments",
        "procurement.payment_allocations",
        "core.trade_default_activities",
        "platform.job_runs",
        "platform.import_batches",
        "platform.import_rows",
        "platform.import_row_errors",
        "platform.user_invitations"
    ];

    private static readonly HashSet<string> AllowedGlobalSystemReadTables = new(StringComparer.OrdinalIgnoreCase)
    {
        // Spec 01 / 20261121130000_AddNotifications.cs: global system notification templates use tenant_id IS NULL (SELECT-only).
        "platform.notification_templates"
    };

    private sealed record TenantTableColumnInfo(
        string FullTable,
        string UdtName,
        bool IsNullable);

    private sealed record PolicyRow(
        string PolicyName,
        string Permissive,
        string Cmd,
        string[] Roles,
        string? Qual,
        string? WithCheck);

    [TenantIsolationFact]
    public async Task Metadata_And_EffectiveRole_Verify_Rls_Enabled_Forced_And_FailClosed_Policies()
    {
        await using var admin = await fixture.OpenAdminConnectionAsync();

        // 1. Compute effective role memberships for 'app' using PostgreSQL's authoritative pg_has_role(..., 'USAGE')
        // (respects PostgreSQL 16+/17 inherit_option & rolinherit) and verify neither 'app' nor any inherited role
        // has SUPERUSER or BYPASSRLS.
        var effectiveRoles = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "public" };
        await using (var roleCmd = new NpgsqlCommand(
            """
            SELECT r.rolname, r.rolsuper, r.rolbypassrls
            FROM pg_roles r
            WHERE pg_has_role('app', r.oid, 'USAGE');
            """,
            admin))
        await using (var reader = await roleCmd.ExecuteReaderAsync())
        {
            var foundApp = false;
            while (await reader.ReadAsync())
            {
                var rolName = reader.GetString(0);
                var isSuper = reader.GetBoolean(1);
                var isBypassRls = reader.GetBoolean(2);
                effectiveRoles.Add(rolName);
                if (string.Equals(rolName, "app", StringComparison.OrdinalIgnoreCase))
                {
                    foundApp = true;
                }

                Assert.False(isSuper, $"Effective role '{rolName}' for 'app' must have NOSUPERUSER.");
                Assert.False(isBypassRls, $"Effective role '{rolName}' for 'app' must have NOBYPASSRLS.");
            }

            Assert.True(foundApp, "Role 'app' does not exist.");
        }

        // 2. Discover all base tables with tenant_id across the 8 active schemas, including column type & nullability.
        var discoveredColumns = await DiscoverTenantTableColumnsAsync(admin);
        var discoveredTables = discoveredColumns.Select(c => c.FullTable).ToList();
        output.WriteLine($"Discovered {discoveredTables.Count} tenant_id base tables across 8 module schemas.");
        Assert.NotEmpty(discoveredTables);

        // 3. Cross-check EF Core ITenantScopedEntity mappings against discovered PostgreSQL tables.
        var efTenantTables = DiscoverEfTenantScopedTables();
        var missingInDb = efTenantTables
            .Except(discoveredTables, StringComparer.OrdinalIgnoreCase)
            .OrderBy(s => s, StringComparer.Ordinal)
            .ToList();
        Assert.True(
            missingInDb.Count == 0,
            "EF ITenantScopedEntity tables missing tenant_id in PostgreSQL: " + string.Join(", ", missingInDb));

        // 4. Verify column type (uuid), NOT NULL (except explicitly permitted global-row tables),
        // ownership, ENABLE RLS, FORCE RLS, and strict canonical pg_policies for every discovered table.
        var policyFailures = new List<string>();
        foreach (var col in discoveredColumns)
        {
            var fullTable = col.FullTable;
            if (!string.Equals(col.UdtName, "uuid", StringComparison.OrdinalIgnoreCase))
            {
                policyFailures.Add($"{fullTable}: tenant_id has type '{col.UdtName}', expected 'uuid'.");
            }

            if (col.IsNullable && !AllowedGlobalSystemReadTables.Contains(fullTable))
            {
                policyFailures.Add($"{fullTable}: tenant_id is nullable, expected NOT NULL.");
            }

            var parts = fullTable.Split('.', 2);
            var schema = parts[0];
            var table = parts[1];

            await using (var tblCmd = new NpgsqlCommand(
                """
                SELECT c.relrowsecurity, c.relforcerowsecurity, pg_get_userbyid(c.relowner)
                FROM pg_class c
                JOIN pg_namespace n ON n.oid = c.relnamespace
                WHERE n.nspname = @schema AND c.relname = @table AND c.relkind IN ('r', 'p');
                """,
                admin))
            {
                tblCmd.Parameters.AddWithValue("schema", schema);
                tblCmd.Parameters.AddWithValue("table", table);
                await using var r = await tblCmd.ExecuteReaderAsync();
                Assert.True(await r.ReadAsync(), $"Table '{fullTable}' missing in pg_class.");
                var rlsEnabled = r.GetBoolean(0);
                var rlsForced = r.GetBoolean(1);
                var owner = r.GetString(2);

                if (!rlsEnabled) policyFailures.Add($"{fullTable}: relrowsecurity is FALSE.");
                if (!rlsForced) policyFailures.Add($"{fullTable}: relforcerowsecurity is FALSE.");
                if (effectiveRoles.Contains(owner))
                {
                    policyFailures.Add($"{fullTable}: owned by '{owner}' which is in app effective roles.");
                }
            }

            var policies = new List<PolicyRow>();
            await using (var polCmd = new NpgsqlCommand(
                """
                SELECT policyname, permissive, cmd, roles, qual, with_check
                FROM pg_policies
                WHERE schemaname = @schema AND tablename = @table;
                """,
                admin))
            {
                polCmd.Parameters.AddWithValue("schema", schema);
                polCmd.Parameters.AddWithValue("table", table);
                await using var r = await polCmd.ExecuteReaderAsync();
                while (await r.ReadAsync())
                {
                    var roles = r.GetFieldValue<string[]>(3);
                    if (roles.Any(effectiveRoles.Contains))
                    {
                        policies.Add(new PolicyRow(
                            r.GetString(0),
                            r.GetString(1),
                            r.GetString(2),
                            roles,
                            r.IsDBNull(4) ? null : r.GetString(4),
                            r.IsDBNull(5) ? null : r.GetString(5)));
                    }
                }
            }

            var permissive = policies
                .Where(p => string.Equals(p.Permissive, "PERMISSIVE", StringComparison.OrdinalIgnoreCase))
                .ToList();

            if (permissive.Count == 0)
            {
                policyFailures.Add($"{fullTable}: zero applicable PERMISSIVE policies for app effective roles.");
                continue;
            }

            // Fail-closed inspection of every applicable PERMISSIVE policy (OR-combined in PostgreSQL).
            // Global NULL-tenant reads (tenant_id IS NULL) are ONLY allowed on SELECT policies of explicitly
            // permitted global/system-row tables — never on INSERT, UPDATE, DELETE, or ALL write policies.
            foreach (var p in permissive)
            {
                if (p.Cmd is "ALL" or "SELECT" or "UPDATE" or "DELETE")
                {
                    var validUsing = IsCanonicalTenantPredicate(p.Qual)
                        || IsAllowedGlobalReadPredicate(fullTable, p.Cmd, p.Qual);
                    if (!validUsing)
                    {
                        policyFailures.Add($"{fullTable}.{p.PolicyName} ({p.Cmd}): non-canonical or unsafe USING '{p.Qual}'.");
                    }
                }

                if (p.Cmd is "INSERT")
                {
                    if (!IsCanonicalTenantPredicate(p.WithCheck))
                    {
                        policyFailures.Add($"{fullTable}.{p.PolicyName} (INSERT): non-canonical or unsafe WITH CHECK '{p.WithCheck}'.");
                    }
                }
                else if (p.Cmd is "ALL" or "UPDATE")
                {
                    var effectiveWithCheck = p.WithCheck ?? p.Qual;
                    if (!IsCanonicalTenantPredicate(effectiveWithCheck))
                    {
                        policyFailures.Add($"{fullTable}.{p.PolicyName} ({p.Cmd}): non-canonical or unsafe effective WITH CHECK '{effectiveWithCheck}'.");
                    }
                }
            }

            // Restrictive policies (AND-combined) must not be unconditionally false/null if present; log any anomaly.
            foreach (var rPol in policies.Where(p => !string.Equals(p.Permissive, "PERMISSIVE", StringComparison.OrdinalIgnoreCase)))
            {
                if (rPol.Qual is not null && rPol.Qual.Trim().Equals("true", StringComparison.OrdinalIgnoreCase))
                {
                    policyFailures.Add($"{fullTable}.{rPol.PolicyName}: suspicious RESTRICTIVE policy with USING=true.");
                }
            }

            // Command coverage across SELECT, INSERT, UPDATE, DELETE.
            foreach (var requiredCmd in new[] { "SELECT", "INSERT", "UPDATE", "DELETE" })
            {
                var covered = permissive.Any(p =>
                    string.Equals(p.Cmd, "ALL", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(p.Cmd, requiredCmd, StringComparison.OrdinalIgnoreCase));
                if (!covered)
                {
                    policyFailures.Add($"{fullTable}: missing applicable PERMISSIVE policy for {requiredCmd}.");
                }
            }
        }

        Assert.True(
            policyFailures.Count == 0,
            "RLS metadata/policy verification failed:\n" + string.Join("\n", policyFailures));
    }

    [TenantIsolationFact]
    public async Task AllTables_SelectSweep_And_Representative_CrudMatrix_Enforce_Tenant_Isolation()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var (tenantA, usersA) = await fixture.ProvisionTenantAsync($"rls-a-{suffix}", ["tenant_admin"], default);
        var (tenantB, usersB) = await fixture.ProvisionTenantAsync($"rls-b-{suffix}", ["tenant_admin"], default);
        var actorA = usersA["tenant_admin"];
        var actorB = usersB["tenant_admin"];

        var projectA = Guid.NewGuid();
        var projectADeletable = Guid.NewGuid();
        var projectB = Guid.NewGuid();
        var dailyReportA = Guid.NewGuid();
        var purchaseRequestA = Guid.NewGuid();
        var costPeriodA = Guid.NewGuid();
        var receivableA = Guid.NewGuid();
        var documentA = Guid.NewGuid();
        var auditLogA = Guid.NewGuid();

        // Priority 9 tables: Tenant A & Tenant B IDs
        var reviewA = Guid.NewGuid();
        var reviewB = Guid.NewGuid();
        var poA = Guid.NewGuid();
        var poB = Guid.NewGuid();
        var invA = Guid.NewGuid();
        var invB = Guid.NewGuid();
        var batchA = Guid.NewGuid();
        var batchADeletable = Guid.NewGuid();
        var batchB = Guid.NewGuid();
        var paymentA = Guid.NewGuid();
        var paymentADeletable = Guid.NewGuid();
        var paymentB = Guid.NewGuid();
        var allocA = Guid.NewGuid();
        var allocB = Guid.NewGuid();
        var jobRunA = Guid.NewGuid();
        var jobRunB = Guid.NewGuid();
        var impBatchA = Guid.NewGuid();
        var impBatchB = Guid.NewGuid();
        var impRowA = Guid.NewGuid();
        var impRowB = Guid.NewGuid();
        var impErrA = Guid.NewGuid();
        var impErrB = Guid.NewGuid();
        var userInvA = Guid.NewGuid();
        var userInvB = Guid.NewGuid();
        Guid tradeA = Guid.Empty;
        Guid tradeActivityA = Guid.Empty;
        Guid tradeActivityB = Guid.Empty;

        // Seed Core master data (units, trades, trade_default_activities) via domain ISeedService for both tenants.
        await fixture.InTenantScopeAsync(tenantA, async sp =>
        {
            var r = await sp.GetRequiredService<ISeedService>().RunAsync(actorA, ct: default);
            Assert.True(r.IsSuccess, $"Tenant A core seed failed: {r.Error.Code} {r.Error.Message}");
        });
        await fixture.InTenantScopeAsync(tenantB, async sp =>
        {
            var r = await sp.GetRequiredService<ISeedService>().RunAsync(actorB, ct: default);
            Assert.True(r.IsSuccess, $"Tenant B core seed failed: {r.Error.Code} {r.Error.Message}");
        });

        await using var admin = await fixture.OpenAdminConnectionAsync();

        try
        {
            // Resolve one seeded core.trade_default_activities row + trade_id per tenant.
            await using (var tCmd = new NpgsqlCommand(
                "SELECT id, trade_id FROM core.trade_default_activities WHERE tenant_id = @tA ORDER BY sort_order LIMIT 1;", admin))
            {
                tCmd.Parameters.AddWithValue("tA", tenantA);
                await using var r = await tCmd.ExecuteReaderAsync();
                Assert.True(await r.ReadAsync(), "Expected seeded core.trade_default_activities row for Tenant A.");
                tradeActivityA = r.GetGuid(0);
                tradeA = r.GetGuid(1);
            }

            await using (var tCmdB = new NpgsqlCommand(
                "SELECT id FROM core.trade_default_activities WHERE tenant_id = @tB ORDER BY sort_order LIMIT 1;", admin))
            {
                tCmdB.Parameters.AddWithValue("tB", tenantB);
                tradeActivityB = (Guid)(await tCmdB.ExecuteScalarAsync())!;
            }

            // Seed Tenant A representative rows + Tenant A & Tenant B rows for the 9 priority tables via admin connection.
            await using (var seedCmd = new NpgsqlCommand(
                """
                INSERT INTO platform.role_limits
                    (id, tenant_id, role_id, record_type, max_amount, is_unlimited, currency)
                SELECT
                    gen_random_uuid(), @tA, r.id, 'procurement.purchase_order', 10000, false, 'EGP'
                FROM platform.roles r
                WHERE r.tenant_id = @tA AND r.code = 'tenant_admin'
                LIMIT 1
                ON CONFLICT DO NOTHING;

                INSERT INTO core.projects
                    (id, tenant_id, code, name_ar, project_type, status, contract_currency, origin_type, created_at, updated_at)
                VALUES
                    (@pA, @tA, @pCode, 'مشروع عزل', 'commercial', 'draft', 'EGP', 'manual', now(), now()),
                    (@pDel, @tA, @pDelCode, 'مشروع حذف', 'commercial', 'draft', 'EGP', 'manual', now(), now()),
                    (@pB, @tB, @pBCode, 'مشروع عزل ب', 'commercial', 'draft', 'EGP', 'manual', now(), now());

                INSERT INTO planning.daily_reports
                    (id, tenant_id, project_id, report_no, report_date, author_id, manpower_total, work_stopped, is_late, status, created_at, updated_at)
                VALUES
                    (@drA, @tA, @pA, @drNo, DATE '2026-01-15', @actorA, 5, false, false, 'draft', now(), now());

                INSERT INTO procurement.purchase_requests
                    (id, tenant_id, project_id, status, created_at, updated_at)
                VALUES
                    (@prA, @tA, @pA, 'draft', now(), now());

                INSERT INTO cost.cost_periods
                    (id, tenant_id, project_id, year, month, status, snapshot_version, created_at, updated_at)
                VALUES
                    (@cpA, @tA, @pA, 2026, 2, 'open', 0, now(), now());

                INSERT INTO cash.receivables
                    (id, tenant_id, project_id, source_type, source_id, source_version, expected_date, amount_base, currency, probability_pct, confidence, received, created_by, updated_by)
                VALUES
                    (@recA, @tA, @pA, 'invoice', @recA, 1, CURRENT_DATE + 10, 1000.0000, 'EGP', 100, 'high', false, @actorA, @actorA);

                INSERT INTO docs.documents
                    (id, tenant_id, project_id, document_type_code, title_ar, status, created_at, updated_at)
                VALUES
                    (@docA, @tA, @pA, 'RFI', 'مستند عزل', 'uploaded', now(), now());

                INSERT INTO reporting.rm_project
                    (tenant_id, project_id, code, name_ar, status, currency, actual_pct, as_of)
                VALUES
                    (@tA, @pA, @pCode, 'مشروع عزل', 'draft', 'EGP', 0, now());

                INSERT INTO platform.audit_log
                    (id, tenant_id, at, user_id, entity_type, entity_id, action, reason, chain_seq, prev_hash, row_hash)
                SELECT
                    @audA,
                    @tA,
                    now(),
                    @actorA,
                    'project',
                    @pA,
                    'rls.seed',
                    @pCode,
                    COALESCE((SELECT MAX(chain_seq) FROM platform.audit_log WHERE tenant_id = @tA), 0) + 1,
                    (SELECT row_hash FROM platform.audit_log WHERE tenant_id = @tA ORDER BY chain_seq DESC LIMIT 1),
                    decode(repeat('ab', 32), 'hex');

                -- Priority table 1: platform.plan_downgrade_reviews (Tenant A & Tenant B)
                INSERT INTO platform.plan_downgrade_reviews
                    (id, tenant_id, current_plan_code, target_plan_code, status, reason, requested_by_operator_id, created_at, expires_at)
                VALUES
                    (@revA, @tA, 'enterprise', 'pro', 'pending_confirmation', 'rls-review-a', @actorA, now(), now() + interval '1 day'),
                    (@revB, @tB, 'enterprise', 'pro', 'pending_confirmation', 'rls-review-b', @actorB, now(), now() + interval '1 day');

                -- Priority tables 2-4: procurement.payment_batches, payments, payment_allocations (+ PO & SupplierInvoice parents)
                INSERT INTO procurement.purchase_orders
                    (id, tenant_id, po_number, project_id, supplier_id, origin, status, current_version_no, created_at, updated_at)
                VALUES
                    (@poA, @tA, @poCodeA, @pA, @actorA, 'manual', 'issued', 1, now(), now()),
                    (@poB, @tB, @poCodeB, @pB, @actorB, 'manual', 'issued', 1, now(), now());

                INSERT INTO procurement.supplier_invoices
                    (id, tenant_id, invoice_number, supplier_invoice_number, supplier_invoice_number_normalized, project_id, supplier_id, purchase_order_id, invoice_date, due_date, currency, subtotal_amount, tax_amount, deduction_amount, total_amount, printed_gross_amount, amount_paid, status, created_at, updated_at)
                VALUES
                    (@invA, @tA, @invCodeA, @invCodeA, lower(@invCodeA), @pA, @actorA, @poA, CURRENT_DATE, CURRENT_DATE + 30, 'EGP', 10000.0000, 0.0000, 0.0000, 10000.0000, 10000.0000, 0.0000, 'approved', now(), now()),
                    (@invB, @tB, @invCodeB, @invCodeB, lower(@invCodeB), @pB, @actorB, @poB, CURRENT_DATE, CURRENT_DATE + 30, 'EGP', 10000.0000, 0.0000, 0.0000, 10000.0000, 10000.0000, 0.0000, 'approved', now(), now());

                INSERT INTO procurement.payment_batches
                    (id, tenant_id, batch_number, project_id, currency, status, total_amount, created_at, updated_at)
                VALUES
                    (@batA, @tA, @batCodeA, @pA, 'EGP', 'draft', 500.0000, now(), now()),
                    (@batDel, @tA, @batDelCode, @pA, 'EGP', 'draft', 100.0000, now(), now()),
                    (@batB, @tB, @batCodeB, @pB, 'EGP', 'draft', 500.0000, now(), now());

                INSERT INTO procurement.payments
                    (id, tenant_id, payment_batch_id, payment_number, supplier_id, project_id, scheduled_date, amount, currency, method, status, created_at, updated_at)
                VALUES
                    (@payA, @tA, @batA, @payCodeA, @actorA, @pA, CURRENT_DATE + 7, 500.0000, 'EGP', 'bank_transfer', 'scheduled', now(), now()),
                    (@payDel, @tA, @batA, @payDelCode, @actorA, @pA, CURRENT_DATE + 7, 100.0000, 'EGP', 'bank_transfer', 'scheduled', now(), now()),
                    (@payB, @tB, @batB, @payCodeB, @actorB, @pB, CURRENT_DATE + 7, 500.0000, 'EGP', 'bank_transfer', 'scheduled', now(), now());

                INSERT INTO procurement.payment_allocations
                    (id, tenant_id, payment_id, invoice_id, cash_amount, paid_ex_vat_amount, settled_fraction)
                VALUES
                    (@alcA, @tA, @payA, @invA, 500.0000, 500.0000, 0.050000000000),
                    (@alcB, @tB, @payB, @invB, 500.0000, 500.0000, 0.050000000000);

                -- Priority tables 6-9: platform.job_runs, import_batches, import_rows, import_row_errors (Tenant A & Tenant B)
                INSERT INTO platform.job_runs
                    (id, tenant_id, job, queue, run_key, trigger, started_at, status, attempts)
                VALUES
                    (@jrA, @tA, 'rls.test.job', 'default', 'rls-run-a', 'schedule', now(), 'succeeded', 1),
                    (@jrB, @tB, 'rls.test.job', 'default', 'rls-run-b', 'schedule', now(), 'succeeded', 1);

                INSERT INTO platform.import_batches
                    (id, tenant_id, number, import_type, source_file_id, status, mode, rows_total, rows_ok, rows_error, rows_warning, rows_committed, verification_status, created_at, updated_at)
                VALUES
                    (@ibA, @tA, @ibCodeA, 'core.units', @ibA, 'uploaded', 'strict', 1, 0, 1, 0, 0, 'not_required', now(), now()),
                    (@ibB, @tB, @ibCodeB, 'core.units', @ibB, 'uploaded', 'strict', 1, 0, 1, 0, 0, 'not_required', now(), now());

                INSERT INTO platform.import_rows
                    (id, tenant_id, batch_id, row_no, raw, status)
                VALUES
                    (@irA, @tA, @ibA, 1, '{"code":"A"}'::jsonb, 'error'),
                    (@irB, @tB, @ibB, 1, '{"code":"B"}'::jsonb, 'error');

                INSERT INTO platform.import_row_errors
                    (id, tenant_id, batch_id, row_no, severity, code, message_ar, message_en)
                VALUES
                    (@ieA, @tA, @ibA, 1, 'error', 'rls.err.a', 'خطأ أ', 'Error A'),
                    (@ieB, @tB, @ibB, 1, 'error', 'rls.err.b', 'خطأ ب', 'Error B');

                -- PLT-111 invitation table: platform.user_invitations (Tenant A & Tenant B)
                INSERT INTO platform.user_invitations
                    (id, tenant_id, user_id, token_hash, channel, expires_at, sent_count, created_at)
                VALUES
                    (@uInvA, @tA, @actorA, @uInvHashA, 'email', now() + interval '7 days', 1, now()),
                    (@uInvB, @tB, @actorB, @uInvHashB, 'email', now() + interval '7 days', 1, now());
                """,
                admin))
            {
                seedCmd.Parameters.AddWithValue("tA", tenantA);
                seedCmd.Parameters.AddWithValue("tB", tenantB);
                seedCmd.Parameters.AddWithValue("actorA", actorA);
                seedCmd.Parameters.AddWithValue("actorB", actorB);
                seedCmd.Parameters.AddWithValue("pA", projectA);
                seedCmd.Parameters.AddWithValue("pDel", projectADeletable);
                seedCmd.Parameters.AddWithValue("pB", projectB);
                seedCmd.Parameters.AddWithValue("pCode", $"PRJ-{suffix}");
                seedCmd.Parameters.AddWithValue("pDelCode", $"DEL-{suffix}");
                seedCmd.Parameters.AddWithValue("pBCode", $"PRJB-{suffix}");
                seedCmd.Parameters.AddWithValue("drA", dailyReportA);
                seedCmd.Parameters.AddWithValue("drNo", $"DR-{suffix}");
                seedCmd.Parameters.AddWithValue("prA", purchaseRequestA);
                seedCmd.Parameters.AddWithValue("cpA", costPeriodA);
                seedCmd.Parameters.AddWithValue("recA", receivableA);
                seedCmd.Parameters.AddWithValue("docA", documentA);
                seedCmd.Parameters.AddWithValue("audA", auditLogA);
                seedCmd.Parameters.AddWithValue("revA", reviewA);
                seedCmd.Parameters.AddWithValue("revB", reviewB);
                seedCmd.Parameters.AddWithValue("poA", poA);
                seedCmd.Parameters.AddWithValue("poB", poB);
                seedCmd.Parameters.AddWithValue("poCodeA", $"PO-A-{suffix}");
                seedCmd.Parameters.AddWithValue("poCodeB", $"PO-B-{suffix}");
                seedCmd.Parameters.AddWithValue("invA", invA);
                seedCmd.Parameters.AddWithValue("invB", invB);
                seedCmd.Parameters.AddWithValue("invCodeA", $"INV-A-{suffix}");
                seedCmd.Parameters.AddWithValue("invCodeB", $"INV-B-{suffix}");
                seedCmd.Parameters.AddWithValue("batA", batchA);
                seedCmd.Parameters.AddWithValue("batDel", batchADeletable);
                seedCmd.Parameters.AddWithValue("batB", batchB);
                seedCmd.Parameters.AddWithValue("batCodeA", $"PB-A-{suffix}");
                seedCmd.Parameters.AddWithValue("batDelCode", $"PBD-A-{suffix}");
                seedCmd.Parameters.AddWithValue("batCodeB", $"PB-B-{suffix}");
                seedCmd.Parameters.AddWithValue("payA", paymentA);
                seedCmd.Parameters.AddWithValue("payDel", paymentADeletable);
                seedCmd.Parameters.AddWithValue("payB", paymentB);
                seedCmd.Parameters.AddWithValue("payCodeA", $"PAY-A-{suffix}");
                seedCmd.Parameters.AddWithValue("payDelCode", $"PAYD-A-{suffix}");
                seedCmd.Parameters.AddWithValue("payCodeB", $"PAY-B-{suffix}");
                seedCmd.Parameters.AddWithValue("alcA", allocA);
                seedCmd.Parameters.AddWithValue("alcB", allocB);
                seedCmd.Parameters.AddWithValue("jrA", jobRunA);
                seedCmd.Parameters.AddWithValue("jrB", jobRunB);
                seedCmd.Parameters.AddWithValue("ibA", impBatchA);
                seedCmd.Parameters.AddWithValue("ibB", impBatchB);
                seedCmd.Parameters.AddWithValue("ibCodeA", $"IMP-A-{suffix}");
                seedCmd.Parameters.AddWithValue("ibCodeB", $"IMP-B-{suffix}");
                seedCmd.Parameters.AddWithValue("irA", impRowA);
                seedCmd.Parameters.AddWithValue("irB", impRowB);
                seedCmd.Parameters.AddWithValue("ieA", impErrA);
                seedCmd.Parameters.AddWithValue("ieB", impErrB);
                seedCmd.Parameters.AddWithValue("uInvA", userInvA);
                seedCmd.Parameters.AddWithValue("uInvB", userInvB);
                seedCmd.Parameters.AddWithValue("uInvHashA", $"rls_inv_a_{suffix}_{userInvA:N}");
                seedCmd.Parameters.AddWithValue("uInvHashB", $"rls_inv_b_{suffix}_{userInvB:N}");
                await seedCmd.ExecuteNonQueryAsync();
            }

            // 1. All-table tenant-specific SELECT sweep across every discovered tenant_id base table.
            var discoveredTables = await DiscoverTenantTablesAsync(admin);
            var behaviorallyVerified = new List<string>();
            var emptySweepOnly = new List<string>();
            var unset22P02Tables = new List<string>();
            var sweepFailures = new List<string>();

            foreach (var fullTable in discoveredTables)
            {
                var parts = fullTable.Split('.', 2);
                var quoted = $""" "{parts[0]}"."{parts[1]}" """;

                long adminCountA;
                long adminCountB;
                await using (var cCmd = new NpgsqlCommand(
                    $"SELECT COUNT(*) FILTER (WHERE tenant_id = @tA), COUNT(*) FILTER (WHERE tenant_id = @tB) FROM {quoted};", admin))
                {
                    cCmd.Parameters.AddWithValue("tA", tenantA);
                    cCmd.Parameters.AddWithValue("tB", tenantB);
                    await using var cr = await cCmd.ExecuteReaderAsync();
                    Assert.True(await cr.ReadAsync());
                    adminCountA = cr.GetInt64(0);
                    adminCountB = cr.GetInt64(1);
                }

                // Under Tenant A (app role): sees own Tenant A rows and 0 Tenant B rows.
                long appAUnderA;
                long appBUnderA;
                await using (var appA = await fixture.OpenAppConnectionAsync())
                await using (var tx = await appA.BeginTransactionAsync())
                {
                    await SetLocalTenantAsync(appA, tx, tenantA);
                    await using (var cmd = new NpgsqlCommand(
                        $"SELECT COUNT(*) FILTER (WHERE tenant_id = @tA), COUNT(*) FILTER (WHERE tenant_id = @tB) FROM {quoted};", appA, tx))
                    {
                        cmd.Parameters.AddWithValue("tA", tenantA);
                        cmd.Parameters.AddWithValue("tB", tenantB);
                        await using var ar = await cmd.ExecuteReaderAsync();
                        Assert.True(await ar.ReadAsync());
                        appAUnderA = ar.GetInt64(0);
                        appBUnderA = ar.GetInt64(1);
                    }

                    await tx.RollbackAsync();
                }

                // Under Tenant B (app role): sees own Tenant B rows and 0 Tenant A rows.
                long appAUnderB;
                long appBUnderB;
                await using (var appB = await fixture.OpenAppConnectionAsync())
                await using (var tx = await appB.BeginTransactionAsync())
                {
                    await SetLocalTenantAsync(appB, tx, tenantB);
                    await using (var cmd = new NpgsqlCommand(
                        $"SELECT COUNT(*) FILTER (WHERE tenant_id = @tA), COUNT(*) FILTER (WHERE tenant_id = @tB) FROM {quoted};", appB, tx))
                    {
                        cmd.Parameters.AddWithValue("tA", tenantA);
                        cmd.Parameters.AddWithValue("tB", tenantB);
                        await using var br = await cmd.ExecuteReaderAsync();
                        Assert.True(await br.ReadAsync());
                        appAUnderB = br.GetInt64(0);
                        appBUnderB = br.GetInt64(1);
                    }

                    await tx.RollbackAsync();
                }

                // Under unset context (fresh connection with no set_config, AND explicit '')
                long appCountNoSetConfig = 0;
                await using (var appUnset = await fixture.OpenAppConnectionAsync())
                {
                    try
                    {
                        await using var cmd = new NpgsqlCommand($"SELECT COUNT(*) FROM {quoted} WHERE tenant_id IS NOT NULL;", appUnset);
                        appCountNoSetConfig = (long)(await cmd.ExecuteScalarAsync())!;
                    }
                    catch (PostgresException ex) when (ex.SqlState == "22P02")
                    {
                        unset22P02Tables.Add($"{fullTable} (no-set_config)");
                    }
                }

                long appCountEmptySetConfig = 0;
                await using (var appEmpty = await fixture.OpenAppConnectionAsync())
                await using (var tx = await appEmpty.BeginTransactionAsync())
                {
                    await SetLocalTenantAsync(appEmpty, tx, null);
                    try
                    {
                        await using var cmd = new NpgsqlCommand($"SELECT COUNT(*) FROM {quoted} WHERE tenant_id IN (@tA, @tB);", appEmpty, tx);
                        cmd.Parameters.AddWithValue("tA", tenantA);
                        cmd.Parameters.AddWithValue("tB", tenantB);
                        appCountEmptySetConfig = (long)(await cmd.ExecuteScalarAsync())!;
                    }
                    catch (PostgresException ex) when (ex.SqlState == "22P02")
                    {
                        unset22P02Tables.Add($"{fullTable} (empty-set_config)");
                    }

                    await tx.RollbackAsync();
                }

                if (appAUnderB != 0) sweepFailures.Add($"{fullTable}: Tenant B saw {appAUnderB} Tenant A row(s).");
                if (appBUnderA != 0) sweepFailures.Add($"{fullTable}: Tenant A saw {appBUnderA} Tenant B row(s).");
                if (appCountNoSetConfig != 0) sweepFailures.Add($"{fullTable}: Unset (no set_config) saw {appCountNoSetConfig} row(s).");
                if (appCountEmptySetConfig != 0) sweepFailures.Add($"{fullTable}: Unset ('') saw {appCountEmptySetConfig} Tenant A/B row(s).");

                if (adminCountA > 0 || adminCountB > 0)
                {
                    if (adminCountA > 0 && appAUnderA != adminCountA)
                    {
                        sweepFailures.Add($"{fullTable}: Tenant A saw {appAUnderA} of {adminCountA} own row(s).");
                    }

                    if (adminCountB > 0 && appBUnderB != adminCountB)
                    {
                        sweepFailures.Add($"{fullTable}: Tenant B saw {appBUnderB} of {adminCountB} own row(s).");
                    }

                    behaviorallyVerified.Add(fullTable);
                }
                else
                {
                    emptySweepOnly.Add(fullTable);
                }
            }

            output.WriteLine($"Behaviorally verified tables ({behaviorallyVerified.Count}): {string.Join(", ", behaviorallyVerified)}");
            output.WriteLine($"Empty-sweep-only tables ({emptySweepOnly.Count}): {string.Join(", ", emptySweepOnly)}");
            if (unset22P02Tables.Count > 0)
            {
                output.WriteLine($"Empty-string set_config('app.tenant_id', '') 22P02 fail-closed tables (orthogonal to above, {unset22P02Tables.Count}): {string.Join(", ", unset22P02Tables)}");
            }

            Assert.True(
                unset22P02Tables.Count == 0,
                "Expected empty app.tenant_id to fail closed with zero rows (no 22P02 exceptions): " + string.Join(", ", unset22P02Tables));

            foreach (var required in RequiredBehaviorallySeededTables)
            {
                Assert.Contains(required, behaviorallyVerified, StringComparer.OrdinalIgnoreCase);
            }

            // 2. Positive & Negative CRUD Matrix on the 8 standard mutable tables + platform.audit_log.
            await VerifyStandardMutableCrudAsync(
                "platform.users",
                "id",
                actorA,
                "SELECT COUNT(*) FROM platform.users WHERE id = @id AND tenant_id = @tA",
                """
                INSERT INTO platform.users (id, tenant_id, email, status, failed_login_count, mfa_enabled, locale, numerals, calendar_pref, created_at, updated_at)
                VALUES (@newId, @tA, @uniqEmail, 'invited', 0, false, 'ar', 'latin', 'gregorian', now(), now());
                """,
                "UPDATE platform.users SET locale = 'en' WHERE id = @id;",
                "DELETE FROM platform.users WHERE id = @id;",
                "SELECT locale FROM platform.users WHERE id = @id;",
                "ar",
                tenantA, tenantB, actorA, suffix);

            await VerifyStandardMutableCrudAsync(
                "core.projects",
                "id",
                projectA,
                "SELECT COUNT(*) FROM core.projects WHERE id = @id AND tenant_id = @tA",
                """
                INSERT INTO core.projects (id, tenant_id, code, name_ar, project_type, status, contract_currency, origin_type, created_at, updated_at)
                VALUES (@newId, @tA, @uniqCode, 'مؤقت', 'commercial', 'draft', 'EGP', 'manual', now(), now());
                """,
                "UPDATE core.projects SET name_ar = 'معدل' WHERE id = @id;",
                "DELETE FROM core.projects WHERE id = @id;",
                "SELECT name_ar FROM core.projects WHERE id = @id;",
                "مشروع عزل",
                tenantA, tenantB, actorA, suffix,
                positiveDeleteId: projectADeletable);

            await VerifyStandardMutableCrudAsync(
                "planning.daily_reports",
                "id",
                dailyReportA,
                "SELECT COUNT(*) FROM planning.daily_reports WHERE id = @id AND tenant_id = @tA",
                """
                INSERT INTO planning.daily_reports (id, tenant_id, project_id, report_no, report_date, author_id, manpower_total, work_stopped, is_late, status, created_at, updated_at)
                VALUES (@newId, @tA, @pA, @uniqCode, DATE '2026-01-16', @actorA, 1, false, false, 'draft', now(), now());
                """,
                "UPDATE planning.daily_reports SET manpower_total = 99 WHERE id = @id;",
                "DELETE FROM planning.daily_reports WHERE id = @id;",
                "SELECT manpower_total::text FROM planning.daily_reports WHERE id = @id;",
                "5",
                tenantA, tenantB, actorA, suffix,
                projectId: projectA);

            await VerifyStandardMutableCrudAsync(
                "procurement.purchase_requests",
                "id",
                purchaseRequestA,
                "SELECT COUNT(*) FROM procurement.purchase_requests WHERE id = @id AND tenant_id = @tA",
                """
                INSERT INTO procurement.purchase_requests (id, tenant_id, project_id, status, created_at, updated_at)
                VALUES (@newId, @tA, @pA, 'draft', now(), now());
                """,
                "UPDATE procurement.purchase_requests SET notes = 'mutated' WHERE id = @id;",
                "DELETE FROM procurement.purchase_requests WHERE id = @id;",
                "SELECT status FROM procurement.purchase_requests WHERE id = @id;",
                "draft",
                tenantA, tenantB, actorA, suffix,
                projectId: projectA);

            await VerifyStandardMutableCrudAsync(
                "cost.cost_periods",
                "id",
                costPeriodA,
                "SELECT COUNT(*) FROM cost.cost_periods WHERE id = @id AND tenant_id = @tA",
                """
                INSERT INTO cost.cost_periods (id, tenant_id, project_id, year, month, status, snapshot_version, created_at, updated_at)
                VALUES (@newId, @tA, @pA, 2026, 3, 'open', 0, now(), now());
                """,
                "UPDATE cost.cost_periods SET snapshot_version = 77 WHERE id = @id;",
                "DELETE FROM cost.cost_periods WHERE id = @id;",
                "SELECT snapshot_version::text FROM cost.cost_periods WHERE id = @id;",
                "0",
                tenantA, tenantB, actorA, suffix,
                projectId: projectA);

            await VerifyStandardMutableCrudAsync(
                "cash.receivables",
                "id",
                receivableA,
                "SELECT COUNT(*) FROM cash.receivables WHERE id = @id AND tenant_id = @tA",
                """
                INSERT INTO cash.receivables (id, tenant_id, project_id, source_type, source_id, source_version, expected_date, amount_base, currency, probability_pct, confidence, received, created_by, updated_by)
                VALUES (@newId, @tA, @pA, 'invoice', @newId, 1, CURRENT_DATE + 5, 500.0000, 'EGP', 100, 'high', false, @actorA, @actorA);
                """,
                "UPDATE cash.receivables SET probability_pct = 10 WHERE id = @id;",
                "DELETE FROM cash.receivables WHERE id = @id;",
                "SELECT probability_pct::text FROM cash.receivables WHERE id = @id;",
                "100",
                tenantA, tenantB, actorA, suffix,
                projectId: projectA);

            await VerifyStandardMutableCrudAsync(
                "docs.documents",
                "id",
                documentA,
                "SELECT COUNT(*) FROM docs.documents WHERE id = @id AND tenant_id = @tA",
                """
                INSERT INTO docs.documents (id, tenant_id, project_id, document_type_code, title_ar, status, created_at, updated_at)
                VALUES (@newId, @tA, @pA, 'RFI', 'مستند مؤقت', 'uploaded', now(), now());
                """,
                "UPDATE docs.documents SET title_ar = 'معدل' WHERE id = @id;",
                "DELETE FROM docs.documents WHERE id = @id;",
                "SELECT title_ar FROM docs.documents WHERE id = @id;",
                "مستند عزل",
                tenantA, tenantB, actorA, suffix,
                projectId: projectA);

            await VerifyStandardMutableCrudAsync(
                "reporting.rm_project",
                "project_id",
                projectA,
                "SELECT COUNT(*) FROM reporting.rm_project WHERE project_id = @id AND tenant_id = @tA",
                """
                INSERT INTO reporting.rm_project (tenant_id, project_id, code, name_ar, status, currency, actual_pct, as_of)
                VALUES (@tA, @newId, @uniqCode, 'مؤقت', 'draft', 'EGP', 0, now());
                """,
                "UPDATE reporting.rm_project SET name_ar = 'معدل' WHERE project_id = @id;",
                "DELETE FROM reporting.rm_project WHERE project_id = @id;",
                "SELECT name_ar FROM reporting.rm_project WHERE project_id = @id;",
                "مشروع عزل",
                tenantA, tenantB, actorA, suffix);

            // 3. Special append-only table: platform.audit_log.
            await VerifyAuditLogCrudAsync(auditLogA, projectA, tenantA, tenantB, actorA, suffix);

            // 4. Bidirectional Tenant A <-> Tenant B + unset/empty + CRUD behavioral checks on the 9 priority tables + platform.user_invitations.
            await VerifyPriorityTablesBidirectionalAndCrudAsync(
                tenantA, tenantB, actorA, projectA, suffix,
                reviewA, reviewB,
                batchA, batchADeletable, batchB,
                paymentA, paymentADeletable, paymentB,
                allocA, allocB, invA,
                tradeA, tradeActivityA, tradeActivityB,
                jobRunA, jobRunB,
                impBatchA, impBatchB,
                impRowA, impRowB,
                impErrA, impErrB);

            await VerifyBidirectionalReadIsolationAsync("platform.user_invitations", userInvA, userInvB, tenantA, tenantB);
            await VerifyStandardMutableCrudAsync(
                "platform.user_invitations",
                "id",
                userInvA,
                "SELECT COUNT(*) FROM platform.user_invitations WHERE id = @id AND tenant_id = @tA",
                """
                INSERT INTO platform.user_invitations
                    (id, tenant_id, user_id, token_hash, channel, expires_at, sent_count, created_at)
                VALUES
                    (@newId, @tA, @actorA, @uniqCode, 'email', now() + interval '7 days', 1, now());
                """,
                "UPDATE platform.user_invitations SET sent_count = 99 WHERE id = @id;",
                "DELETE FROM platform.user_invitations WHERE id = @id;",
                "SELECT sent_count::text FROM platform.user_invitations WHERE id = @id;",
                "1",
                tenantA, tenantB, actorA, suffix);

            Assert.True(
                sweepFailures.Count == 0,
                "All-table SELECT sweep failures:\n" + string.Join("\n", sweepFailures));
        }
        finally
        {
            // Reverse FK cleanup via admin connection (platform.audit_log is intentionally omitted; ephemeral DB is dropped on DisposeAsync).
            // Delete payment_allocations in its own statement first so the deferred trg_payment_allocation_invoice_cap trigger
            // still finds supplier_invoices before supplier_invoices is deleted.
            await using (var allocCleanup = new NpgsqlCommand(
                "DELETE FROM procurement.payment_allocations WHERE tenant_id IN (@tA, @tB);", admin))
            {
                allocCleanup.Parameters.AddWithValue("tA", tenantA);
                allocCleanup.Parameters.AddWithValue("tB", tenantB);
                await allocCleanup.ExecuteNonQueryAsync();
            }

            await using var cleanupCmd = new NpgsqlCommand(
                """
                DELETE FROM platform.user_invitations WHERE tenant_id IN (@tA, @tB);
                DELETE FROM platform.import_row_errors WHERE tenant_id IN (@tA, @tB);
                DELETE FROM platform.import_rows WHERE tenant_id IN (@tA, @tB);
                DELETE FROM platform.import_batches WHERE tenant_id IN (@tA, @tB);
                DELETE FROM platform.job_runs WHERE tenant_id IN (@tA, @tB);
                DELETE FROM platform.plan_downgrade_reviews WHERE tenant_id IN (@tA, @tB);
                DELETE FROM procurement.payments WHERE tenant_id IN (@tA, @tB);
                DELETE FROM procurement.payment_batches WHERE tenant_id IN (@tA, @tB);
                DELETE FROM procurement.supplier_invoices WHERE tenant_id IN (@tA, @tB);
                DELETE FROM procurement.purchase_orders WHERE tenant_id IN (@tA, @tB);
                DELETE FROM reporting.rm_project WHERE tenant_id IN (@tA, @tB);
                DELETE FROM docs.documents WHERE tenant_id IN (@tA, @tB);
                DELETE FROM cash.receivables WHERE tenant_id IN (@tA, @tB);
                DELETE FROM cost.cost_periods WHERE tenant_id IN (@tA, @tB);
                DELETE FROM procurement.purchase_requests WHERE tenant_id IN (@tA, @tB);
                DELETE FROM planning.daily_reports WHERE tenant_id IN (@tA, @tB);
                DELETE FROM core.projects WHERE tenant_id IN (@tA, @tB);
                DELETE FROM platform.role_limits WHERE tenant_id IN (@tA, @tB);
                """,
                admin);
            cleanupCmd.Parameters.AddWithValue("tA", tenantA);
            cleanupCmd.Parameters.AddWithValue("tB", tenantB);
            await cleanupCmd.ExecuteNonQueryAsync();
        }
    }

    private async Task VerifyStandardMutableCrudAsync(
        string tableName,
        string pkColumn,
        Guid seededId,
        string selectCountSql,
        string insertSql,
        string updateSql,
        string deleteSql,
        string verifyAdminValueSql,
        string expectedAdminValue,
        Guid tenantA,
        Guid tenantB,
        Guid actorA,
        string suffix,
        Guid? projectId = null,
        Guid? positiveDeleteId = null)
    {
        // Positive controls as app under Tenant A (rolled back).
        await using (var appA = await fixture.OpenAppConnectionAsync())
        await using (var tx = await appA.BeginTransactionAsync())
        {
            await SetLocalTenantAsync(appA, tx, tenantA);

            await using (var sel = new NpgsqlCommand(selectCountSql, appA, tx))
            {
                sel.Parameters.AddWithValue("id", seededId);
                sel.Parameters.AddWithValue("tA", tenantA);
                Assert.True((long)(await sel.ExecuteScalarAsync())! >= 1, $"{tableName}: Tenant A positive SELECT failed.");
            }

            await using (var ins = new NpgsqlCommand(insertSql, appA, tx))
            {
                AddSeedParams(ins, Guid.NewGuid(), tenantA, actorA, suffix, projectId);
                Assert.Equal(1, await ins.ExecuteNonQueryAsync());
            }

            await using (var upd = new NpgsqlCommand(updateSql, appA, tx))
            {
                upd.Parameters.AddWithValue("id", seededId);
                Assert.Equal(1, await upd.ExecuteNonQueryAsync());
            }

            await using (var del = new NpgsqlCommand(deleteSql, appA, tx))
            {
                del.Parameters.AddWithValue("id", positiveDeleteId ?? seededId);
                Assert.Equal(1, await del.ExecuteNonQueryAsync());
            }

            await tx.RollbackAsync();
        }

        // Negative controls under Tenant B and under unset context.
        foreach (Guid? contextTenant in new Guid?[] { tenantB, null })
        {
            await using var app = await fixture.OpenAppConnectionAsync();
            await using var tx = await app.BeginTransactionAsync();
            await SetLocalTenantAsync(app, tx, contextTenant);

            await using (var sel = new NpgsqlCommand(selectCountSql, app, tx))
            {
                sel.Parameters.AddWithValue("id", seededId);
                sel.Parameters.AddWithValue("tA", tenantA);
                Assert.Equal(0L, (long)(await sel.ExecuteScalarAsync())!);
            }

            await tx.SaveAsync("before_insert");
            var ex = await Assert.ThrowsAsync<PostgresException>(async () =>
            {
                await using var ins = new NpgsqlCommand(insertSql, app, tx);
                AddSeedParams(ins, Guid.NewGuid(), tenantA, actorA, suffix, projectId);
                await ins.ExecuteNonQueryAsync();
            });
            Assert.Equal("42501", ex.SqlState);
            await tx.RollbackAsync("before_insert");

            await using (var upd = new NpgsqlCommand(updateSql, app, tx))
            {
                upd.Parameters.AddWithValue("id", seededId);
                Assert.Equal(0, await upd.ExecuteNonQueryAsync());
            }

            await using (var del = new NpgsqlCommand(deleteSql, app, tx))
            {
                del.Parameters.AddWithValue("id", seededId);
                Assert.Equal(0, await del.ExecuteNonQueryAsync());
            }

            await tx.RollbackAsync();
        }

        // Admin post-check: Tenant A's row still exists and is unmodified.
        await using var admin = await fixture.OpenAdminConnectionAsync();
        await using var chk = new NpgsqlCommand(verifyAdminValueSql, admin);
        chk.Parameters.AddWithValue("id", seededId);
        var actual = (await chk.ExecuteScalarAsync())?.ToString();
        Assert.Equal(expectedAdminValue, actual);
    }

    private async Task VerifyAuditLogCrudAsync(
        Guid auditLogA,
        Guid projectA,
        Guid tenantA,
        Guid tenantB,
        Guid actorA,
        string suffix)
    {
        const string insertSql = """
            INSERT INTO platform.audit_log (id, tenant_id, at, user_id, entity_type, entity_id, action, reason, chain_seq, prev_hash, row_hash)
            VALUES (@newId, @tA, now(), @actorA, 'project', @pA, 'rls.positive', @uniqCode, 999999, decode(repeat('cd', 32), 'hex'), decode(repeat('ef', 32), 'hex'));
            """;

        // Positive controls: SELECT and INSERT under Tenant A (UPDATE/DELETE excluded by append-only design).
        await using (var appA = await fixture.OpenAppConnectionAsync())
        await using (var tx = await appA.BeginTransactionAsync())
        {
            await SetLocalTenantAsync(appA, tx, tenantA);

            await using (var sel = new NpgsqlCommand(
                "SELECT COUNT(*) FROM platform.audit_log WHERE id = @id AND tenant_id = @tA;", appA, tx))
            {
                sel.Parameters.AddWithValue("id", auditLogA);
                sel.Parameters.AddWithValue("tA", tenantA);
                Assert.Equal(1L, (long)(await sel.ExecuteScalarAsync())!);
            }

            await using (var ins = new NpgsqlCommand(insertSql, appA, tx))
            {
                AddSeedParams(ins, Guid.NewGuid(), tenantA, actorA, suffix, projectA);
                Assert.Equal(1, await ins.ExecuteNonQueryAsync());
            }

            await tx.RollbackAsync();
        }

        // Negative controls under Tenant B and unset context.
        foreach (Guid? contextTenant in new Guid?[] { tenantB, null })
        {
            await using var app = await fixture.OpenAppConnectionAsync();
            await using var tx = await app.BeginTransactionAsync();
            await SetLocalTenantAsync(app, tx, contextTenant);

            await using (var sel = new NpgsqlCommand(
                "SELECT COUNT(*) FROM platform.audit_log WHERE id = @id AND tenant_id = @tA;", app, tx))
            {
                sel.Parameters.AddWithValue("id", auditLogA);
                sel.Parameters.AddWithValue("tA", tenantA);
                Assert.Equal(0L, (long)(await sel.ExecuteScalarAsync())!);
            }

            await tx.SaveAsync("before_aud_ins");
            var insEx = await Assert.ThrowsAsync<PostgresException>(async () =>
            {
                await using var ins = new NpgsqlCommand(insertSql, app, tx);
                AddSeedParams(ins, Guid.NewGuid(), tenantA, actorA, suffix, projectA);
                await ins.ExecuteNonQueryAsync();
            });
            Assert.Equal("42501", insEx.SqlState);
            await tx.RollbackAsync("before_aud_ins");

            await tx.SaveAsync("before_aud_upd");
            var updEx = await Assert.ThrowsAsync<PostgresException>(async () =>
            {
                await using var upd = new NpgsqlCommand(
                    "UPDATE platform.audit_log SET reason = 'mutated' WHERE id = @id;", app, tx);
                upd.Parameters.AddWithValue("id", auditLogA);
                await upd.ExecuteNonQueryAsync();
            });
            Assert.Equal("42501", updEx.SqlState);
            await tx.RollbackAsync("before_aud_upd");

            await tx.SaveAsync("before_aud_del");
            var delEx = await Assert.ThrowsAsync<PostgresException>(async () =>
            {
                await using var del = new NpgsqlCommand(
                    "DELETE FROM platform.audit_log WHERE id = @id;", app, tx);
                del.Parameters.AddWithValue("id", auditLogA);
                await del.ExecuteNonQueryAsync();
            });
            Assert.Equal("42501", delEx.SqlState);
            await tx.RollbackAsync("before_aud_del");

            await tx.RollbackAsync();
        }

        // Admin post-check: audit_log row still exists and is unmodified.
        await using var admin = await fixture.OpenAdminConnectionAsync();
        await using var chk = new NpgsqlCommand("SELECT action FROM platform.audit_log WHERE id = @id;", admin);
        chk.Parameters.AddWithValue("id", auditLogA);
        Assert.Equal("rls.seed", (await chk.ExecuteScalarAsync())?.ToString());
    }

    private async Task VerifyPriorityTablesBidirectionalAndCrudAsync(
        Guid tenantA,
        Guid tenantB,
        Guid actorA,
        Guid projectA,
        string suffix,
        Guid reviewA,
        Guid reviewB,
        Guid batchA,
        Guid batchADeletable,
        Guid batchB,
        Guid paymentA,
        Guid paymentADeletable,
        Guid paymentB,
        Guid allocA,
        Guid allocB,
        Guid invA,
        Guid tradeA,
        Guid tradeActivityA,
        Guid tradeActivityB,
        Guid jobRunA,
        Guid jobRunB,
        Guid impBatchA,
        Guid impBatchB,
        Guid impRowA,
        Guid impRowB,
        Guid impErrA,
        Guid impErrB)
    {
        // 1. Bidirectional Tenant A <-> Tenant B + unset/empty read checks for all 9 priority tables.
        await VerifyBidirectionalReadIsolationAsync("platform.plan_downgrade_reviews", reviewA, reviewB, tenantA, tenantB);
        await VerifyBidirectionalReadIsolationAsync("procurement.payment_batches", batchA, batchB, tenantA, tenantB);
        await VerifyBidirectionalReadIsolationAsync("procurement.payments", paymentA, paymentB, tenantA, tenantB);
        await VerifyBidirectionalReadIsolationAsync("procurement.payment_allocations", allocA, allocB, tenantA, tenantB);
        await VerifyBidirectionalReadIsolationAsync("core.trade_default_activities", tradeActivityA, tradeActivityB, tenantA, tenantB);
        await VerifyBidirectionalReadIsolationAsync("platform.job_runs", jobRunA, jobRunB, tenantA, tenantB);
        await VerifyBidirectionalReadIsolationAsync("platform.import_batches", impBatchA, impBatchB, tenantA, tenantB);
        await VerifyBidirectionalReadIsolationAsync("platform.import_rows", impRowA, impRowB, tenantA, tenantB);
        await VerifyBidirectionalReadIsolationAsync("platform.import_row_errors", impErrA, impErrB, tenantA, tenantB);

        // 2. platform.plan_downgrade_reviews CRUD
        await VerifyStandardMutableCrudAsync(
            "platform.plan_downgrade_reviews",
            "id",
            reviewA,
            "SELECT COUNT(*) FROM platform.plan_downgrade_reviews WHERE id = @id AND tenant_id = @tA",
            """
            INSERT INTO platform.plan_downgrade_reviews
                (id, tenant_id, current_plan_code, target_plan_code, status, reason, requested_by_operator_id, created_at, expires_at)
            VALUES
                (@newId, @tA, 'enterprise', 'pro', 'pending_confirmation', @uniqCode, @actorA, now(), now() + interval '1 day');
            """,
            "UPDATE platform.plan_downgrade_reviews SET status = 'expired' WHERE id = @id;",
            "DELETE FROM platform.plan_downgrade_reviews WHERE id = @id;",
            "SELECT status FROM platform.plan_downgrade_reviews WHERE id = @id;",
            "pending_confirmation",
            tenantA, tenantB, actorA, suffix);

        // 3. procurement.payment_batches CRUD
        await VerifyStandardMutableCrudAsync(
            "procurement.payment_batches",
            "id",
            batchA,
            "SELECT COUNT(*) FROM procurement.payment_batches WHERE id = @id AND tenant_id = @tA",
            """
            INSERT INTO procurement.payment_batches
                (id, tenant_id, batch_number, project_id, currency, status, total_amount, created_at, updated_at)
            VALUES
                (@newId, @tA, @uniqCode, @pA, 'EGP', 'draft', 250.0000, now(), now());
            """,
            "UPDATE procurement.payment_batches SET cancel_reason = 'mutated' WHERE id = @id;",
            "DELETE FROM procurement.payment_batches WHERE id = @id;",
            "SELECT COALESCE(cancel_reason, '') FROM procurement.payment_batches WHERE id = @id;",
            "",
            tenantA, tenantB, actorA, suffix,
            projectId: projectA,
            positiveDeleteId: batchADeletable);

        // 4. procurement.payments CRUD
        await VerifyStandardMutableCrudAsync(
            "procurement.payments",
            "id",
            paymentA,
            "SELECT COUNT(*) FROM procurement.payments WHERE id = @id AND tenant_id = @tA",
            $"""
            INSERT INTO procurement.payments
                (id, tenant_id, payment_batch_id, payment_number, supplier_id, project_id, scheduled_date, amount, currency, method, status, created_at, updated_at)
            VALUES
                (@newId, @tA, '{batchA}'::uuid, @uniqCode, @actorA, @pA, CURRENT_DATE + 7, 150.0000, 'EGP', 'bank_transfer', 'scheduled', now(), now());
            """,
            "UPDATE procurement.payments SET bank_reference = 'MUTATED' WHERE id = @id;",
            "DELETE FROM procurement.payments WHERE id = @id;",
            "SELECT COALESCE(bank_reference, '') FROM procurement.payments WHERE id = @id;",
            "",
            tenantA, tenantB, actorA, suffix,
            projectId: projectA,
            positiveDeleteId: paymentADeletable);

        // 5. procurement.payment_allocations CRUD (satisfies trg_payment_allocation_invoice_cap against invA total_amount=10000)
        await VerifyStandardMutableCrudAsync(
            "procurement.payment_allocations",
            "id",
            allocA,
            "SELECT COUNT(*) FROM procurement.payment_allocations WHERE id = @id AND tenant_id = @tA",
            $"""
            INSERT INTO procurement.payment_allocations
                (id, tenant_id, payment_id, invoice_id, cash_amount, paid_ex_vat_amount, settled_fraction)
            VALUES
                (@newId, @tA, '{paymentA}'::uuid, '{invA}'::uuid, 100.0000, 100.0000, 0.010000000000);
            """,
            "UPDATE procurement.payment_allocations SET cash_amount = 550.0000 WHERE id = @id;",
            "DELETE FROM procurement.payment_allocations WHERE id = @id;",
            "SELECT cash_amount::text FROM procurement.payment_allocations WHERE id = @id;",
            "500.0000",
            tenantA, tenantB, actorA, suffix);

        // 6. core.trade_default_activities CRUD
        await VerifyStandardMutableCrudAsync(
            "core.trade_default_activities",
            "id",
            tradeActivityA,
            "SELECT COUNT(*) FROM core.trade_default_activities WHERE id = @id AND tenant_id = @tA",
            $"""
            INSERT INTO core.trade_default_activities
                (id, tenant_id, trade_id, sort_order, name_ar, name_en, created_at, updated_at)
            VALUES
                (@newId, @tA, '{tradeA}'::uuid, 9999, 'نشاط اختبار', 'Test Activity', now(), now());
            """,
            "UPDATE core.trade_default_activities SET name_en = 'MUTATED' WHERE id = @id;",
            "DELETE FROM core.trade_default_activities WHERE id = @id;",
            "SELECT CASE WHEN name_en = 'MUTATED' THEN 'MUTATED' ELSE 'INTACT' END FROM core.trade_default_activities WHERE id = @id;",
            "INTACT",
            tenantA, tenantB, actorA, suffix);

        // 7. platform.job_runs CRUD
        await VerifyStandardMutableCrudAsync(
            "platform.job_runs",
            "id",
            jobRunA,
            "SELECT COUNT(*) FROM platform.job_runs WHERE id = @id AND tenant_id = @tA",
            """
            INSERT INTO platform.job_runs
                (id, tenant_id, job, queue, run_key, trigger, started_at, status, attempts)
            VALUES
                (@newId, @tA, @uniqCode, 'default', @uniqCode, 'schedule', now(), 'running', 1);
            """,
            "UPDATE platform.job_runs SET status = 'failed' WHERE id = @id;",
            "DELETE FROM platform.job_runs WHERE id = @id;",
            "SELECT status FROM platform.job_runs WHERE id = @id;",
            "succeeded",
            tenantA, tenantB, actorA, suffix);

        // 8. platform.import_batches CRUD
        await VerifyStandardMutableCrudAsync(
            "platform.import_batches",
            "id",
            impBatchA,
            "SELECT COUNT(*) FROM platform.import_batches WHERE id = @id AND tenant_id = @tA",
            """
            INSERT INTO platform.import_batches
                (id, tenant_id, number, import_type, source_file_id, status, mode, rows_total, rows_ok, rows_error, rows_warning, rows_committed, verification_status, created_at, updated_at)
            VALUES
                (@newId, @tA, @uniqCode, 'core.units', @newId, 'uploaded', 'strict', 0, 0, 0, 0, 0, 'not_required', now(), now());
            """,
            "UPDATE platform.import_batches SET status = 'failed' WHERE id = @id;",
            "DELETE FROM platform.import_batches WHERE id = @id;",
            "SELECT status FROM platform.import_batches WHERE id = @id;",
            "uploaded",
            tenantA, tenantB, actorA, suffix);

        // 9. platform.import_rows CRUD
        await VerifyStandardMutableCrudAsync(
            "platform.import_rows",
            "id",
            impRowA,
            "SELECT COUNT(*) FROM platform.import_rows WHERE id = @id AND tenant_id = @tA",
            $$"""
            INSERT INTO platform.import_rows
                (id, tenant_id, batch_id, row_no, raw, status)
            VALUES
                (@newId, @tA, '{{impBatchA}}'::uuid, 99, '{}'::jsonb, 'ok');
            """,
            "UPDATE platform.import_rows SET status = 'ok' WHERE id = @id;",
            "DELETE FROM platform.import_rows WHERE id = @id;",
            "SELECT status FROM platform.import_rows WHERE id = @id;",
            "error",
            tenantA, tenantB, actorA, suffix);

        // 10. platform.import_row_errors CRUD
        await VerifyStandardMutableCrudAsync(
            "platform.import_row_errors",
            "id",
            impErrA,
            "SELECT COUNT(*) FROM platform.import_row_errors WHERE id = @id AND tenant_id = @tA",
            $"""
            INSERT INTO platform.import_row_errors
                (id, tenant_id, batch_id, row_no, severity, code, message_ar, message_en)
            VALUES
                (@newId, @tA, '{impBatchA}'::uuid, 99, 'warning', @uniqCode, 'تحذير', 'Warning');
            """,
            "UPDATE platform.import_row_errors SET severity = 'warning' WHERE id = @id;",
            "DELETE FROM platform.import_row_errors WHERE id = @id;",
            "SELECT severity FROM platform.import_row_errors WHERE id = @id;",
            "error",
            tenantA, tenantB, actorA, suffix);

        output.WriteLine("Priority 9 tables verified: bidirectional Tenant A/B reads, unset/empty fail-closed (0 22P02), and CRUD matrix.");
    }

    private async Task VerifyBidirectionalReadIsolationAsync(
        string fullTable,
        Guid rowA,
        Guid rowB,
        Guid tenantA,
        Guid tenantB)
    {
        var parts = fullTable.Split('.', 2);
        var quoted = $""" "{parts[0]}"."{parts[1]}" """;

        // Tenant A sees rowA (>= 1) and does NOT see rowB (0)
        await using (var appA = await fixture.OpenAppConnectionAsync())
        await using (var tx = await appA.BeginTransactionAsync())
        {
            await SetLocalTenantAsync(appA, tx, tenantA);
            await using var cmdOwn = new NpgsqlCommand($"SELECT COUNT(*) FROM {quoted} WHERE id = @id;", appA, tx);
            cmdOwn.Parameters.AddWithValue("id", rowA);
            Assert.Equal(1L, (long)(await cmdOwn.ExecuteScalarAsync())!);

            await using var cmdOther = new NpgsqlCommand($"SELECT COUNT(*) FROM {quoted} WHERE id = @id;", appA, tx);
            cmdOther.Parameters.AddWithValue("id", rowB);
            Assert.Equal(0L, (long)(await cmdOther.ExecuteScalarAsync())!);
            await tx.RollbackAsync();
        }

        // Tenant B sees rowB (>= 1) and does NOT see rowA (0)
        await using (var appB = await fixture.OpenAppConnectionAsync())
        await using (var tx = await appB.BeginTransactionAsync())
        {
            await SetLocalTenantAsync(appB, tx, tenantB);
            await using var cmdOwn = new NpgsqlCommand($"SELECT COUNT(*) FROM {quoted} WHERE id = @id;", appB, tx);
            cmdOwn.Parameters.AddWithValue("id", rowB);
            Assert.Equal(1L, (long)(await cmdOwn.ExecuteScalarAsync())!);

            await using var cmdOther = new NpgsqlCommand($"SELECT COUNT(*) FROM {quoted} WHERE id = @id;", appB, tx);
            cmdOther.Parameters.AddWithValue("id", rowA);
            Assert.Equal(0L, (long)(await cmdOther.ExecuteScalarAsync())!);
            await tx.RollbackAsync();
        }

        // Unset (no set_config) sees 0 rows and throws no 22P02
        await using (var appUnset = await fixture.OpenAppConnectionAsync())
        {
            await using var cmd = new NpgsqlCommand($"SELECT COUNT(*) FROM {quoted} WHERE id IN (@a, @b);", appUnset);
            cmd.Parameters.AddWithValue("a", rowA);
            cmd.Parameters.AddWithValue("b", rowB);
            Assert.Equal(0L, (long)(await cmd.ExecuteScalarAsync())!);
        }

        // Empty ('') sees 0 rows and throws no 22P02
        await using (var appEmpty = await fixture.OpenAppConnectionAsync())
        await using (var tx = await appEmpty.BeginTransactionAsync())
        {
            await SetLocalTenantAsync(appEmpty, tx, null);
            await using var cmd = new NpgsqlCommand($"SELECT COUNT(*) FROM {quoted} WHERE id IN (@a, @b);", appEmpty, tx);
            cmd.Parameters.AddWithValue("a", rowA);
            cmd.Parameters.AddWithValue("b", rowB);
            Assert.Equal(0L, (long)(await cmd.ExecuteScalarAsync())!);
            await tx.RollbackAsync();
        }
    }

    private static void AddSeedParams(
        NpgsqlCommand cmd,
        Guid newId,
        Guid tenantA,
        Guid actorA,
        string suffix,
        Guid? projectId)
    {
        cmd.Parameters.AddWithValue("newId", newId);
        cmd.Parameters.AddWithValue("tA", tenantA);
        cmd.Parameters.AddWithValue("actorA", actorA);
        cmd.Parameters.AddWithValue("uniqCode", $"U-{newId:N}"[..18]);
        cmd.Parameters.AddWithValue("uniqEmail", $"u.{newId:N}@{suffix}.isolation.test");
        if (projectId is not null)
        {
            cmd.Parameters.AddWithValue("pA", projectId.Value);
        }
    }

    private static async Task SetLocalTenantAsync(NpgsqlConnection conn, NpgsqlTransaction tx, Guid? tenantId)
    {
        await using var cmd = new NpgsqlCommand("SELECT set_config('app.tenant_id', @tid, true);", conn, tx);
        cmd.Parameters.AddWithValue("tid", tenantId?.ToString() ?? string.Empty);
        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task<List<TenantTableColumnInfo>> DiscoverTenantTableColumnsAsync(NpgsqlConnection admin)
    {
        var list = new List<TenantTableColumnInfo>();
        await using var cmd = new NpgsqlCommand(
            """
            SELECT c.table_schema || '.' || c.table_name, c.udt_name, (c.is_nullable = 'YES')
            FROM information_schema.columns c
            JOIN pg_namespace n ON n.nspname = c.table_schema
            JOIN pg_class cls ON cls.relnamespace = n.oid AND cls.relname = c.table_name
            WHERE c.column_name = 'tenant_id'
              AND c.table_schema = ANY(@schemas)
              AND cls.relkind IN ('r', 'p')
            ORDER BY c.table_schema, c.table_name;
            """,
            admin);
        cmd.Parameters.AddWithValue("schemas", ActiveModuleSchemas);
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            list.Add(new TenantTableColumnInfo(
                reader.GetString(0),
                reader.GetString(1),
                reader.GetBoolean(2)));
        }

        return list;
    }

    private static async Task<List<string>> DiscoverTenantTablesAsync(NpgsqlConnection admin)
        => (await DiscoverTenantTableColumnsAsync(admin)).Select(c => c.FullTable).ToList();

    private HashSet<string> DiscoverEfTenantScopedTables()
    {
        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using var scope = fixture.Factory.Services.CreateScope();
        var sp = scope.ServiceProvider;

        DbContext[] contexts =
        [
            sp.GetRequiredService<PlatformDbContext>(),
            sp.GetRequiredService<CoreDbContext>(),
            sp.GetRequiredService<CostDbContext>(),
            sp.GetRequiredService<PlanningDbContext>(),
            sp.GetRequiredService<ProcurementDbContext>(),
            sp.GetRequiredService<CashDbContext>(),
            sp.GetRequiredService<ReportingDbContext>(),
            sp.GetRequiredService<DocsDbContext>()
        ];

        foreach (var ctx in contexts)
        {
            foreach (var entityType in ctx.Model.GetEntityTypes())
            {
                if (!typeof(ITenantScopedEntity).IsAssignableFrom(entityType.ClrType))
                {
                    continue;
                }

                var table = entityType.GetTableName();
                var schema = entityType.GetSchema();
                if (!string.IsNullOrWhiteSpace(table) && !string.IsNullOrWhiteSpace(schema))
                {
                    result.Add($"{schema}.{table}");
                }
            }
        }

        return result;
    }

    // Strict anchored grammar for PostgreSQL's deparsed canonical tenant-isolation predicate.
    // Accepts ONLY exact equality against current_setting('app.tenant_id', true) cast to uuid
    // (with optional NULLIF(..., '') wrapper and PostgreSQL ::text/::uuid casts).
    // Rejects OR/NOT/CASE/arbitrary clauses and never accepts tenant_id IS NULL.
    private static readonly Regex CanonicalTenantPredicateRegex = new(
        @"^tenant_id\s*=\s*\(*\s*(?:nullif\(\s*)?current_setting\(\s*'app\.tenant_id'(?:::text)?\s*,\s*true\s*\)(?:\s*,\s*''(?:::text)?\s*\))?\s*\)*::uuid$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static string NormalizePredicate(string expr)
    {
        var s = Regex.Replace(expr, @"\s+", " ").Trim().ToLowerInvariant();
        while (s.Length >= 2 && s[0] == '(' && s[^1] == ')' && IsBalancedWrappingParens(s))
        {
            s = s[1..^1].Trim();
        }

        return s;
    }

    private static bool IsBalancedWrappingParens(string s)
    {
        var depth = 0;
        for (var i = 0; i < s.Length; i++)
        {
            if (s[i] == '(') depth++;
            else if (s[i] == ')') depth--;
            if (depth == 0 && i < s.Length - 1)
            {
                return false;
            }
        }

        return depth == 0;
    }

    private static bool IsCanonicalTenantPredicate(string? expr)
    {
        if (string.IsNullOrWhiteSpace(expr))
        {
            return false;
        }

        var normalized = NormalizePredicate(expr);
        return CanonicalTenantPredicateRegex.IsMatch(normalized);
    }

    private static bool IsAllowedGlobalReadPredicate(string fullTable, string cmd, string? expr)
    {
        if (!string.Equals(cmd, "SELECT", StringComparison.OrdinalIgnoreCase)
            || !AllowedGlobalSystemReadTables.Contains(fullTable)
            || string.IsNullOrWhiteSpace(expr))
        {
            return false;
        }

        return NormalizePredicate(expr) == "tenant_id is null";
    }

    [TenantIsolationFact]
    public async Task Contracts_RevisionAndHistoryTables_Enforce_RawSql_Tenant_Isolation()
    {
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        var revisionId = Guid.NewGuid();
        var historyId = Guid.NewGuid();
        var sheetId = Guid.NewGuid();
        var applicationId = Guid.NewGuid();
        var now = new DateTimeOffset(2026, 12, 26, 0, 0, 0, TimeSpan.Zero);

        await using (var connA = await fixture.OpenAppConnectionAsync())
        {
            await using var txA = await connA.BeginTransactionAsync();
            await using (var setTid = connA.CreateCommand())
            {
                setTid.Transaction = txA;
                setTid.CommandText = "SELECT set_config('app.tenant_id', @tid, true);";
                setTid.Parameters.AddWithValue("tid", tenantA.ToString());
                await setTid.ExecuteNonQueryAsync();
            }

            await using (var insertRev = connA.CreateCommand())
            {
                insertRev.Transaction = txA;
                insertRev.CommandText = """
                    INSERT INTO contracts.measurement_sheet_revisions
                        (id, tenant_id, sheet_id, action, occurred_at, created_at, updated_at)
                    VALUES
                        (@id, @tid, @sid, 'created', @now, @utcNow, @utcNow);
                    """;
                insertRev.Parameters.AddWithValue("id", revisionId);
                insertRev.Parameters.AddWithValue("tid", tenantA);
                insertRev.Parameters.AddWithValue("sid", sheetId);
                insertRev.Parameters.AddWithValue("now", now);
                insertRev.Parameters.AddWithValue("utcNow", now.UtcDateTime);
                await insertRev.ExecuteNonQueryAsync();
            }

            await using (var insertHist = connA.CreateCommand())
            {
                insertHist.Transaction = txA;
                insertHist.CommandText = """
                    INSERT INTO contracts.payment_application_history
                        (id, tenant_id, application_id, action, occurred_at, created_at, updated_at)
                    VALUES
                        (@id, @tid, @aid, 'created', @now, @utcNow, @utcNow);
                    """;
                insertHist.Parameters.AddWithValue("id", historyId);
                insertHist.Parameters.AddWithValue("tid", tenantA);
                insertHist.Parameters.AddWithValue("aid", applicationId);
                insertHist.Parameters.AddWithValue("now", now);
                insertHist.Parameters.AddWithValue("utcNow", now.UtcDateTime);
                await insertHist.ExecuteNonQueryAsync();
            }

            await txA.CommitAsync();
        }

        await using (var connB = await fixture.OpenAppConnectionAsync())
        {
            await using var txB = await connB.BeginTransactionAsync();
            await using (var setTid = connB.CreateCommand())
            {
                setTid.Transaction = txB;
                setTid.CommandText = "SELECT set_config('app.tenant_id', @tid, true);";
                setTid.Parameters.AddWithValue("tid", tenantB.ToString());
                await setTid.ExecuteNonQueryAsync();
            }

            await using var cmdRevB = connB.CreateCommand();
            cmdRevB.Transaction = txB;
            cmdRevB.CommandText = "SELECT COUNT(*) FROM contracts.measurement_sheet_revisions WHERE id = @id;";
            cmdRevB.Parameters.AddWithValue("id", revisionId);
            Assert.Equal(0L, Convert.ToInt64(await cmdRevB.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture));

            await using var cmdHistB = connB.CreateCommand();
            cmdHistB.Transaction = txB;
            cmdHistB.CommandText = "SELECT COUNT(*) FROM contracts.payment_application_history WHERE id = @id;";
            cmdHistB.Parameters.AddWithValue("id", historyId);
            Assert.Equal(0L, Convert.ToInt64(await cmdHistB.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture));
        }

        await using (var connARead = await fixture.OpenAppConnectionAsync())
        {
            await using var txARead = await connARead.BeginTransactionAsync();
            await using (var setTid = connARead.CreateCommand())
            {
                setTid.Transaction = txARead;
                setTid.CommandText = "SELECT set_config('app.tenant_id', @tid, true);";
                setTid.Parameters.AddWithValue("tid", tenantA.ToString());
                await setTid.ExecuteNonQueryAsync();
            }

            await using var cmdRevA = connARead.CreateCommand();
            cmdRevA.Transaction = txARead;
            cmdRevA.CommandText = "SELECT COUNT(*) FROM contracts.measurement_sheet_revisions WHERE id = @id;";
            cmdRevA.Parameters.AddWithValue("id", revisionId);
            Assert.Equal(1L, Convert.ToInt64(await cmdRevA.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture));

            await using var cmdHistA = connARead.CreateCommand();
            cmdHistA.Transaction = txARead;
            cmdHistA.CommandText = "SELECT COUNT(*) FROM contracts.payment_application_history WHERE id = @id;";
            cmdHistA.Parameters.AddWithValue("id", historyId);
            Assert.Equal(1L, Convert.ToInt64(await cmdHistA.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture));
        }
    }
}
