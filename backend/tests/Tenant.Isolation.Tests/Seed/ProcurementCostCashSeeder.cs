using Construction.Core.Contracts.Dtos;
using Construction.Core.Core.Application.Ports;
using Construction.Core.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Construction.Cost.Contracts;
using Construction.Cost.Contracts.EarnedValue;
using Construction.Cost.Core.Application.Budgets;
using Construction.Cost.Core.Application.EarnedValue;
using Construction.Cost.Core.Application.Periods;
using Construction.Kernel;
using Construction.Procurement.Contracts;
using Construction.Procurement.Contracts.Dtos;
using Construction.Procurement.Core.Application.Ports;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Construction.Tenant.Isolation.Tests.Seed;

public sealed record ProcurementCostCashSeedResult(
    Guid BudgetId,
    Guid BudgetTransferId,
    Guid EarnedValueSnapshotId,
    Guid CostPeriodId,
    Guid PurchaseRequestId,
    Guid RfqId,
    Guid PurchaseOrderId,
    Guid GoodsReceiptId,
    Guid SupplierInvoiceId,
    Guid PaymentBatchId,
    Guid ReceivableId,
    Guid DateOverrideId,
    Guid FollowUpId,
    Guid WriteOffId,
    Guid BankStatementId,
    Guid PayableId,
    Guid CashBankAccountId,
    Guid ChequeId,
    Guid CommitmentId,
    Guid PaymentProposalId,
    Guid PayrollPlanId,
    Guid PlannedItemId,
    Guid ReturnNoteId);

public static class ProcurementCostCashSeeder
{
    public static async Task<ProcurementCostCashSeedResult> SeedAsync(
        TenantIsolationFixture fixture,
        Guid tenantId,
        Guid actorId,
        Guid projectId,
        Guid workPackageId,
        Guid costCodeId,
        Guid materialId,
        Guid partyId,
        Guid evidenceFileId,
        string marker,
        CancellationToken ct = default)
    {
        Guid budgetId = Guid.Empty;
        Guid budgetTransferId = Guid.Empty;
        Guid secondCostCodeId = Guid.Empty;
        var earnedValueSnapshotId = Guid.NewGuid();
        Guid costPeriodId = Guid.Empty;
        var purchaseRequestId = Guid.NewGuid();

        // 1. Cost: budget, period, earned value snapshot via domain services.
        await fixture.InTenantScopeAsync(tenantId, async sp =>
        {
            var budgets = sp.GetRequiredService<IBudgetService>();
            var budget = Ok(await budgets.CreateAsync(actorId, new CreateBudgetRequest(projectId), ct));
            budgetId = budget.Id;
        });

        await fixture.InTenantScopeAsync(tenantId, async sp =>
        {
            var coreDb = sp.GetRequiredService<CoreDbContext>();
            secondCostCodeId = await coreDb.CostCodes.AsNoTracking()
                .Where(c => c.Id != costCodeId && c.IsActive && c.IsPostable)
                .OrderBy(c => c.Code)
                .Select(c => (Guid?)c.Id)
                .FirstOrDefaultAsync(ct)
                ?? throw new InvalidOperationException(
                    "Core seed needs at least two postable cost codes for the budget transfer seed.");
        });

        await fixture.InTenantScopeAsync(tenantId, async sp =>
        {
            var budgets = sp.GetRequiredService<IBudgetService>();
            var current = Ok(await budgets.GetAsync(budgetId, ct));
            Ok(await budgets.ReplaceLinesAsync(
                budgetId,
                actorId,
                (uint?)current.RowVersion,
                new BulkBudgetLinesRequest(
                [
                    new BudgetLineInput(workPackageId, costCodeId, 0m, 0m, 0m, 0m, 100000m),
                    new BudgetLineInput(workPackageId, secondCostCodeId, 0m, 0m, 0m, 0m, 0m)
                ]),
                ct));
        });

        await fixture.InTenantScopeAsync(tenantId, async sp =>
        {
            var budgets = sp.GetRequiredService<IBudgetService>();
            var current = Ok(await budgets.GetAsync(budgetId, ct));
            var sourceLineId = current.Lines.Single(l => l.CostCodeId == costCodeId).Id;
            var targetLineId = current.Lines.Single(l => l.CostCodeId == secondCostCodeId).Id;
            var transfers = sp.GetRequiredService<IBudgetTransferService>();
            var tr = Ok(await transfers.CreateAsync(
                actorId,
                budgetId,
                new CreateBudgetTransferRequest(
                    [new BudgetTransferLineInput(sourceLineId, -5000m), new BudgetTransferLineInput(targetLineId, 5000m)],
                    "seed transfer"),
                (uint?)current.RowVersion,
                ct));
            budgetTransferId = tr.Id;
        });

        await fixture.InTenantScopeAsync(tenantId, async sp =>
        {
            var periods = sp.GetRequiredService<ICostPeriodService>();
            var period = Ok(await periods.GetOrCreateAsync(projectId, 2026, 1, actorId, ct));
            costPeriodId = period.Id;
        });

        Guid bankAccountId = Guid.Empty;
        var bankName = "CIB Egypt";
        var accountName = $"Supplier {marker}";
        await fixture.InTenantScopeAsync(tenantId, async sp =>
        {
            var bankSvc = sp.GetRequiredService<IPartyBankAccountService>();
            var created = Ok(await bankSvc.CreateAsync(
                partyId,
                actorId,
                new CreateBankAccountRequest(
                    bankName,
                    accountName,
                    "EGP",
                    Iban: "EG380019000500000000263180002",
                    IsPrimary: true),
                ct));
            bankAccountId = created.Id;
            Ok(await bankSvc.VerifyAsync(
                partyId,
                bankAccountId,
                Guid.NewGuid(),
                new VerifyBankAccountRequest("bank_letter", EvidenceFileId: evidenceFileId),
                DateTimeOffset.UtcNow,
                ct));
        });

        // 2. Procurement read-target tables + Cost EV snapshot + Cash tables via admin SQL (all constraints & RLS intact).
        var rfqId = Guid.NewGuid();
        var poId = Guid.NewGuid();
        var poVerId = Guid.NewGuid();
        var grId = Guid.NewGuid();
        var siId = Guid.NewGuid();
        var pbId = Guid.NewGuid();
        var recId = Guid.NewGuid();
        var dateOverrideId = Guid.NewGuid();
        var followUpId = Guid.NewGuid();
        var writeOffId = Guid.NewGuid();
        var bankStatementId = Guid.NewGuid();
        var bankStatementLineId = Guid.NewGuid();
        var payId = Guid.NewGuid();
        var cashBankAccountId = Guid.NewGuid();
        var chequeId = Guid.NewGuid();
        var commitmentId = Guid.NewGuid();
        var paymentProposalId = Guid.NewGuid();
        var payrollPlanId = Guid.NewGuid();
        var plannedItemId = Guid.NewGuid();
        var returnNoteId = Guid.NewGuid();

        await using (var adminConn = await fixture.OpenAdminConnectionAsync(ct))
        {
            await using (var budCmd = new NpgsqlCommand(
                """
                UPDATE cost.budgets
                SET status = 'approved', is_current = true
                WHERE tenant_id = @tid AND id = @budId;
                """,
                adminConn))
            {
                budCmd.Parameters.AddWithValue("tid", tenantId);
                budCmd.Parameters.AddWithValue("budId", budgetId);
                var updatedBudgets = await budCmd.ExecuteNonQueryAsync(ct);
                if (updatedBudgets != 1)
                {
                    throw new InvalidOperationException(
                        $"Expected 1 cost.budgets row updated for tenant '{tenantId}' budget '{budgetId}', got {updatedBudgets}.");
                }
            }

            await using var cmd = new NpgsqlCommand(
                """
                INSERT INTO cost.earned_value_snapshots
                    (id, tenant_id, project_id, status_date, formula_version, budget_id, budget_version, bac, actual_percent, accrued_cost, ev, cv, created_at, created_by)
                VALUES
                    (@evId, @tid, @pid, DATE '2026-01-20', 'v1', @budId, 1, 100000, 0.25, 25000, 25000, 0, now(), @actor);

                INSERT INTO procurement.purchase_requests
                    (id, tenant_id, project_id, pr_number, requested_by, currency, priority, notes, status, created_at, updated_at)
                VALUES
                    (@prId, @tid, @pid, @prNo, @actor, 'EGP', 'normal', @marker, 'draft', now(), now());

                INSERT INTO procurement.purchase_request_lines
                    (tenant_id, purchase_request_id, id, work_package_id, cost_code_id, material_id, description, is_duplicate, sourcing_route, status, requested_quantity, requested_unit_code, ordered_quantity, ordered_unit_code, received_quantity, received_unit_code, created_at, updated_at, created_by, updated_by)
                VALUES
                    (@tid, @prId, @prLineId, @wpId, @ccId, @matId, @marker, false, 'manual_rfq', 'in_sourcing', 10, 't', 0, 't', 0, 't', now(), now(), @actor, @actor);

                INSERT INTO procurement.supplier_profiles
                    (tenant_id, party_id, party_no, party_kind, name_ar, name_en, core_status, status, delivers_to_sites, created_by, updated_by, created_at, updated_at)
                VALUES
                    (@tid, @partyId, @partyNo, 'company', @marker, @marker, 'active', 'approved', true, @actor, @actor, now(), now())
                ON CONFLICT (tenant_id, party_id) DO NOTHING;

                INSERT INTO procurement.rfqs
                    (id, tenant_id, project_id, rfq_number, title, deadline_at, need_by_date, status, created_by, updated_by, created_at, updated_at)
                VALUES
                    (@rfqId, @tid, @pid, @rfqNo, @marker, now() + interval '14 days', CURRENT_DATE + 21, 'draft', @actor, @actor, now(), now());

                INSERT INTO procurement.purchase_orders
                    (id, tenant_id, project_id, po_number, supplier_id, origin, status, current_version_no, created_by, updated_by, created_at, updated_at)
                VALUES
                    (@poId, @tid, @pid, @poNo, @partyId, 'manual', 'draft', 1, @actor, @actor, now(), now());

                INSERT INTO procurement.purchase_order_versions
                    (id, tenant_id, purchase_order_id, version_no, status, order_date, currency, fx_rate, credit_days, subtotal_amount, header_discount_amount, other_charges_amount, transport_amount, transport_vat_rate_pct, vat_amount, total_amount, base_total_amount, budget_decision, created_at)
                VALUES
                    (@poVerId, @tid, @poId, 1, 'draft', CURRENT_DATE, 'EGP', 1, 30, 1000, 0, 0, 0, 0, 0, 1000, 1000, 'not_checked', now());

                INSERT INTO procurement.goods_receipts
                    (id, tenant_id, client_ref, project_id, purchase_order_id, purchase_order_version_id, supplier_id, grn_number, receipt_date, received_by, status, created_by, updated_by, created_at, updated_at)
                VALUES
                    (@grId, @tid, @grId, @pid, @poId, @poVerId, @partyId, @grnNo, CURRENT_DATE, @actor, 'draft', @actor, @actor, now(), now());

                INSERT INTO procurement.supplier_invoices
                    (id, tenant_id, project_id, purchase_order_id, purchase_order_version_id, supplier_id, invoice_number, supplier_invoice_number, supplier_invoice_number_normalized, invoice_date, due_date, currency, subtotal_amount, tax_amount, printed_gross_amount, deduction_amount, total_amount, amount_paid, status, created_by, updated_by, created_at, updated_at)
                VALUES
                    (@siId, @tid, @pid, @poId, @poVerId, @partyId, @invNo, @supInvNo, @supInvNo, CURRENT_DATE, CURRENT_DATE + 30, 'EGP', 1000, 0, 1000, 0, 1000, 0, 'draft', @actor, @actor, now(), now());

                INSERT INTO procurement.return_notes
                    (id, tenant_id, return_number, project_id, purchase_order_id, goods_receipt_id, supplier_id, status, return_date, reason, total_amount, created_at, created_by, updated_at, updated_by)
                VALUES
                    (@returnNoteId, @tid, @returnNo, @pid, @poId, @grId, @partyId, 'draft', CURRENT_DATE, @marker, 0, now(), @actor, now(), @actor);

                INSERT INTO procurement.payment_batches
                    (id, tenant_id, project_id, batch_number, currency, total_amount, status, created_by, updated_by, created_at, updated_at)
                VALUES
                    (@pbId, @tid, @pid, @pbNo, 'EGP', 1000, 'approved', @actor, @actor, now(), now());

                INSERT INTO procurement.payments
                    (tenant_id, id, payment_batch_id, project_id, supplier_id, payment_number, method, amount, currency, scheduled_date, status, bank_account_id, bank_name_snapshot, account_name_snapshot, created_by, updated_by, created_at, updated_at)
                VALUES
                    (@tid, @pmtId, @pbId, @pid, @partyId, @pmtNo, 'bank_transfer', 1000, 'EGP', CURRENT_DATE, 'scheduled', @bankAcctId, @bankName, @acctName, @actor, @actor, now(), now());

                INSERT INTO procurement.rfq_invitations
                    (tenant_id, rfq_id, id, supplier_id, channel, status)
                VALUES
                    (@tid, @rfqId, @rfqInvId, @partyId, 'email', 'quoted');

                INSERT INTO procurement.rfq_lines
                    (tenant_id, rfq_id, id, purchase_request_line_id, work_package_id, cost_code_id, material_id, description, quantity, unit_code)
                VALUES
                    (@tid, @rfqId, @rfqLineId, @prLineId, @wpId, @ccId, @matId, @marker, 10, 't');

                INSERT INTO procurement.quotes
                    (tenant_id, id, rfq_id, supplier_id, quote_number, revision_no, is_current, is_late, channel, currency, fx_rate, credit_days, advance_pct, discount_amount, transport_amount, other_charges_amount, minimum_order_amount, vat_included, received_on, status)
                VALUES
                    (@tid, @quoteId, @rfqId, @partyId, @quoteNo, 1, true, false, 'email', 'EGP', 1, 30, 0, 0, 0, 0, 0, false, CURRENT_DATE, 'received');

                INSERT INTO procurement.quote_lines
                    (tenant_id, quote_id, id, rfq_id, rfq_line_id, quantity, unit_price, discount_pct, vat_rate_pct, lead_time_days, spec_match)
                VALUES
                    (@tid, @quoteId, @quoteLineId, @rfqId, @rfqLineId, 10, 100, 0, 0, 5, 'match');

                INSERT INTO cash.receivables
                    (id, tenant_id, project_id, source_type, source_id, source_version, expected_date, amount_base, currency, probability_pct, confidence, received, created_by, updated_by)
                VALUES
                    (@recId, @tid, @pid, 'invoice', @recId, 1, CURRENT_DATE + 14, 2500.0000, 'EGP', 100, 'high', false, @actor, @actor);

                INSERT INTO cash.receivable_date_overrides
                    (id, tenant_id, project_id, receivable_id, old_expected_date, new_expected_date, reason, actor_id, created_at)
                VALUES
                    (@dateOverrideId, @tid, @pid, @recId, CURRENT_DATE + 14, CURRENT_DATE + 21, @marker, @actor, now());

                INSERT INTO cash.receivable_follow_ups
                    (id, tenant_id, project_id, receivable_id, status, notes, next_follow_up_date, created_by, created_at, updated_by, updated_at, row_version)
                VALUES
                    (@followUpId, @tid, @pid, @recId, 'open', @marker, CURRENT_DATE + 7, @actor, now(), @actor, now(), 0);

                INSERT INTO cash.receivable_write_offs
                    (id, tenant_id, project_id, receivable_id, amount_base, currency, reason, status, approval_instance_id, requested_by, requested_at, decided_by, decided_at, decision_comment, executed_by, executed_at, row_version)
                VALUES
                    (@writeOffId, @tid, @pid, @recId, 100.0000, 'EGP', @marker, 'pending', NULL, @actor, now(), NULL, NULL, NULL, NULL, NULL, 0);

                INSERT INTO cash.payables
                    (id, tenant_id, project_id, source_type, source_id, source_version, due_date, amount_base, currency, priority, paid, created_by, updated_by)
                VALUES
                    (@payId, @tid, @pid, 'supplier_invoice', @siId, 1, CURRENT_DATE + 14, 1500.0000, 'EGP', 2, false, @actor, @actor);

                INSERT INTO cash.bank_accounts
                    (id, tenant_id, account_name, bank_name, currency, account_number, opening_balance, is_default, is_active, created_by, created_at, updated_by, updated_at)
                VALUES
                    (@cashBankId, @tid, @acctName, @bankName, 'EGP', @cashBankNo, 0, false, true, @actor, now(), @actor, now());

                INSERT INTO cash.bank_statements
                    (id, tenant_id, bank_account_id, statement_reference, file_name, statement_date, currency, opening_balance, closing_balance, net_amount, computed_closing_balance, variance, is_reconciled, line_count, imported_by, imported_at)
                VALUES
                    (@bankStatementId, @tid, @cashBankId, @marker, 'statement.csv', CURRENT_DATE, 'EGP', 0, 100, 100, 100, 0, true, 1, @actor, now());

                INSERT INTO cash.bank_statement_lines
                    (id, tenant_id, statement_id, line_number, transaction_date, description, reference, amount, matched_payable_id, matched_receivable_id, match_type, matched_at, matched_by)
                VALUES
                    (@bankStatementLineId, @tid, @bankStatementId, 1, CURRENT_DATE, @marker, 'REF-1', 100, NULL, NULL, NULL, NULL, NULL);

                INSERT INTO cash.cheques
                    (id, tenant_id, project_id, bank_account_id, direction, cheque_number, bank_name, counterparty_name, amount, currency, issue_date, due_date, status, created_by, created_at, updated_by, updated_at)
                VALUES
                    (@chequeId, @tid, @pid, NULL, 'issued', @chequeNo, @bankName, @marker, 100, 'EGP', CURRENT_DATE, CURRENT_DATE + 30, 'pending', @actor, now(), @actor, now());

                INSERT INTO cash.commitments
                    (id, tenant_id, project_id, source_type, source_id, reference_number, counterparty_name, original_amount, remaining_amount, currency, expected_date, status, created_by, created_at, updated_by, updated_at)
                VALUES
                    (@commitmentId, @tid, @pid, 'manual', NULL, @commitmentRef, @marker, 100, 100, 'EGP', CURRENT_DATE + 10, 'open', @actor, now(), @actor, now());

                INSERT INTO cash.payment_proposals
                    (id, tenant_id, project_id, label, currency, proposed_date, total_amount, status, items_json, created_by, created_at, updated_by, updated_at)
                VALUES
                    (@proposalId, @tid, @pid, @marker, 'EGP', CURRENT_DATE + 5, 100, 'draft', '[]'::jsonb, @actor, now(), @actor, now());

                INSERT INTO cash.payroll_plans
                    (id, tenant_id, project_id, category, label, pay_date, amount, currency, status, created_by, created_at, updated_by, updated_at)
                VALUES
                    (@payrollId, @tid, @pid, 'direct_labor', @marker, CURRENT_DATE + 25, 100, 'EGP', 'planned', @actor, now(), @actor, now());

                INSERT INTO cash.planned_items
                    (id, tenant_id, project_id, direction, category, label, expected_date, amount, currency, confidence, status, created_by, created_at, updated_by, updated_at)
                VALUES
                    (@plannedId, @tid, @pid, 'inflow', 'other', @marker, CURRENT_DATE + 20, 100, 'EGP', 'expected', 'planned', @actor, now(), @actor, now());
                """,
                adminConn);

            cmd.Parameters.AddWithValue("prId", purchaseRequestId);
            cmd.Parameters.AddWithValue("prNo", $"PR-{marker}");
            cmd.Parameters.AddWithValue("evId", earnedValueSnapshotId);
            cmd.Parameters.AddWithValue("budId", budgetId);
            cmd.Parameters.AddWithValue("tid", tenantId);
            cmd.Parameters.AddWithValue("pid", projectId);
            cmd.Parameters.AddWithValue("actor", actorId);
            cmd.Parameters.AddWithValue("partyId", partyId);
            cmd.Parameters.AddWithValue("partyNo", $"SUP-{marker[..6]}");
            cmd.Parameters.AddWithValue("rfqId", rfqId);
            cmd.Parameters.AddWithValue("rfqNo", $"RFQ-{marker}");
            cmd.Parameters.AddWithValue("poId", poId);
            cmd.Parameters.AddWithValue("poNo", $"PO-{marker}");
            cmd.Parameters.AddWithValue("poVerId", poVerId);
            cmd.Parameters.AddWithValue("grId", grId);
            cmd.Parameters.AddWithValue("grnNo", $"GRN-{marker}");
            cmd.Parameters.AddWithValue("siId", siId);
            cmd.Parameters.AddWithValue("invNo", $"INV-{marker}");
            cmd.Parameters.AddWithValue("supInvNo", $"SINV-{marker}");
            cmd.Parameters.AddWithValue("pbId", pbId);
            cmd.Parameters.AddWithValue("pbNo", $"PB-{marker}");
            cmd.Parameters.AddWithValue("pmtId", Guid.NewGuid());
            cmd.Parameters.AddWithValue("pmtNo", $"PMT-{marker}");
            cmd.Parameters.AddWithValue("bankAcctId", bankAccountId);
            cmd.Parameters.AddWithValue("bankName", bankName);
            cmd.Parameters.AddWithValue("acctName", accountName);
            cmd.Parameters.AddWithValue("rfqInvId", Guid.NewGuid());
            cmd.Parameters.AddWithValue("rfqLineId", Guid.NewGuid());
            cmd.Parameters.AddWithValue("prLineId", Guid.NewGuid());
            cmd.Parameters.AddWithValue("wpId", workPackageId);
            cmd.Parameters.AddWithValue("ccId", costCodeId);
            cmd.Parameters.AddWithValue("matId", materialId);
            cmd.Parameters.AddWithValue("quoteId", Guid.NewGuid());
            cmd.Parameters.AddWithValue("quoteLineId", Guid.NewGuid());
            cmd.Parameters.AddWithValue("quoteNo", $"QT-{marker}");
            cmd.Parameters.AddWithValue("recId", recId);
            cmd.Parameters.AddWithValue("dateOverrideId", dateOverrideId);
            cmd.Parameters.AddWithValue("followUpId", followUpId);
            cmd.Parameters.AddWithValue("writeOffId", writeOffId);
            cmd.Parameters.AddWithValue("bankStatementId", bankStatementId);
            cmd.Parameters.AddWithValue("bankStatementLineId", bankStatementLineId);
            cmd.Parameters.AddWithValue("payId", payId);
            cmd.Parameters.AddWithValue("marker", marker);
            cmd.Parameters.AddWithValue("cashBankId", cashBankAccountId);
            cmd.Parameters.AddWithValue("cashBankNo", $"CASH-{marker}");
            cmd.Parameters.AddWithValue("chequeId", chequeId);
            cmd.Parameters.AddWithValue("chequeNo", $"CHQ-{marker}");
            cmd.Parameters.AddWithValue("commitmentId", commitmentId);
            cmd.Parameters.AddWithValue("commitmentRef", $"CMT-{marker}");
            cmd.Parameters.AddWithValue("proposalId", paymentProposalId);
            cmd.Parameters.AddWithValue("payrollId", payrollPlanId);
            cmd.Parameters.AddWithValue("plannedId", plannedItemId);
            cmd.Parameters.AddWithValue("returnNoteId", returnNoteId);
            cmd.Parameters.AddWithValue("returnNo", $"RN-{marker}");
            await cmd.ExecuteNonQueryAsync(ct);
        }

        return new ProcurementCostCashSeedResult(
            budgetId,
            budgetTransferId,
            earnedValueSnapshotId,
            costPeriodId,
            purchaseRequestId,
            rfqId,
            poId,
            grId,
            siId,
            pbId,
            recId,
            dateOverrideId,
            followUpId,
            writeOffId,
            bankStatementId,
            payId,
            cashBankAccountId,
            chequeId,
            commitmentId,
            paymentProposalId,
            payrollPlanId,
            plannedItemId,
            returnNoteId);
    }

    private static T Ok<T>(Result<T> result) =>
        result.IsSuccess
            ? result.Value
            : throw new InvalidOperationException($"{result.Error.Code}: {result.Error.Message}");
}
