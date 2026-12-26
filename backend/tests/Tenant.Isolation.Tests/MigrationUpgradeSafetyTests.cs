using Construction.Core.Infrastructure.Persistence;
using Construction.Kernel.Tenancy;
using Construction.Persistence.Tenancy;
using Construction.Platform.Infrastructure.Persistence;
using Construction.Procurement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;
using Xunit.Abstractions;

namespace Construction.Tenant.Isolation.Tests;

/// <summary>
/// Genuine upgrade-path integration tests for the four PLT-113 forward migrations,
/// distinct from fresh-database migration tests:
/// 1) Migrates each DbContext ONLY to its immediately preceding migration state.
/// 2) Populates representative pre-existing Tenant A &amp; Tenant B rows, roles, and grants.
/// 3) Applies the four new migrations in order.
/// 4) Verifies data preservation, forced RLS, app-role Tenant A/B/unset/empty isolation,
///    intact outbox_dispatcher_claim policy, and exact 46-permission + role-grant sync.
/// 5) Verifies zero EF Core pending model changes on CoreDbContext, ProcurementDbContext,
///    and PlatformDbContext.
/// </summary>
public sealed class MigrationUpgradeSafetyTests(ITestOutputHelper output)
{
    private const string PlatformPrecedingMigration = "20261215070000_AddProcurementDocumentPermissions";
    private const string CorePrecedingMigration = "20261214061620_AddTradeDefaultCostCode";
    private const string ProcurementPrecedingMigration = "20261213150000_AddSupplierInvoicePrintedGrossAmount";

    private const string AppPassword = "app_dev_pw";
    private const string DispatcherPassword = "dispatcher_dev_pw";

    private static readonly string[] Expected46PermissionCodes =
    [
        "procurement.purchase_order.create",
        "procurement.purchase_order.view",
        "procurement.purchase_order.issue",
        "procurement.purchase_order.amend",
        "procurement.purchase_order.cancel",
        "procurement.rfq.create",
        "procurement.rfq.view",
        "procurement.rfq.invite",
        "procurement.rfq.quote.capture",
        "procurement.rfq.quote.capture_late",
        "procurement.rfq.close",
        "procurement.rfq.award",
        "procurement.rfq.cancel",
        "procurement.payment_batch.create",
        "procurement.payment_batch.view",
        "procurement.payment_batch.release",
        "procurement.payment_batch.execute",
        "procurement.payment_batch.cancel",
        "procurement.supplier.view",
        "procurement.supplier.manage",
        "procurement.supplier.override_status",
        "procurement.goods_receipt.create",
        "procurement.goods_receipt.view",
        "procurement.goods_receipt.edit",
        "procurement.goods_receipt.post",
        "procurement.goods_receipt.reverse",
        "procurement.goods_receipt.accept_over_tolerance",
        "procurement.supplier_invoice.create",
        "procurement.supplier_invoice.view",
        "procurement.supplier_invoice.match",
        "procurement.supplier_invoice.dispute",
        "procurement.supplier_invoice.approve",
        "procurement.supplier_invoice.post",
        "procurement.supplier_invoice.hold",
        "procurement.supplier_invoice.reject",
        "cash.receivable.view",
        "cash.receivable.create",
        "cash.receivable.update",
        "cash.payable.view",
        "cash.payable.create",
        "cash.payable.update",
        "cash.forecast.view",
        "docs.document.create",
        "docs.document.view",
        "docs.document.update",
        "docs.document.record_decision"
    ];

    [Fact]
    public void Core_Procurement_And_Platform_DbContexts_Have_Zero_Pending_Model_Changes()
    {
        var tenantContext = new AsyncLocalTenantContext();
        const string dummyConn = "Host=localhost;Database=construction_model_check;Username=postgres;Password=postgres";

        using var platformDb = CreatePlatformDbContext(dummyConn, tenantContext);
        using var coreDb = CreateCoreDbContext(dummyConn, tenantContext);
        using var procurementDb = CreateProcurementDbContext(dummyConn, tenantContext);

        Assert.False(platformDb.Database.HasPendingModelChanges(), "PlatformDbContext has pending EF Core model changes.");
        Assert.False(coreDb.Database.HasPendingModelChanges(), "CoreDbContext has pending EF Core model changes.");
        Assert.False(procurementDb.Database.HasPendingModelChanges(), "ProcurementDbContext has pending EF Core model changes.");

        output.WriteLine("Verified zero pending EF Core model changes across PlatformDbContext, CoreDbContext, and ProcurementDbContext.");
    }

    [TenantIsolationFact]
    public async Task Core_Procurement_And_Platform_Migrations_Upgrade_Safely_From_Immediately_Preceding_State()
    {
        await using var container = new PostgreSqlBuilder("postgres:17-alpine")
            .WithDatabase("construction_upgrade_test")
            .WithUsername("postgres")
            .WithPassword("postgres")
            .Build();

        await container.StartAsync();

        var adminConn = container.GetConnectionString();
        var appConn = new NpgsqlConnectionStringBuilder(adminConn)
        {
            Username = "app",
            Password = AppPassword
        }.ConnectionString;

        await ProvisionRolesAndSchemasAsync(adminConn);

        var tenantContext = new AsyncLocalTenantContext();

        // ---------------------------------------------------------------------
        // STEP 1: Migrate each DbContext ONLY to its immediately preceding state
        // ---------------------------------------------------------------------
        await using (var platformDb = CreatePlatformDbContext(adminConn, tenantContext))
        {
            await platformDb.GetService<IMigrator>().MigrateAsync(PlatformPrecedingMigration);
        }

        await using (var coreDb = CreateCoreDbContext(adminConn, tenantContext))
        {
            await coreDb.GetService<IMigrator>().MigrateAsync(CorePrecedingMigration);
        }

        await using (var procurementDb = CreateProcurementDbContext(adminConn, tenantContext))
        {
            await procurementDb.GetService<IMigrator>().MigrateAsync(ProcurementPrecedingMigration);
        }

        // Verify pre-upgrade state: 5 tables lack RLS, and 46 permissions are not yet seeded.
        await using (var admin = new NpgsqlConnection(adminConn))
        {
            await admin.OpenAsync();
            foreach (var (schema, table) in new[]
            {
                ("platform", "plan_downgrade_reviews"),
                ("core", "trade_default_activities"),
                ("procurement", "payment_batches"),
                ("procurement", "payments"),
                ("procurement", "payment_allocations")
            })
            {
                var (enabled, _) = await ReadRlsFlagsAsync(admin, schema, table);
                Assert.False(enabled, $"Expected {schema}.{table} to have RLS disabled BEFORE upgrade.");
            }

            // Deliberate historical-state simulation: because 20261210120000_SyncModulePermissionCatalog reads
            // ModulePermissionCatalog.Catalog dynamically in the current codebase, strip the 46 PLT-113 codes
            // to simulate a pre-PLT-113 production database before applying 20261215120500_SyncProcurementCashDocsPermissions.
            await using (var stripCmd = new NpgsqlCommand(
                """
                DELETE FROM platform.role_permissions rp
                USING platform.permissions p
                WHERE rp.permission_id = p.id AND p.code = ANY(@codes);
                DELETE FROM platform.permissions WHERE code = ANY(@codes);
                """,
                admin))
            {
                stripCmd.Parameters.AddWithValue("codes", Expected46PermissionCodes);
                await stripCmd.ExecuteNonQueryAsync();
            }

            await using var prePermCmd = new NpgsqlCommand(
                "SELECT COUNT(*) FROM platform.permissions WHERE code = ANY(@codes);", admin);
            prePermCmd.Parameters.AddWithValue("codes", Expected46PermissionCodes);
            Assert.Equal(0L, (long)(await prePermCmd.ExecuteScalarAsync())!);
        }

        // ---------------------------------------------------------------------
        // STEP 2: Populate representative pre-existing Tenant A & Tenant B data
        // ---------------------------------------------------------------------
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        var actorA = Guid.NewGuid();
        var actorB = Guid.NewGuid();
        var projectA = Guid.NewGuid();
        var projectB = Guid.NewGuid();
        var supplierA = Guid.NewGuid();
        var supplierB = Guid.NewGuid();
        var reviewA = Guid.NewGuid();
        var reviewB = Guid.NewGuid();
        var outboxA = Guid.NewGuid();
        var outboxB = Guid.NewGuid();
        var jobRunA = Guid.NewGuid();
        var jobRunB = Guid.NewGuid();
        var impBatchA = Guid.NewGuid();
        var impBatchB = Guid.NewGuid();
        var impRowA = Guid.NewGuid();
        var impRowB = Guid.NewGuid();
        var impErrA = Guid.NewGuid();
        var impErrB = Guid.NewGuid();
        var tradeA = Guid.NewGuid();
        var tradeB = Guid.NewGuid();
        var tradeActA = Guid.NewGuid();
        var tradeActB = Guid.NewGuid();
        var poA = Guid.NewGuid();
        var poB = Guid.NewGuid();
        var invA = Guid.NewGuid();
        var invB = Guid.NewGuid();
        var batchA = Guid.NewGuid();
        var batchB = Guid.NewGuid();
        var payA = Guid.NewGuid();
        var payB = Guid.NewGuid();
        var allocA = Guid.NewGuid();
        var allocB = Guid.NewGuid();
        var preExistingRolePermIdA = Guid.NewGuid();

        HashSet<(Guid TenantId, string Code)> preRoleIdentities;
        HashSet<string> prePlatformMigrations;
        HashSet<string> preCoreMigrations;
        HashSet<string> preProcurementMigrations;
        await using (var admin = new NpgsqlConnection(adminConn))
        {
            await admin.OpenAsync();
            await using var seed = new NpgsqlCommand(
                """
                INSERT INTO platform.tenants (id, code, name_ar, name_en, country_code, base_currency, default_locale, time_zone, plan_code, status, permissions_version, entitlements_version)
                VALUES
                    (@tA, 'upg-a', 'شركة أ', 'Upgrade A', 'EG', 'EGP', 'ar', 'Africa/Cairo', 'enterprise', 'active', 1, 1),
                    (@tB, 'upg-b', 'شركة ب', 'Upgrade B', 'EG', 'EGP', 'ar', 'Africa/Cairo', 'enterprise', 'active', 1, 1);

                -- Seed system roles matching MasterRoleTemplates for Tenant A & Tenant B
                INSERT INTO platform.roles (id, tenant_id, code, kind, name_ar, name_en, is_assignable, created_at, updated_at)
                SELECT gen_random_uuid(), t.id, r.code, 'system', r.code, r.code, true, now(), now()
                FROM (VALUES (@tA), (@tB)) AS t(id)
                CROSS JOIN (VALUES
                    ('tenant_admin'), ('owner_executive'), ('finance_controller'),
                    ('procurement_officer'), ('project_manager'), ('superintendent'),
                    ('foreman'), ('cost_qs_engineer'), ('contracts_manager'),
                    ('document_controller'), ('qa_qc_engineer'), ('safety_officer')
                ) AS r(code);

                -- Seed one pre-existing role_permission grant to prove upgrade preserves it
                INSERT INTO platform.role_permissions (id, tenant_id, role_id, permission_id, field_scope, created_at)
                SELECT @preRpA, @tA, r.id, p.id, 'all', now()
                FROM platform.roles r
                JOIN platform.permissions p ON p.code = 'platform.user.view'
                WHERE r.tenant_id = @tA AND r.code = 'tenant_admin'
                LIMIT 1;

                INSERT INTO platform.plan_downgrade_reviews
                    (id, tenant_id, current_plan_code, target_plan_code, status, reason, requested_by_operator_id, created_at, expires_at)
                VALUES
                    (@revA, @tA, 'enterprise', 'pro', 'pending_confirmation', 'upg-review-a', @actorA, now(), now() + interval '1 day'),
                    (@revB, @tB, 'enterprise', 'pro', 'pending_confirmation', 'upg-review-b', @actorB, now(), now() + interval '1 day');

                INSERT INTO platform.outbox
                    (id, tenant_id, aggregate_type, aggregate_id, aggregate_version, type, payload, occurred_at, attempts, next_attempt_at, correlation_id)
                VALUES
                    (@outA, @tA, 'tenant', @tA, 1, 'upgrade.test.v1', '{}'::jsonb, now(), 0, now(), @outA),
                    (@outB, @tB, 'tenant', @tB, 1, 'upgrade.test.v1', '{}'::jsonb, now(), 0, now(), @outB);

                INSERT INTO platform.job_runs
                    (id, tenant_id, job, queue, run_key, trigger, started_at, status, attempts)
                VALUES
                    (@jrA, @tA, 'upg.job', 'default', 'upg-run-a', 'schedule', now(), 'succeeded', 1),
                    (@jrB, @tB, 'upg.job', 'default', 'upg-run-b', 'schedule', now(), 'succeeded', 1);

                INSERT INTO platform.import_batches
                    (id, tenant_id, number, import_type, source_file_id, status, mode, rows_total, rows_ok, rows_error, rows_warning, rows_committed, verification_status, created_at, updated_at)
                VALUES
                    (@ibA, @tA, 'UPG-IMP-A', 'core.units', @ibA, 'uploaded', 'strict', 1, 0, 1, 0, 0, 'not_required', now(), now()),
                    (@ibB, @tB, 'UPG-IMP-B', 'core.units', @ibB, 'uploaded', 'strict', 1, 0, 1, 0, 0, 'not_required', now(), now());

                INSERT INTO platform.import_rows
                    (id, tenant_id, batch_id, row_no, raw, status)
                VALUES
                    (@irA, @tA, @ibA, 1, '{"v":"a"}'::jsonb, 'error'),
                    (@irB, @tB, @ibB, 1, '{"v":"b"}'::jsonb, 'error');

                INSERT INTO platform.import_row_errors
                    (id, tenant_id, batch_id, row_no, severity, code, message_ar, message_en)
                VALUES
                    (@ieA, @tA, @ibA, 1, 'error', 'upg.err.a', 'خطأ أ', 'Err A'),
                    (@ieB, @tB, @ibB, 1, 'error', 'upg.err.b', 'خطأ ب', 'Err B');

                INSERT INTO core.units
                    (id, tenant_id, code, name_ar, name_en, dimension, quantity_decimals, is_system, is_active, sort_order, created_at, updated_at)
                VALUES
                    (gen_random_uuid(), @tA, 'm2', 'متر مربع', 'Square Meter', 'area', 2, true, true, 1, now(), now()),
                    (gen_random_uuid(), @tB, 'm2', 'متر مربع', 'Square Meter', 'area', 2, true, true, 1, now(), now());

                INSERT INTO core.trades
                    (id, tenant_id, code, name_ar, name_en, primary_unit_code, default_progress_method, is_optional, is_enabled, is_customized, sort_order, created_at, updated_at)
                VALUES
                    (@trA, @tA, 'TRD-UPG-A', 'بند أ', 'Trade A', 'm2', 'quantity', false, true, false, 1, now(), now()),
                    (@trB, @tB, 'TRD-UPG-B', 'بند ب', 'Trade B', 'm2', 'quantity', false, true, false, 1, now(), now());

                INSERT INTO core.trade_default_activities
                    (id, tenant_id, trade_id, sort_order, name_ar, name_en, created_at, updated_at)
                VALUES
                    (@taA, @tA, @trA, 1, 'نشاط أ', 'Act A', now(), now()),
                    (@taB, @tB, @trB, 1, 'نشاط ب', 'Act B', now(), now());

                INSERT INTO core.projects
                    (id, tenant_id, code, name_ar, project_type, status, contract_currency, origin_type, created_at, updated_at)
                VALUES
                    (@pA, @tA, 'PRJ-UPG-A', 'مشروع ترقية أ', 'commercial', 'draft', 'EGP', 'manual', now(), now()),
                    (@pB, @tB, 'PRJ-UPG-B', 'مشروع ترقية ب', 'commercial', 'draft', 'EGP', 'manual', now(), now());

                INSERT INTO core.parties
                    (id, tenant_id, party_no, party_kind, name_ar, name_en, normalized_name, country_code, status, source, created_at, updated_at)
                VALUES
                    (@supA, @tA, 'SUP-UPG-A', 'company', 'مورد ترقية أ', 'Upgrade Supplier A', 'upgrade supplier a', 'EG', 'active', 'ui', now(), now()),
                    (@supB, @tB, 'SUP-UPG-B', 'company', 'مورد ترقية ب', 'Upgrade Supplier B', 'upgrade supplier b', 'EG', 'active', 'ui', now(), now());

                INSERT INTO procurement.supplier_profiles
                    (tenant_id, party_id, party_no, party_kind, name_ar, name_en, core_status, status, delivers_to_sites, created_by, updated_by, created_at, updated_at)
                VALUES
                    (@tA, @supA, 'SUP-UPG-A', 'company', 'مورد ترقية أ', 'Upgrade Supplier A', 'active', 'approved', true, @actorA, @actorA, now(), now()),
                    (@tB, @supB, 'SUP-UPG-B', 'company', 'مورد ترقية ب', 'Upgrade Supplier B', 'active', 'approved', true, @actorB, @actorB, now(), now());

                INSERT INTO procurement.purchase_orders
                    (id, tenant_id, po_number, project_id, supplier_id, origin, status, current_version_no, created_at, updated_at)
                VALUES
                    (@poA, @tA, 'PO-UPG-A', @pA, @supA, 'manual', 'issued', 1, now(), now()),
                    (@poB, @tB, 'PO-UPG-B', @pB, @supB, 'manual', 'issued', 1, now(), now());

                INSERT INTO procurement.supplier_invoices
                    (id, tenant_id, invoice_number, supplier_invoice_number, supplier_invoice_number_normalized, project_id, supplier_id, purchase_order_id, invoice_date, due_date, currency, subtotal_amount, tax_amount, deduction_amount, total_amount, printed_gross_amount, amount_paid, status, created_at, updated_at)
                VALUES
                    (@invA, @tA, 'INV-UPG-A', 'INV-UPG-A', 'inv-upg-a', @pA, @supA, @poA, CURRENT_DATE, CURRENT_DATE + 30, 'EGP', 10000.0000, 0.0000, 0.0000, 10000.0000, 10000.0000, 0.0000, 'approved', now(), now()),
                    (@invB, @tB, 'INV-UPG-B', 'INV-UPG-B', 'inv-upg-b', @pB, @supB, @poB, CURRENT_DATE, CURRENT_DATE + 30, 'EGP', 10000.0000, 0.0000, 0.0000, 10000.0000, 10000.0000, 0.0000, 'approved', now(), now());

                INSERT INTO procurement.payment_batches
                    (id, tenant_id, batch_number, project_id, currency, status, total_amount, created_at, updated_at)
                VALUES
                    (@batA, @tA, 'PB-UPG-A', @pA, 'EGP', 'draft', 500.0000, now(), now()),
                    (@batB, @tB, 'PB-UPG-B', @pB, 'EGP', 'draft', 500.0000, now(), now());

                INSERT INTO procurement.payments
                    (id, tenant_id, payment_batch_id, payment_number, supplier_id, project_id, scheduled_date, amount, currency, method, status, created_at, updated_at)
                VALUES
                    (@payA, @tA, @batA, 'PAY-UPG-A', @supA, @pA, CURRENT_DATE + 5, 500.0000, 'EGP', 'bank_transfer', 'scheduled', now(), now()),
                    (@payB, @tB, @batB, 'PAY-UPG-B', @supB, @pB, CURRENT_DATE + 5, 500.0000, 'EGP', 'bank_transfer', 'scheduled', now(), now());

                INSERT INTO procurement.payment_allocations
                    (id, tenant_id, payment_id, invoice_id, cash_amount, paid_ex_vat_amount, settled_fraction)
                VALUES
                    (@alcA, @tA, @payA, @invA, 500.0000, 500.0000, 0.050000000000),
                    (@alcB, @tB, @payB, @invB, 500.0000, 500.0000, 0.050000000000);
                """,
                admin);

            seed.Parameters.AddWithValue("tA", tenantA);
            seed.Parameters.AddWithValue("tB", tenantB);
            seed.Parameters.AddWithValue("actorA", actorA);
            seed.Parameters.AddWithValue("actorB", actorB);
            seed.Parameters.AddWithValue("pA", projectA);
            seed.Parameters.AddWithValue("pB", projectB);
            seed.Parameters.AddWithValue("supA", supplierA);
            seed.Parameters.AddWithValue("supB", supplierB);
            seed.Parameters.AddWithValue("preRpA", preExistingRolePermIdA);
            seed.Parameters.AddWithValue("revA", reviewA);
            seed.Parameters.AddWithValue("revB", reviewB);
            seed.Parameters.AddWithValue("outA", outboxA);
            seed.Parameters.AddWithValue("outB", outboxB);
            seed.Parameters.AddWithValue("jrA", jobRunA);
            seed.Parameters.AddWithValue("jrB", jobRunB);
            seed.Parameters.AddWithValue("ibA", impBatchA);
            seed.Parameters.AddWithValue("ibB", impBatchB);
            seed.Parameters.AddWithValue("irA", impRowA);
            seed.Parameters.AddWithValue("irB", impRowB);
            seed.Parameters.AddWithValue("ieA", impErrA);
            seed.Parameters.AddWithValue("ieB", impErrB);
            seed.Parameters.AddWithValue("trA", tradeA);
            seed.Parameters.AddWithValue("trB", tradeB);
            seed.Parameters.AddWithValue("taA", tradeActA);
            seed.Parameters.AddWithValue("taB", tradeActB);
            seed.Parameters.AddWithValue("poA", poA);
            seed.Parameters.AddWithValue("poB", poB);
            seed.Parameters.AddWithValue("invA", invA);
            seed.Parameters.AddWithValue("invB", invB);
            seed.Parameters.AddWithValue("batA", batchA);
            seed.Parameters.AddWithValue("batB", batchB);
            seed.Parameters.AddWithValue("payA", payA);
            seed.Parameters.AddWithValue("payB", payB);
            seed.Parameters.AddWithValue("alcA", allocA);
            seed.Parameters.AddWithValue("alcB", allocB);
            await seed.ExecuteNonQueryAsync();

            preRoleIdentities = await ReadRoleIdentitiesAsync(admin);
            prePlatformMigrations = await ReadAppliedMigrationsAsync(admin, "platform");
            preCoreMigrations = await ReadAppliedMigrationsAsync(admin, "core");
            preProcurementMigrations = await ReadAppliedMigrationsAsync(admin, "procurement");
        }

        // ---------------------------------------------------------------------
        // STEP 3: Apply the four new migrations forward in order
        // ---------------------------------------------------------------------
        await using (var platformDb = CreatePlatformDbContext(adminConn, tenantContext))
        {
            await platformDb.Database.MigrateAsync();
        }

        await using (var coreDb = CreateCoreDbContext(adminConn, tenantContext))
        {
            await coreDb.Database.MigrateAsync();
        }

        await using (var procurementDb = CreateProcurementDbContext(adminConn, tenantContext))
        {
            await procurementDb.Database.MigrateAsync();
        }

        // ---------------------------------------------------------------------
        // STEP 4: Verify post-upgrade data integrity, RLS, outbox policy & RBAC
        // ---------------------------------------------------------------------
        await using (var admin = new NpgsqlConnection(adminConn))
        {
            await admin.OpenAsync();

            // 4a. Verify exact migration boundary from the PLT-113 preceding state through current HEAD.
            var newlyAppliedPlatform = (await ReadAppliedMigrationsAsync(admin, "platform")).Except(prePlatformMigrations, StringComparer.Ordinal).OrderBy(s => s, StringComparer.Ordinal).ToArray();
            var newlyAppliedCore = (await ReadAppliedMigrationsAsync(admin, "core")).Except(preCoreMigrations, StringComparer.Ordinal).OrderBy(s => s, StringComparer.Ordinal).ToArray();
            var newlyAppliedProcurement = (await ReadAppliedMigrationsAsync(admin, "procurement")).Except(preProcurementMigrations, StringComparer.Ordinal).OrderBy(s => s, StringComparer.Ordinal).ToArray();

            Assert.Equal(
                [
                    "20261215100000_AddCashPermissions",
                    "20261215110000_AlignCashSpecPermissions",
                    "20261215120000_HardenPlatformRlsPolicies",
                    "20261215120500_SyncProcurementCashDocsPermissions",
                    "20261216090000_SeedBudgetViewAmountsPermission",
                    "20261216153000_AddContractsPermissions",
                    "20261217000000_AddNotificationModuleCode",
                    "20261217050000_AddContractsPaymentApplicationPermissions",
                    "20261217060000_AddContractsRetentionPermissions",
                    "20261217070000_AddContractsGuaranteePermissions",
                    "20261217120000_AddCoreJobNotificationTemplates",
                    "20261217130000_AddCoreE1Permissions",
                    "20261218120000_AddPlatformTasks",
                    "20261221120000_ExtendPlatformTasks",
                    "20261223080000_AddCloseoutPermissions",
                    "20261226152645_AddSavedViews"
                ],
                newlyAppliedPlatform);
            Assert.Equal(
                [
                    "20261215120000_EnableRlsOnTradeDefaultActivities",
                    "20261217021607_AlignCorePersistenceWithSpec",
                    "20261217192245_AddCoreE1MasterData"
                ],
                newlyAppliedCore);
            Assert.Equal(
                [
                    "20261215120000_EnableRlsOnPaymentTables",
                    "20261218120000_AddPurchaseOrderAcknowledgementAndShortClose",
                    "20261218124938_AddPurchaseOrderLineBalancesAndStatusProgress",
                    "20261218125756_KeyPurchaseOrderLineBalancesByLineNo",
                    "20261218131246_AddReturnNotesAndSupplierInvoiceTaxNotes",
                    "20261218133218_FixReturnNoteDraftNumber",
                    "20261218182045_AddRfqSourcePurchaseRequest"
                ],
                newlyAppliedProcurement);

            // 4b. RLS enabled AND forced on all 5 newly-protected tables + 5 hardened Platform tables
            foreach (var (schema, table) in new[]
            {
                ("platform", "plan_downgrade_reviews"),
                ("core", "trade_default_activities"),
                ("procurement", "payment_batches"),
                ("procurement", "payments"),
                ("procurement", "payment_allocations"),
                ("platform", "outbox"),
                ("platform", "job_runs"),
                ("platform", "import_batches"),
                ("platform", "import_rows"),
                ("platform", "import_row_errors"),
                ("platform", "tasks"),
                ("platform", "task_status_history"),
                ("platform", "task_comments"),
                ("platform", "record_watchers"),
                ("platform", "task_number_sequences")
            })
            {
                var (enabled, forced) = await ReadRlsFlagsAsync(admin, schema, table);
                Assert.True(enabled, $"{schema}.{table}: relrowsecurity must be true after upgrade.");
                Assert.True(forced, $"{schema}.{table}: relforcerowsecurity must be true after upgrade.");
            }

            // 4c. outbox_dispatcher_claim policy on platform.outbox remains intact
            await using (var outboxPolCmd = new NpgsqlCommand(
                """
                SELECT permissive, cmd, roles
                FROM pg_policies
                WHERE schemaname = 'platform'
                  AND tablename = 'outbox'
                  AND policyname = 'outbox_dispatcher_claim';
                """,
                admin))
            await using (var r = await outboxPolCmd.ExecuteReaderAsync())
            {
                Assert.True(await r.ReadAsync(), "platform.outbox.outbox_dispatcher_claim policy must remain intact after upgrade.");
                Assert.Equal("PERMISSIVE", r.GetString(0));
                Assert.Equal("ALL", r.GetString(1));
                Assert.Contains("cc_outbox_dispatcher", r.GetFieldValue<string[]>(2));
            }

            // 4d. Pre-existing exact role identities & role_permissions preserved, and all 46 permissions synced
            var postRoleIdentities = await ReadRoleIdentitiesAsync(admin);
            Assert.Equal(
                preRoleIdentities.OrderBy(r => r.TenantId).ThenBy(r => r.Code, StringComparer.Ordinal),
                postRoleIdentities.OrderBy(r => r.TenantId).ThenBy(r => r.Code, StringComparer.Ordinal));

            await using (var preGrantStillExists = new NpgsqlCommand(
                "SELECT COUNT(*) FROM platform.role_permissions WHERE id = @id;", admin))
            {
                preGrantStillExists.Parameters.AddWithValue("id", preExistingRolePermIdA);
                Assert.Equal(1L, (long)(await preGrantStillExists.ExecuteScalarAsync())!);
            }

            var actualSyncedCodes = new List<string>();
            await using (var postPermCmd = new NpgsqlCommand(
                "SELECT code FROM platform.permissions WHERE code = ANY(@codes) ORDER BY code;", admin))
            {
                postPermCmd.Parameters.AddWithValue("codes", Expected46PermissionCodes);
                await using var r = await postPermCmd.ExecuteReaderAsync();
                while (await r.ReadAsync())
                {
                    actualSyncedCodes.Add(r.GetString(0));
                }
            }

            var expectedSortedCodes = Expected46PermissionCodes.OrderBy(c => c, StringComparer.Ordinal).ToList();
            Assert.Equal(expectedSortedCodes, actualSyncedCodes);

            // 4e. Verify Spec 01 §2 tenant_admin zero-grant rule & sensitive permission role boundaries match Notion Specs 06, 10, 12
            await using (var taZeroCmd = new NpgsqlCommand(
                """
                SELECT COUNT(*)
                FROM platform.role_permissions rp
                JOIN platform.roles r ON r.id = rp.role_id AND r.tenant_id = rp.tenant_id
                JOIN platform.permissions p ON p.id = rp.permission_id
                WHERE rp.tenant_id = @t AND r.code = 'tenant_admin' AND p.code = ANY(@codes);
                """,
                admin))
            {
                taZeroCmd.Parameters.AddWithValue("t", tenantA);
                taZeroCmd.Parameters.AddWithValue("codes", Expected46PermissionCodes);
                Assert.Equal(0L, (long)(await taZeroCmd.ExecuteScalarAsync())!);
            }

            await using (var unusedPayableCreateCmd = new NpgsqlCommand(
                """
                SELECT COUNT(*)
                FROM platform.role_permissions rp
                JOIN platform.permissions p ON p.id = rp.permission_id
                WHERE rp.tenant_id = @t AND p.code = 'cash.payable.create';
                """,
                admin))
            {
                unusedPayableCreateCmd.Parameters.AddWithValue("t", tenantA);
                Assert.Equal(0L, (long)(await unusedPayableCreateCmd.ExecuteScalarAsync())!);
            }

            Assert.False(await RoleHasPermissionAsync(admin, tenantA, "owner_executive", "procurement.payment_batch.release"));
            Assert.True(await RoleHasPermissionAsync(admin, tenantA, "finance_controller", "procurement.payment_batch.release"));
            Assert.True(await RoleHasPermissionAsync(admin, tenantA, "finance_controller", "procurement.payment_batch.execute"));
            Assert.False(await RoleHasPermissionAsync(admin, tenantA, "finance_controller", "procurement.goods_receipt.reverse"));
            Assert.True(await RoleHasPermissionAsync(admin, tenantA, "procurement_officer", "procurement.goods_receipt.reverse"));
            Assert.True(await RoleHasPermissionAsync(admin, tenantA, "project_manager", "procurement.goods_receipt.reverse"));
            Assert.False(await RoleHasPermissionAsync(admin, tenantA, "finance_controller", "procurement.goods_receipt.accept_over_tolerance"));
            Assert.False(await RoleHasPermissionAsync(admin, tenantA, "project_manager", "procurement.goods_receipt.accept_over_tolerance"));
            Assert.True(await RoleHasPermissionAsync(admin, tenantA, "procurement_officer", "procurement.goods_receipt.accept_over_tolerance"));
            Assert.True(await RoleHasPermissionAsync(admin, tenantA, "superintendent", "procurement.goods_receipt.accept_over_tolerance"));
            Assert.True(await RoleHasPermissionAsync(admin, tenantA, "owner_executive", "procurement.supplier.override_status"));
            Assert.True(await RoleHasPermissionAsync(admin, tenantA, "project_manager", "procurement.supplier.override_status"));
            Assert.False(await RoleHasPermissionAsync(admin, tenantA, "finance_controller", "docs.document.view"));
            Assert.False(await RoleHasPermissionAsync(admin, tenantA, "project_manager", "procurement.supplier_invoice.approve"));
            Assert.True(await RoleHasPermissionAsync(admin, tenantA, "qa_qc_engineer", "docs.document.create"));
            Assert.True(await RoleHasPermissionAsync(admin, tenantA, "foreman", "docs.document.create"));
            Assert.True(await RoleHasPermissionAsync(admin, tenantA, "procurement_officer", "docs.document.create"));
            Assert.True(await RoleHasPermissionAsync(admin, tenantA, "document_controller", "docs.document.update"));
            Assert.True(await RoleHasPermissionAsync(admin, tenantA, "project_manager", "docs.document.update"));
            Assert.False(await RoleHasPermissionAsync(admin, tenantA, "qa_qc_engineer", "docs.document.update"));
            Assert.False(await RoleHasPermissionAsync(admin, tenantA, "superintendent", "docs.document.update"));
            Assert.False(await RoleHasPermissionAsync(admin, tenantA, "procurement_officer", "docs.document.update"));

            // Withheld unrestricted view grants absent; approved grants remain intact.
            Assert.False(await RoleHasPermissionAsync(admin, tenantA, "foreman", "procurement.purchase_order.view"));
            Assert.False(await RoleHasPermissionAsync(admin, tenantA, "superintendent", "procurement.purchase_order.view"));
            Assert.True(await RoleHasPermissionAsync(admin, tenantA, "procurement_officer", "procurement.purchase_order.view"));
            Assert.False(await RoleHasPermissionAsync(admin, tenantA, "procurement_officer", "procurement.payment_batch.view"));
            Assert.True(await RoleHasPermissionAsync(admin, tenantA, "finance_controller", "procurement.payment_batch.view"));
            Assert.False(await RoleHasPermissionAsync(admin, tenantA, "procurement_officer", "cash.payable.view"));
            Assert.True(await RoleHasPermissionAsync(admin, tenantA, "finance_controller", "cash.payable.view"));
            Assert.False(await RoleHasPermissionAsync(admin, tenantA, "foreman", "docs.document.view"));
            Assert.False(await RoleHasPermissionAsync(admin, tenantA, "procurement_officer", "docs.document.view"));
            Assert.True(await RoleHasPermissionAsync(admin, tenantA, "document_controller", "docs.document.view"));

            // Isolated conflict-reconciliation check: simulate a stale/conflicting field_scope='own' on a
            // system-role grant (plus an unrelated custom-role grant) and re-run BuildSystemRoleGrantsSql()
            // idempotently to verify ON CONFLICT DO UPDATE corrects the system grant to 'all' without touching custom roles.
            var customRoleId = Guid.NewGuid();
            await using (var setupConflict = new NpgsqlCommand(
                """
                UPDATE platform.role_permissions rp
                SET field_scope = 'own'
                FROM platform.roles r, platform.permissions p
                WHERE rp.role_id = r.id AND rp.tenant_id = r.tenant_id
                  AND rp.permission_id = p.id
                  AND rp.tenant_id = @t AND r.code = 'procurement_officer' AND r.kind = 'system'
                  AND p.code = 'procurement.rfq.view';

                INSERT INTO platform.roles (id, tenant_id, code, kind, name_ar, name_en, is_assignable, created_at, updated_at)
                VALUES (@cRole, @t, 'custom.upg_preserve', 'custom', 'دور مخصص', 'Custom Preserve', true, now(), now());

                INSERT INTO platform.role_permissions (id, tenant_id, role_id, permission_id, field_scope, created_at)
                SELECT gen_random_uuid(), @t, @cRole, p.id, 'own', now()
                FROM platform.permissions p
                WHERE p.code = 'procurement.rfq.view';
                """,
                admin))
            {
                setupConflict.Parameters.AddWithValue("t", tenantA);
                setupConflict.Parameters.AddWithValue("cRole", customRoleId);
                await setupConflict.ExecuteNonQueryAsync();
            }

            var grantsSqlMethod = typeof(Construction.Platform.Infrastructure.Persistence.Migrations.SyncProcurementCashDocsPermissions)
                .GetMethod("BuildSystemRoleGrantsSql", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            Assert.NotNull(grantsSqlMethod);
            var grantsSql = (string)grantsSqlMethod!.Invoke(null, null)!;
            await using (var replayCmd = new NpgsqlCommand(grantsSql, admin))
            {
                await replayCmd.ExecuteNonQueryAsync();
            }

            await using (var chkSysScope = new NpgsqlCommand(
                """
                SELECT rp.field_scope
                FROM platform.role_permissions rp
                JOIN platform.roles r ON r.id = rp.role_id AND r.tenant_id = rp.tenant_id
                JOIN platform.permissions p ON p.id = rp.permission_id
                WHERE rp.tenant_id = @t AND r.code = 'procurement_officer' AND r.kind = 'system' AND p.code = 'procurement.rfq.view';
                """,
                admin))
            {
                chkSysScope.Parameters.AddWithValue("t", tenantA);
                Assert.Equal("all", (string)(await chkSysScope.ExecuteScalarAsync())!);
            }

            await using (var chkCustomScope = new NpgsqlCommand(
                """
                SELECT rp.field_scope
                FROM platform.role_permissions rp
                JOIN platform.permissions p ON p.id = rp.permission_id
                WHERE rp.tenant_id = @t AND rp.role_id = @cRole AND p.code = 'procurement.rfq.view';
                """,
                admin))
            {
                chkCustomScope.Parameters.AddWithValue("t", tenantA);
                chkCustomScope.Parameters.AddWithValue("cRole", customRoleId);
                Assert.Equal("own", (string)(await chkCustomScope.ExecuteScalarAsync())!);
            }
        }

        // 4f. Verify pre-existing rows remain intact AND app-role enforces Tenant A/B/unset/empty isolation on all 10 tables
        var upgradedTables = new (string Table, Guid RowA, Guid RowB)[]
        {
            ("platform.plan_downgrade_reviews", reviewA, reviewB),
            ("platform.outbox", outboxA, outboxB),
            ("platform.job_runs", jobRunA, jobRunB),
            ("platform.import_batches", impBatchA, impBatchB),
            ("platform.import_rows", impRowA, impRowB),
            ("platform.import_row_errors", impErrA, impErrB),
            ("core.trade_default_activities", tradeActA, tradeActB),
            ("procurement.payment_batches", batchA, batchB),
            ("procurement.payments", payA, payB),
            ("procurement.payment_allocations", allocA, allocB)
        };

        foreach (var (fullTable, rowA, rowB) in upgradedTables)
        {
            var parts = fullTable.Split('.', 2);
            var quoted = $""" "{parts[0]}"."{parts[1]}" """;

            // Admin confirms both pre-existing rows are intact
            await using (var admin = new NpgsqlConnection(adminConn))
            {
                await admin.OpenAsync();
                await using var cnt = new NpgsqlCommand($"SELECT COUNT(*) FROM {quoted} WHERE id IN (@a, @b);", admin);
                cnt.Parameters.AddWithValue("a", rowA);
                cnt.Parameters.AddWithValue("b", rowB);
                Assert.Equal(2L, (long)(await cnt.ExecuteScalarAsync())!);
            }

            // Tenant A sees rowA and NOT rowB
            await using (var appA = new NpgsqlConnection(appConn))
            {
                await appA.OpenAsync();
                await using var tx = await appA.BeginTransactionAsync();
                await SetLocalTenantAsync(appA, tx, tenantA);
                Assert.Equal(1L, await CountByIdAsync(appA, tx, quoted, rowA));
                Assert.Equal(0L, await CountByIdAsync(appA, tx, quoted, rowB));
                await tx.RollbackAsync();
            }

            // Tenant B sees rowB and NOT rowA
            await using (var appB = new NpgsqlConnection(appConn))
            {
                await appB.OpenAsync();
                await using var tx = await appB.BeginTransactionAsync();
                await SetLocalTenantAsync(appB, tx, tenantB);
                Assert.Equal(1L, await CountByIdAsync(appB, tx, quoted, rowB));
                Assert.Equal(0L, await CountByIdAsync(appB, tx, quoted, rowA));
                await tx.RollbackAsync();
            }

            // Unset (no set_config) sees 0 rows and throws no 22P02
            await using (var appUnset = new NpgsqlConnection(appConn))
            {
                await appUnset.OpenAsync();
                await using var cmd = new NpgsqlCommand($"SELECT COUNT(*) FROM {quoted} WHERE id IN (@a, @b);", appUnset);
                cmd.Parameters.AddWithValue("a", rowA);
                cmd.Parameters.AddWithValue("b", rowB);
                Assert.Equal(0L, (long)(await cmd.ExecuteScalarAsync())!);
            }

            // Empty ('') sees 0 rows and throws no 22P02
            await using (var appEmpty = new NpgsqlConnection(appConn))
            {
                await appEmpty.OpenAsync();
                await using var tx = await appEmpty.BeginTransactionAsync();
                await SetLocalTenantAsync(appEmpty, tx, null);
                await using var cmd = new NpgsqlCommand($"SELECT COUNT(*) FROM {quoted} WHERE id IN (@a, @b);", appEmpty, tx);
                cmd.Parameters.AddWithValue("a", rowA);
                cmd.Parameters.AddWithValue("b", rowB);
                Assert.Equal(0L, (long)(await cmd.ExecuteScalarAsync())!);
                await tx.RollbackAsync();
            }
        }

        output.WriteLine(
            "Genuine upgrade-path test passed: migrated from immediately preceding state across Platform, Core, and Procurement, " +
            "preserved pre-existing data/roles/grants, verified forced RLS + Tenant A/B/unset/empty isolation on all 10 tables, " +
            "preserved outbox_dispatcher_claim, and verified 46 permission sync.");
    }

    private static PlatformDbContext CreatePlatformDbContext(string connectionString, ITenantContext tenantContext)
    {
        var opts = new DbContextOptionsBuilder<PlatformDbContext>()
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history", PlatformDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .Options;
        return new PlatformDbContext(opts, tenantContext);
    }

    private static CoreDbContext CreateCoreDbContext(string connectionString, ITenantContext tenantContext)
    {
        var opts = new DbContextOptionsBuilder<CoreDbContext>()
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history", CoreDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .Options;
        return new CoreDbContext(opts, tenantContext);
    }

    private static ProcurementDbContext CreateProcurementDbContext(string connectionString, ITenantContext tenantContext)
    {
        var opts = new DbContextOptionsBuilder<ProcurementDbContext>()
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history", ProcurementDbContext.Schema))
            .UseSnakeCaseNamingConvention()
            .Options;
        return new ProcurementDbContext(opts, tenantContext);
    }

    private static async Task ProvisionRolesAndSchemasAsync(string adminConn)
    {
        var initSqlPath = FindRepoFile("deploy/docker/initdb/01-roles-schemas.sql");
        var sql = await File.ReadAllTextAsync(initSqlPath);
        sql = sql.Replace("app_dev_pw", AppPassword, StringComparison.Ordinal)
                 .Replace("dispatcher_dev_pw", DispatcherPassword, StringComparison.Ordinal);

        await using var conn = new NpgsqlConnection(adminConn);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, conn);
        await cmd.ExecuteNonQueryAsync();
    }

    private static string FindRepoFile(string relativePath)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, relativePath);
            if (File.Exists(candidate))
            {
                return candidate;
            }

            dir = dir.Parent;
        }

        throw new FileNotFoundException($"Could not locate '{relativePath}' above '{AppContext.BaseDirectory}'.");
    }

    private static async Task<(bool Enabled, bool Forced)> ReadRlsFlagsAsync(NpgsqlConnection admin, string schema, string table)
    {
        await using var cmd = new NpgsqlCommand(
            """
            SELECT c.relrowsecurity, c.relforcerowsecurity
            FROM pg_class c
            JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE n.nspname = @schema AND c.relname = @table AND c.relkind IN ('r', 'p');
            """,
            admin);
        cmd.Parameters.AddWithValue("schema", schema);
        cmd.Parameters.AddWithValue("table", table);
        await using var r = await cmd.ExecuteReaderAsync();
        Assert.True(await r.ReadAsync(), $"Table {schema}.{table} not found in pg_class.");
        return (r.GetBoolean(0), r.GetBoolean(1));
    }

    private static async Task<HashSet<(Guid TenantId, string Code)>> ReadRoleIdentitiesAsync(NpgsqlConnection admin)
    {
        var result = new HashSet<(Guid, string)>();
        await using var cmd = new NpgsqlCommand("SELECT tenant_id, code FROM platform.roles;", admin);
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync())
        {
            result.Add((r.GetGuid(0), r.GetString(1)));
        }

        return result;
    }

    private static async Task<HashSet<string>> ReadAppliedMigrationsAsync(NpgsqlConnection admin, string schema)
    {
        var result = new HashSet<string>(StringComparer.Ordinal);
        await using var cmd = new NpgsqlCommand($"""SELECT migration_id FROM "{schema}"."__ef_migrations_history";""", admin);
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync())
        {
            result.Add(r.GetString(0));
        }

        return result;
    }

    private static async Task<bool> RoleHasPermissionAsync(NpgsqlConnection admin, Guid tenantId, string roleCode, string permissionCode)
    {
        await using var cmd = new NpgsqlCommand(
            """
            SELECT EXISTS (
                SELECT 1
                FROM platform.role_permissions rp
                JOIN platform.roles r ON r.id = rp.role_id AND r.tenant_id = rp.tenant_id
                JOIN platform.permissions p ON p.id = rp.permission_id
                WHERE rp.tenant_id = @t AND r.code = @role AND p.code = @perm
            );
            """,
            admin);
        cmd.Parameters.AddWithValue("t", tenantId);
        cmd.Parameters.AddWithValue("role", roleCode);
        cmd.Parameters.AddWithValue("perm", permissionCode);
        return (bool)(await cmd.ExecuteScalarAsync())!;
    }

    private static async Task SetLocalTenantAsync(NpgsqlConnection conn, NpgsqlTransaction tx, Guid? tenantId)
    {
        await using var cmd = new NpgsqlCommand("SELECT set_config('app.tenant_id', @tid, true);", conn, tx);
        cmd.Parameters.AddWithValue("tid", tenantId?.ToString() ?? string.Empty);
        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task<long> CountByIdAsync(NpgsqlConnection conn, NpgsqlTransaction tx, string quotedTable, Guid id)
    {
        await using var cmd = new NpgsqlCommand($"SELECT COUNT(*) FROM {quotedTable} WHERE id = @id;", conn, tx);
        cmd.Parameters.AddWithValue("id", id);
        return (long)(await cmd.ExecuteScalarAsync())!;
    }
}
