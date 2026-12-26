using System.Net;
using System.Text.Json;
using Construction.Tenant.Isolation.Tests.Seed;
using Xunit;
using Xunit.Abstractions;

namespace Construction.Tenant.Isolation.Tests;

[Collection(TenantIsolationTestGroup.Name)]
public sealed class ApiTenantIsolationTests(
    TenantIsolationFixture fixture,
    ITestOutputHelper output)
{
    private enum IsolationKind
    {
        ListOrAggregateOwn,
        ProjectScopedListOrAggregate,
        SingleResource,
        UserSpecific
    }

    private sealed record EndpointIsolationCase(
        string RoutePattern,
        IsolationKind Kind,
        Func<TenantSeedData, string> BuildOwnUrl,
        Func<TenantSeedData, TenantSeedData, string> BuildCrossTenantUrl,
        Func<TenantSeedData, Guid?>? ExpectedOwnId = null);

    private static readonly IReadOnlyList<EndpointIsolationCase> Cases =
    [
        // Cash (6)
        new("/api/v1/cash/receivables", IsolationKind.ListOrAggregateOwn,
            t => "/api/v1/cash/receivables",
            (a, _) => $"/api/v1/cash/receivables?projectId={a.ProjectId}",
            t => t.ReceivableId),
        new("/api/v1/cash/receivables/{id:guid}", IsolationKind.SingleResource,
            t => $"/api/v1/cash/receivables/{t.ReceivableId}",
            (a, _) => $"/api/v1/cash/receivables/{a.ReceivableId}",
            t => t.ReceivableId),
        new("/api/v1/cash/payables", IsolationKind.ListOrAggregateOwn,
            t => "/api/v1/cash/payables",
            (a, _) => $"/api/v1/cash/payables?projectId={a.ProjectId}",
            t => t.PayableId),
        new("/api/v1/cash/payables/{id:guid}", IsolationKind.SingleResource,
            t => $"/api/v1/cash/payables/{t.PayableId}",
            (a, _) => $"/api/v1/cash/payables/{a.PayableId}",
            t => t.PayableId),
        new("/api/v1/cash/payables/{id:guid}/history", IsolationKind.SingleResource,
            t => $"/api/v1/cash/payables/{t.PayableId}/history",
            (a, _) => $"/api/v1/cash/payables/{a.PayableId}/history"),
        new("/api/v1/cash/forecast", IsolationKind.ProjectScopedListOrAggregate,
            t => $"/api/v1/cash/forecast?projectId={t.ProjectId}",
            (a, _) => $"/api/v1/cash/forecast?projectId={a.ProjectId}"),
        new("/api/v1/cash/forecast/consolidated", IsolationKind.ProjectScopedListOrAggregate,
            t => $"/api/v1/cash/forecast/consolidated?projectIds={t.ProjectId}",
            (a, _) => $"/api/v1/cash/forecast/consolidated?projectIds={a.ProjectId}"),
        new("/api/v1/cash/forecast/settings", IsolationKind.ProjectScopedListOrAggregate,
            t => $"/api/v1/cash/forecast/settings?projectId={t.ProjectId}",
            (a, _) => $"/api/v1/cash/forecast/settings?projectId={a.ProjectId}"),
        new("/api/v1/cash/receivables/{id:guid}/history", IsolationKind.SingleResource,
            t => $"/api/v1/cash/receivables/{t.ReceivableId}/history",
            (a, _) => $"/api/v1/cash/receivables/{a.ReceivableId}/history"),
        new("/api/v1/cash/aging/receivables", IsolationKind.ProjectScopedListOrAggregate,
            t => $"/api/v1/cash/aging/receivables?projectId={t.ProjectId}",
            (a, _) => $"/api/v1/cash/aging/receivables?projectId={a.ProjectId}"),
        new("/api/v1/cash/aging/payables", IsolationKind.ProjectScopedListOrAggregate,
            t => $"/api/v1/cash/aging/payables?projectId={t.ProjectId}",
            (a, _) => $"/api/v1/cash/aging/payables?projectId={a.ProjectId}"),
        new("/api/v1/cash/bank-accounts", IsolationKind.ListOrAggregateOwn,
            _ => "/api/v1/cash/bank-accounts",
            (_, _) => "/api/v1/cash/bank-accounts",
            t => t.CashBankAccountId),
        new("/api/v1/cash/bank-accounts/{id:guid}", IsolationKind.SingleResource,
            t => $"/api/v1/cash/bank-accounts/{t.CashBankAccountId}",
            (a, _) => $"/api/v1/cash/bank-accounts/{a.CashBankAccountId}",
            t => t.CashBankAccountId),
        new("/api/v1/cash/bank-statements", IsolationKind.ListOrAggregateOwn,
            _ => "/api/v1/cash/bank-statements",
            (_, _) => "/api/v1/cash/bank-statements",
            t => t.BankStatementId),
        new("/api/v1/cash/bank-statements/{id:guid}", IsolationKind.SingleResource,
            t => $"/api/v1/cash/bank-statements/{t.BankStatementId}",
            (a, _) => $"/api/v1/cash/bank-statements/{a.BankStatementId}",
            t => t.BankStatementId),
        new("/api/v1/cash/bank-statements/{id:guid}/export", IsolationKind.SingleResource,
            t => $"/api/v1/cash/bank-statements/{t.BankStatementId}/export?format=csv",
            (a, _) => $"/api/v1/cash/bank-statements/{a.BankStatementId}/export?format=csv",
            t => t.BankStatementId),
        new("/api/v1/cash/receivables/{id:guid}/date-overrides", IsolationKind.SingleResource,
            t => $"/api/v1/cash/receivables/{t.ReceivableId}/date-overrides",
            (a, _) => $"/api/v1/cash/receivables/{a.ReceivableId}/date-overrides",
            t => t.DateOverrideId),
        new("/api/v1/cash/receivables/{id:guid}/follow-ups", IsolationKind.SingleResource,
            t => $"/api/v1/cash/receivables/{t.ReceivableId}/follow-ups",
            (a, _) => $"/api/v1/cash/receivables/{a.ReceivableId}/follow-ups",
            t => t.FollowUpId),
        new("/api/v1/cash/receivables/{id:guid}/write-offs", IsolationKind.SingleResource,
            t => $"/api/v1/cash/receivables/{t.ReceivableId}/write-offs",
            (a, _) => $"/api/v1/cash/receivables/{a.ReceivableId}/write-offs",
            t => t.WriteOffId),
        new("/api/v1/cash/cheques", IsolationKind.ProjectScopedListOrAggregate,
            t => $"/api/v1/cash/cheques?projectId={t.ProjectId}",
            (a, _) => $"/api/v1/cash/cheques?projectId={a.ProjectId}",
            t => t.ChequeId),
        new("/api/v1/cash/cheques/{id:guid}", IsolationKind.SingleResource,
            t => $"/api/v1/cash/cheques/{t.ChequeId}",
            (a, _) => $"/api/v1/cash/cheques/{a.ChequeId}",
            t => t.ChequeId),
        new("/api/v1/cash/commitments", IsolationKind.ProjectScopedListOrAggregate,
            t => $"/api/v1/cash/commitments?projectId={t.ProjectId}",
            (a, _) => $"/api/v1/cash/commitments?projectId={a.ProjectId}",
            t => t.CommitmentId),
        new("/api/v1/cash/commitments/{id:guid}", IsolationKind.SingleResource,
            t => $"/api/v1/cash/commitments/{t.CommitmentId}",
            (a, _) => $"/api/v1/cash/commitments/{a.CommitmentId}",
            t => t.CommitmentId),
        new("/api/v1/cash/payment-proposals", IsolationKind.ProjectScopedListOrAggregate,
            t => $"/api/v1/cash/payment-proposals?projectId={t.ProjectId}",
            (a, _) => $"/api/v1/cash/payment-proposals?projectId={a.ProjectId}",
            t => t.PaymentProposalId),
        new("/api/v1/cash/payment-proposals/{id:guid}", IsolationKind.SingleResource,
            t => $"/api/v1/cash/payment-proposals/{t.PaymentProposalId}",
            (a, _) => $"/api/v1/cash/payment-proposals/{a.PaymentProposalId}",
            t => t.PaymentProposalId),
        new("/api/v1/cash/payroll-plans", IsolationKind.ProjectScopedListOrAggregate,
            t => $"/api/v1/cash/payroll-plans?projectId={t.ProjectId}",
            (a, _) => $"/api/v1/cash/payroll-plans?projectId={a.ProjectId}",
            t => t.PayrollPlanId),
        new("/api/v1/cash/payroll-plans/{id:guid}", IsolationKind.SingleResource,
            t => $"/api/v1/cash/payroll-plans/{t.PayrollPlanId}",
            (a, _) => $"/api/v1/cash/payroll-plans/{a.PayrollPlanId}",
            t => t.PayrollPlanId),
        new("/api/v1/cash/planned-items", IsolationKind.ProjectScopedListOrAggregate,
            t => $"/api/v1/cash/planned-items?projectId={t.ProjectId}",
            (a, _) => $"/api/v1/cash/planned-items?projectId={a.ProjectId}",
            t => t.PlannedItemId),
        new("/api/v1/cash/planned-items/{id:guid}", IsolationKind.SingleResource,
            t => $"/api/v1/cash/planned-items/{t.PlannedItemId}",
            (a, _) => $"/api/v1/cash/planned-items/{a.PlannedItemId}",
            t => t.PlannedItemId),

        // Core (41)
        new("/api/v1/core/company-settings", IsolationKind.ListOrAggregateOwn,
            _ => "/api/v1/core/company-settings",
            (_, _) => "/api/v1/core/company-settings"),
        new("/api/v1/core/currencies", IsolationKind.ListOrAggregateOwn,
            _ => "/api/v1/core/currencies",
            (_, _) => "/api/v1/core/currencies"),
        new("/api/v1/core/exchange-rates", IsolationKind.ListOrAggregateOwn,
            _ => "/api/v1/core/exchange-rates",
            (_, _) => "/api/v1/core/exchange-rates"),
        new("/api/v1/core/exchange-rates/resolve", IsolationKind.ListOrAggregateOwn,
            _ => "/api/v1/core/exchange-rates/resolve?from=USD&to=EGP&date=2026-06-01",
            (_, _) => "/api/v1/core/exchange-rates/resolve?from=USD&to=EGP&date=2026-06-01"),
        new("/api/v1/core/fiscal-periods", IsolationKind.ListOrAggregateOwn,
            _ => "/api/v1/core/fiscal-periods",
            (_, _) => "/api/v1/core/fiscal-periods"),
        new("/api/v1/core/fiscal-years", IsolationKind.ListOrAggregateOwn,
            _ => "/api/v1/core/fiscal-years",
            (_, _) => "/api/v1/core/fiscal-years"),
        new("/api/v1/core/holidays", IsolationKind.ListOrAggregateOwn,
            _ => "/api/v1/core/holidays",
            (_, _) => "/api/v1/core/holidays"),
        new("/api/v1/core/tax-codes", IsolationKind.ListOrAggregateOwn,
            _ => "/api/v1/core/tax-codes",
            (_, _) => "/api/v1/core/tax-codes"),
        new("/api/v1/core/tax-codes/resolve", IsolationKind.ListOrAggregateOwn,
            _ => "/api/v1/core/tax-codes/resolve?code=VAT14&date=2026-06-01",
            (_, _) => "/api/v1/core/tax-codes/resolve?code=VAT14&date=2026-06-01"),
        new("/api/v1/core/cost-codes", IsolationKind.ListOrAggregateOwn,
            _ => "/api/v1/core/cost-codes",
            (_, _) => "/api/v1/core/cost-codes"),
        new("/api/v1/core/cost-codes/tree", IsolationKind.ListOrAggregateOwn,
            _ => "/api/v1/core/cost-codes/tree",
            (_, _) => "/api/v1/core/cost-codes/tree"),
        new("/api/v1/core/cost-codes/{id:guid}", IsolationKind.SingleResource,
            t => $"/api/v1/core/cost-codes/{t.CostCodeId}",
            (a, _) => $"/api/v1/core/cost-codes/{a.CostCodeId}",
            t => t.CostCodeId),
        new("/api/v1/core/cost-codes/{id:guid}/usage", IsolationKind.SingleResource,
            t => $"/api/v1/core/cost-codes/{t.CostCodeId}/usage",
            (a, _) => $"/api/v1/core/cost-codes/{a.CostCodeId}/usage"),
        new("/api/v1/core/material-categories", IsolationKind.ListOrAggregateOwn,
            _ => "/api/v1/core/material-categories",
            (_, _) => "/api/v1/core/material-categories",
            t => t.MaterialCategoryId),
        new("/api/v1/core/material-categories/{id:guid}/attributes", IsolationKind.ProjectScopedListOrAggregate,
            t => $"/api/v1/core/material-categories/{t.MaterialCategoryId}/attributes",
            (a, _) => $"/api/v1/core/material-categories/{a.MaterialCategoryId}/attributes"),
        new("/api/v1/core/materials", IsolationKind.ListOrAggregateOwn,
            _ => "/api/v1/core/materials",
            (_, _) => "/api/v1/core/materials",
            t => t.MaterialId),
        new("/api/v1/core/materials/{id:guid}", IsolationKind.SingleResource,
            t => $"/api/v1/core/materials/{t.MaterialId}",
            (a, _) => $"/api/v1/core/materials/{a.MaterialId}",
            t => t.MaterialId),
        new("/api/v1/core/parties", IsolationKind.ListOrAggregateOwn,
            _ => "/api/v1/core/parties",
            (_, _) => "/api/v1/core/parties",
            t => t.PartyId),
        new("/api/v1/core/parties/{id:guid}", IsolationKind.SingleResource,
            t => $"/api/v1/core/parties/{t.PartyId}",
            (a, _) => $"/api/v1/core/parties/{a.PartyId}",
            t => t.PartyId),
        new("/api/v1/core/parties/{id:guid}/block-history", IsolationKind.ProjectScopedListOrAggregate,
            t => $"/api/v1/core/parties/{t.PartyId}/block-history",
            (a, _) => $"/api/v1/core/parties/{a.PartyId}/block-history"),
        new("/api/v1/core/parties/{id:guid}/scopes", IsolationKind.ProjectScopedListOrAggregate,
            t => $"/api/v1/core/parties/{t.PartyId}/scopes",
            (a, _) => $"/api/v1/core/parties/{a.PartyId}/scopes"),
        new("/api/v1/core/parties/{id:guid}/bank-accounts", IsolationKind.ProjectScopedListOrAggregate,
            t => $"/api/v1/core/parties/{t.PartyId}/bank-accounts",
            (a, _) => $"/api/v1/core/parties/{a.PartyId}/bank-accounts"),
        new("/api/v1/core/party-duplicates", IsolationKind.ListOrAggregateOwn,
            _ => "/api/v1/core/party-duplicates",
            (_, _) => "/api/v1/core/party-duplicates",
            t => t.PartyDuplicateCandidateId),
        new("/api/v1/core/merge-log", IsolationKind.ListOrAggregateOwn,
            _ => "/api/v1/core/merge-log",
            (_, _) => "/api/v1/core/merge-log",
            t => t.PartyMergeLogId),
        new("/api/v1/core/projects/{id:guid}/members", IsolationKind.ProjectScopedListOrAggregate,
            t => $"/api/v1/core/projects/{t.ProjectId}/members",
            (a, _) => $"/api/v1/core/projects/{a.ProjectId}/members"),
        new("/api/v1/core/projects/{id:guid}", IsolationKind.SingleResource,
            t => $"/api/v1/core/projects/{t.ProjectId}",
            (a, _) => $"/api/v1/core/projects/{a.ProjectId}",
            t => t.ProjectId),
        new("/api/v1/core/projects", IsolationKind.ListOrAggregateOwn,
            _ => "/api/v1/core/projects",
            (_, _) => "/api/v1/core/projects",
            t => t.ProjectId),
        new("/api/v1/core/trades", IsolationKind.ListOrAggregateOwn,
            _ => "/api/v1/core/trades",
            (_, _) => "/api/v1/core/trades"),
        new("/api/v1/core/trade-templates", IsolationKind.ListOrAggregateOwn,
            _ => "/api/v1/core/trade-templates",
            (_, _) => "/api/v1/core/trade-templates"),
        new("/api/v1/core/trade-templates/{id:guid}", IsolationKind.SingleResource,
            t => $"/api/v1/core/trade-templates/{t.TradeTemplateId}",
            (a, _) => $"/api/v1/core/trade-templates/{a.TradeTemplateId}",
            t => t.TradeTemplateId),
        new("/api/v1/core/projects/{id:guid}/setup", IsolationKind.SingleResource,
            t => $"/api/v1/core/projects/{t.ProjectId}/setup",
            (a, _) => $"/api/v1/core/projects/{a.ProjectId}/setup"),
        new("/api/v1/core/projects/{id:guid}/setup-steps", IsolationKind.ProjectScopedListOrAggregate,
            t => $"/api/v1/core/projects/{t.ProjectId}/setup-steps",
            (a, _) => $"/api/v1/core/projects/{a.ProjectId}/setup-steps"),
        new("/api/v1/core/projects/{id:guid}/readiness", IsolationKind.SingleResource,
            t => $"/api/v1/core/projects/{t.ProjectId}/readiness",
            (a, _) => $"/api/v1/core/projects/{a.ProjectId}/readiness"),
        new("/api/v1/core/units", IsolationKind.ListOrAggregateOwn,
            _ => "/api/v1/core/units",
            (_, _) => "/api/v1/core/units"),
        new("/api/v1/core/units/{id:guid}", IsolationKind.SingleResource,
            t => $"/api/v1/core/units/{t.UnitId}",
            (a, _) => $"/api/v1/core/units/{a.UnitId}",
            t => t.UnitId),
        new("/api/v1/core/unit-conversions", IsolationKind.ListOrAggregateOwn,
            _ => "/api/v1/core/unit-conversions",
            (_, _) => "/api/v1/core/unit-conversions"),
        new("/api/v1/core/work-packages/validate", IsolationKind.ProjectScopedListOrAggregate,
            t => $"/api/v1/core/work-packages/validate?projectId={t.ProjectId}&workPackageId={t.WorkPackageId}&costCodeId={t.CostCodeId}",
            (a, _) => $"/api/v1/core/work-packages/validate?projectId={a.ProjectId}&workPackageId={a.WorkPackageId}&costCodeId={a.CostCodeId}"),
        new("/api/v1/core/work-packages/{id:guid}", IsolationKind.SingleResource,
            t => $"/api/v1/core/work-packages/{t.WorkPackageId}",
            (a, _) => $"/api/v1/core/work-packages/{a.WorkPackageId}",
            t => t.WorkPackageId),
        new("/api/v1/core/projects/{projectId:guid}/work-packages", IsolationKind.ProjectScopedListOrAggregate,
            t => $"/api/v1/core/projects/{t.ProjectId}/work-packages",
            (a, _) => $"/api/v1/core/projects/{a.ProjectId}/work-packages"),
        new("/api/v1/core/work-packages", IsolationKind.ListOrAggregateOwn,
            _ => "/api/v1/core/work-packages",
            (a, _) => $"/api/v1/core/work-packages?projectId={a.ProjectId}",
            t => t.WorkPackageId),
        new("/api/v1/core/projects/{id:guid}/zones", IsolationKind.ProjectScopedListOrAggregate,
            t => $"/api/v1/core/projects/{t.ProjectId}/zones",
            (a, _) => $"/api/v1/core/projects/{a.ProjectId}/zones",
            t => t.ZoneId),
        new("/api/v1/core/zones/{zid:guid}", IsolationKind.SingleResource,
            t => $"/api/v1/core/zones/{t.ZoneId}",
            (a, _) => $"/api/v1/core/zones/{a.ZoneId}",
            t => t.ZoneId),

        // Core extras
        new("/api/v1/core/lookups", IsolationKind.ListOrAggregateOwn,
            _ => "/api/v1/core/lookups",
            (_, _) => "/api/v1/core/lookups"),
        new("/api/v1/core/reference-usage", IsolationKind.ListOrAggregateOwn,
            _ => "/api/v1/core/reference-usage",
            (_, _) => "/api/v1/core/reference-usage"),
        // Cost (14)
        new("/api/v1/cost/budgets", IsolationKind.ProjectScopedListOrAggregate,
            t => $"/api/v1/cost/budgets?projectId={t.ProjectId}",
            (a, _) => $"/api/v1/cost/budgets?projectId={a.ProjectId}",
            t => t.BudgetId),
        new("/api/v1/cost/budgets/{id:guid}", IsolationKind.SingleResource,
            t => $"/api/v1/cost/budgets/{t.BudgetId}",
            (a, _) => $"/api/v1/cost/budgets/{a.BudgetId}",
            t => t.BudgetId),
        new("/api/v1/cost/budgets/{id:guid}/compare/{otherId:guid}", IsolationKind.SingleResource,
            t => $"/api/v1/cost/budgets/{t.BudgetId}/compare/{t.BudgetId}",
            (a, _) => $"/api/v1/cost/budgets/{a.BudgetId}/compare/{a.BudgetId}",
            t => t.BudgetId),
        new("/api/v1/cost/budgets/{budgetId:guid}/transfers", IsolationKind.SingleResource,
            t => $"/api/v1/cost/budgets/{t.BudgetId}/transfers",
            (a, _) => $"/api/v1/cost/budgets/{a.BudgetId}/transfers",
            t => t.BudgetId),
        new("/api/v1/cost/budgets/{budgetId:guid}/transfers/{transferId:guid}", IsolationKind.SingleResource,
            t => $"/api/v1/cost/budgets/{t.BudgetId}/transfers/{t.BudgetTransferId}",
            (a, _) => $"/api/v1/cost/budgets/{a.BudgetId}/transfers/{a.BudgetTransferId}",
            t => t.BudgetTransferId),
        new("/api/v1/cost/earned-value", IsolationKind.ProjectScopedListOrAggregate,
            t => $"/api/v1/cost/earned-value?projectId={t.ProjectId}",
            (a, _) => $"/api/v1/cost/earned-value?projectId={a.ProjectId}"),
        new("/api/v1/cost/earned-value/s-curve", IsolationKind.ProjectScopedListOrAggregate,
            t => $"/api/v1/cost/earned-value/s-curve?projectId={t.ProjectId}",
            (a, _) => $"/api/v1/cost/earned-value/s-curve?projectId={a.ProjectId}"),
        new("/api/v1/cost/earned-value/snapshots/{id:guid}", IsolationKind.SingleResource,
            t => $"/api/v1/cost/earned-value/snapshots/{t.EarnedValueSnapshotId}",
            (a, _) => $"/api/v1/cost/earned-value/snapshots/{a.EarnedValueSnapshotId}",
            t => t.EarnedValueSnapshotId),
        new("/api/v1/cost/earned-value/snapshots", IsolationKind.ProjectScopedListOrAggregate,
            t => $"/api/v1/cost/earned-value/snapshots?projectId={t.ProjectId}",
            (a, _) => $"/api/v1/cost/earned-value/snapshots?projectId={a.ProjectId}",
            t => t.EarnedValueSnapshotId),
        new("/api/v1/cost/ledger", IsolationKind.ListOrAggregateOwn,
            t => $"/api/v1/cost/ledger?projectId={t.ProjectId}",
            (a, _) => $"/api/v1/cost/ledger?projectId={a.ProjectId}"),
        new("/api/v1/cost/ledger/summary", IsolationKind.ProjectScopedListOrAggregate,
            t => $"/api/v1/cost/ledger/summary?projectId={t.ProjectId}",
            (a, _) => $"/api/v1/cost/ledger/summary?projectId={a.ProjectId}"),
        new("/api/v1/cost/ledger/unallocated", IsolationKind.ProjectScopedListOrAggregate,
            t => $"/api/v1/cost/ledger/unallocated?projectId={t.ProjectId}",
            (a, _) => $"/api/v1/cost/ledger/unallocated?projectId={a.ProjectId}"),
        new("/api/v1/cost/financials/work-packages", IsolationKind.ProjectScopedListOrAggregate,
            t => $"/api/v1/cost/financials/work-packages?projectId={t.ProjectId}",
            (a, _) => $"/api/v1/cost/financials/work-packages?projectId={a.ProjectId}"),
        new("/api/v1/cost/financials/cost-codes", IsolationKind.ProjectScopedListOrAggregate,
            t => $"/api/v1/cost/financials/cost-codes?projectId={t.ProjectId}",
            (a, _) => $"/api/v1/cost/financials/cost-codes?projectId={a.ProjectId}"),
        new("/api/v1/cost/posting-suspense", IsolationKind.ProjectScopedListOrAggregate,
            t => $"/api/v1/cost/posting-suspense?projectId={t.ProjectId}",
            (a, _) => $"/api/v1/cost/posting-suspense?projectId={a.ProjectId}"),
        new("/api/v1/cost/periods", IsolationKind.ProjectScopedListOrAggregate,
            t => $"/api/v1/cost/periods?projectId={t.ProjectId}",
            (a, _) => $"/api/v1/cost/periods?projectId={a.ProjectId}",
            t => t.CostPeriodId),
        new("/api/v1/cost/periods/{id:guid}", IsolationKind.SingleResource,
            t => $"/api/v1/cost/periods/{t.CostPeriodId}",
            (a, _) => $"/api/v1/cost/periods/{a.CostPeriodId}",
            t => t.CostPeriodId),

        // Docs (2)
        new("/api/v1/docs/documents", IsolationKind.ListOrAggregateOwn,
            _ => "/api/v1/docs/documents",
            (a, _) => $"/api/v1/docs/documents?projectId={a.ProjectId}",
            t => t.DocumentId),
        new("/api/v1/docs/documents/{id:guid}", IsolationKind.SingleResource,
            t => $"/api/v1/docs/documents/{t.DocumentId}",
            (a, _) => $"/api/v1/docs/documents/{a.DocumentId}",
            t => t.DocumentId),

        new("/api/v1/variations", IsolationKind.ListOrAggregateOwn,
            _ => "/api/v1/variations",
            (a, _) => $"/api/v1/variations?projectId={a.ProjectId}"),
        // Contracts (15)
        new("/api/v1/contracts", IsolationKind.ListOrAggregateOwn,
            t => $"/api/v1/contracts?projectId={t.ProjectId}",
            (a, _) => $"/api/v1/contracts?projectId={a.ProjectId}",
            t => t.ContractId),
        new("/api/v1/contracts/{id:guid}", IsolationKind.SingleResource,
            t => $"/api/v1/contracts/{t.ContractId}",
            (a, _) => $"/api/v1/contracts/{a.ContractId}",
            t => t.ContractId),
        new("/api/v1/contracts/{id:guid}/versions", IsolationKind.ProjectScopedListOrAggregate,
            t => $"/api/v1/contracts/{t.ContractId}/versions",
            (a, _) => $"/api/v1/contracts/{a.ContractId}/versions",
            t => t.ContractVersionId),
        new("/api/v1/contracts/{contractId:guid}/boq-items", IsolationKind.ProjectScopedListOrAggregate,
            t => $"/api/v1/contracts/{t.ContractId}/boq-items",
            (a, _) => $"/api/v1/contracts/{a.ContractId}/boq-items",
            t => t.BoqItemId),
        new("/api/v1/contracts/{contractId:guid}/boq-mapping-gaps", IsolationKind.SingleResource,
            t => $"/api/v1/contracts/{t.ContractId}/boq-mapping-gaps",
            (a, _) => $"/api/v1/contracts/{a.ContractId}/boq-mapping-gaps",
            t => t.BoqItemId),
        new("/api/v1/contracts/{contractId:guid}/boq-imports/{batchId:guid}/preview", IsolationKind.SingleResource,
            t => $"/api/v1/contracts/{t.ContractId}/boq-imports/{t.BoqImportBatchId}/preview",
            (a, _) => $"/api/v1/contracts/{a.ContractId}/boq-imports/{a.BoqImportBatchId}/preview",
            t => t.BoqImportBatchId),
        new("/api/v1/contracts/{contractId:guid}/measurement-sheets", IsolationKind.ProjectScopedListOrAggregate,
            t => $"/api/v1/contracts/{t.ContractId}/measurement-sheets",
            (a, _) => $"/api/v1/contracts/{a.ContractId}/measurement-sheets",
            t => t.MeasurementSheetId),
        new("/api/v1/measurement-sheets/{sheetId:guid}/lines", IsolationKind.ProjectScopedListOrAggregate,
            t => $"/api/v1/measurement-sheets/{t.MeasurementSheetId}/lines",
            (a, _) => $"/api/v1/measurement-sheets/{a.MeasurementSheetId}/lines",
            t => t.BoqItemId),
        new("/api/v1/contracts/{contractId:guid}/payment-applications", IsolationKind.ProjectScopedListOrAggregate,
            t => $"/api/v1/contracts/{t.ContractId}/payment-applications",
            (a, _) => $"/api/v1/contracts/{a.ContractId}/payment-applications",
            t => t.PaymentApplicationId),
        new("/api/v1/payment-applications", IsolationKind.ListOrAggregateOwn,
            t => $"/api/v1/payment-applications?projectId={t.ProjectId}",
            (a, _) => $"/api/v1/payment-applications?projectId={a.ProjectId}",
            t => t.PaymentApplicationId),
        new("/api/v1/payment-applications/{applicationId:guid}", IsolationKind.SingleResource,
            t => $"/api/v1/payment-applications/{t.PaymentApplicationId}",
            (a, _) => $"/api/v1/payment-applications/{a.PaymentApplicationId}",
            t => t.PaymentApplicationId),
        new("/api/v1/payment-applications/{applicationId:guid}/readiness", IsolationKind.SingleResource,
            t => $"/api/v1/payment-applications/{t.PaymentApplicationId}/readiness",
            (a, _) => $"/api/v1/payment-applications/{a.PaymentApplicationId}/readiness"),
        new("/api/v1/payment-applications/{applicationId:guid}/history", IsolationKind.SingleResource,
            t => $"/api/v1/payment-applications/{t.PaymentApplicationId}/history",
            (a, _) => $"/api/v1/payment-applications/{a.PaymentApplicationId}/history"),
        new("/api/v1/measurement-sheets/{sheetId:guid}/revisions", IsolationKind.SingleResource,
            t => $"/api/v1/measurement-sheets/{t.MeasurementSheetId}/revisions",
            (a, _) => $"/api/v1/measurement-sheets/{a.MeasurementSheetId}/revisions"),
        new("/api/v1/contracts/{contractId:guid}/variations", IsolationKind.ProjectScopedListOrAggregate,
            t => $"/api/v1/contracts/{t.ContractId}/variations",
            (a, _) => $"/api/v1/contracts/{a.ContractId}/variations",
            t => t.VariationId),
        new("/api/v1/variations/{id:guid}", IsolationKind.SingleResource,
            t => $"/api/v1/variations/{t.VariationId}",
            (a, _) => $"/api/v1/variations/{a.VariationId}",
            t => t.VariationId),
        new("/api/v1/certificates/{certificateId:guid}", IsolationKind.SingleResource,
            t => $"/api/v1/certificates/{t.CertificateId}",
            (a, _) => $"/api/v1/certificates/{a.CertificateId}",
            t => t.CertificateId),
        new("/api/v1/contracts/{id:guid}/retention", IsolationKind.SingleResource,
            t => $"/api/v1/contracts/{t.ContractId}/retention",
            (a, _) => $"/api/v1/contracts/{a.ContractId}/retention",
            t => t.ContractId),
        new("/api/v1/contracts/{id:guid}/retention/ledger", IsolationKind.SingleResource,
            t => $"/api/v1/contracts/{t.ContractId}/retention/ledger",
            (a, _) => $"/api/v1/contracts/{a.ContractId}/retention/ledger"),
        new("/api/v1/guarantees", IsolationKind.ListOrAggregateOwn,
            t => $"/api/v1/guarantees?filter[contractId]={t.ContractId}",
            (a, _) => $"/api/v1/guarantees?filter[contractId]={a.ContractId}",
            t => t.GuaranteeId),
        new("/api/v1/guarantees/{id:guid}", IsolationKind.SingleResource,
            t => $"/api/v1/guarantees/{t.GuaranteeId}",
            (a, _) => $"/api/v1/guarantees/{a.GuaranteeId}",
            t => t.GuaranteeId),

        // Closeout (2)
        new("/api/v1/closeout/punch-items", IsolationKind.ListOrAggregateOwn,
            _ => "/api/v1/closeout/punch-items",
            (a, _) => $"/api/v1/closeout/punch-items?projectId={a.ProjectId}",
            t => t.PunchItemId),
        new("/api/v1/closeout/punch-items/{id:guid}", IsolationKind.SingleResource,
            t => $"/api/v1/closeout/punch-items/{t.PunchItemId}",
            (a, _) => $"/api/v1/closeout/punch-items/{a.PunchItemId}",
            t => t.PunchItemId),

        // Planning (15)
        new("/api/v1/planning/projects/{projectId:guid}/settings", IsolationKind.ProjectScopedListOrAggregate,
            t => $"/api/v1/planning/projects/{t.ProjectId}/settings",
            (a, _) => $"/api/v1/planning/projects/{a.ProjectId}/settings"),
        new("/api/v1/planning/projects/{projectId:guid}/baselines", IsolationKind.ProjectScopedListOrAggregate,
            t => $"/api/v1/planning/projects/{t.ProjectId}/baselines",
            (a, _) => $"/api/v1/planning/projects/{a.ProjectId}/baselines",
            t => t.BaselineId),
        new("/api/v1/planning/baselines/{baselineId:guid}", IsolationKind.SingleResource,
            t => $"/api/v1/planning/baselines/{t.BaselineId}",
            (a, _) => $"/api/v1/planning/baselines/{a.BaselineId}",
            t => t.BaselineId),
        new("/api/v1/planning/projects/{projectId:guid}/planned-progress", IsolationKind.ProjectScopedListOrAggregate,
            t => $"/api/v1/planning/projects/{t.ProjectId}/planned-progress?asOf=2026-06-01",
            (a, _) => $"/api/v1/planning/projects/{a.ProjectId}/planned-progress?asOf=2026-06-01"),
        new("/api/v1/planning/projects/{projectId:guid}/progress-curve", IsolationKind.ProjectScopedListOrAggregate,
            t => $"/api/v1/planning/projects/{t.ProjectId}/progress-curve?from=2026-06-01&to=2026-06-30",
            (a, _) => $"/api/v1/planning/projects/{a.ProjectId}/progress-curve?from=2026-06-01&to=2026-06-30"),
        new("/api/v1/planning/daily-reports/{id:guid}", IsolationKind.SingleResource,
            t => $"/api/v1/planning/daily-reports/{t.DailyReportId}",
            (a, _) => $"/api/v1/planning/daily-reports/{a.DailyReportId}",
            t => t.DailyReportId),
        new("/api/v1/planning/daily-reports", IsolationKind.ProjectScopedListOrAggregate,
            t => $"/api/v1/planning/daily-reports?projectId={t.ProjectId}",
            (a, _) => $"/api/v1/planning/daily-reports?projectId={a.ProjectId}",
            t => t.DailyReportId),
        new("/api/v1/planning/progress-entries/{id:guid}", IsolationKind.SingleResource,
            t => $"/api/v1/planning/progress-entries/{t.ProgressEntryId}",
            (a, _) => $"/api/v1/planning/progress-entries/{a.ProgressEntryId}",
            t => t.ProgressEntryId),
        new("/api/v1/planning/progress-entries", IsolationKind.ProjectScopedListOrAggregate,
            t => $"/api/v1/planning/progress-entries?projectId={t.ProjectId}",
            (a, _) => $"/api/v1/planning/progress-entries?projectId={a.ProjectId}",
            t => t.ProgressEntryId),
        new("/api/v1/planning/progress-entries/verification-queue", IsolationKind.ProjectScopedListOrAggregate,
            t => $"/api/v1/planning/progress-entries/verification-queue?projectId={t.ProjectId}",
            (a, _) => $"/api/v1/planning/progress-entries/verification-queue?projectId={a.ProjectId}"),
        new("/api/v1/planning/projects/{projectId:guid}/schedule", IsolationKind.SingleResource,
            t => $"/api/v1/planning/projects/{t.ProjectId}/schedule",
            (a, _) => $"/api/v1/planning/projects/{a.ProjectId}/schedule",
            t => t.ScheduleId),
        new("/api/v1/planning/schedules/{scheduleId:guid}", IsolationKind.SingleResource,
            t => $"/api/v1/planning/schedules/{t.ScheduleId}",
            (a, _) => $"/api/v1/planning/schedules/{a.ScheduleId}",
            t => t.ScheduleId),
        new("/api/v1/planning/site-requests/{id:guid}", IsolationKind.SingleResource,
            t => $"/api/v1/planning/site-requests/{t.SiteRequestId}",
            (a, _) => $"/api/v1/planning/site-requests/{a.SiteRequestId}",
            t => t.SiteRequestId),
        new("/api/v1/planning/site-requests", IsolationKind.ProjectScopedListOrAggregate,
            t => $"/api/v1/planning/site-requests?projectId={t.ProjectId}",
            (a, _) => $"/api/v1/planning/site-requests?projectId={a.ProjectId}",
            t => t.SiteRequestId),
        new("/api/v1/planning/site-requests/queue", IsolationKind.ProjectScopedListOrAggregate,
            t => $"/api/v1/planning/site-requests/queue?projectId={t.ProjectId}",
            (a, _) => $"/api/v1/planning/site-requests/queue?projectId={a.ProjectId}",
            t => t.SiteRequestId),
        new("/api/v1/planning/work-packages/{workPackageId:guid}/stages", IsolationKind.ProjectScopedListOrAggregate,
            t => $"/api/v1/planning/work-packages/{t.WorkPackageId}/stages?projectId={t.ProjectId}",
            (a, _) => $"/api/v1/planning/work-packages/{a.WorkPackageId}/stages?projectId={a.ProjectId}"),

        // Platform (31 tenant-scoped)
        new("/api/v1/platform/audit", IsolationKind.ListOrAggregateOwn,
            _ => "/api/v1/platform/audit",
            (_, _) => "/api/v1/platform/audit",
            t => t.AuditLogId),
        new("/api/v1/platform/audit/records/{entityType}/{entityId:guid}", IsolationKind.ProjectScopedListOrAggregate,
            t => $"/api/v1/platform/audit/records/project_member/{t.ProjectMemberId}",
            (a, _) => $"/api/v1/platform/audit/records/project_member/{a.ProjectMemberId}",
            t => t.ProjectMemberAuditLogId),
        new("/api/v1/platform/auth/me", IsolationKind.UserSpecific,
            _ => "/api/v1/platform/auth/me",
            (_, _) => "/api/v1/platform/auth/me",
            t => t.AdminUserId),
        new("/api/v1/platform/entitlements/me", IsolationKind.UserSpecific,
            _ => "/api/v1/platform/entitlements/me",
            (_, _) => "/api/v1/platform/entitlements/me"),
        new("/api/v1/platform/projects/{projectId:guid}/members", IsolationKind.ProjectScopedListOrAggregate,
            t => $"/api/v1/platform/projects/{t.ProjectId}/members",
            (a, _) => $"/api/v1/platform/projects/{a.ProjectId}/members",
            t => t.AdminUserId),
        new("/api/v1/platform/me/permissions", IsolationKind.UserSpecific,
            _ => "/api/v1/platform/me/permissions",
            (_, _) => "/api/v1/platform/me/permissions"),
        new("/api/v1/platform/permissions", IsolationKind.ListOrAggregateOwn,
            _ => "/api/v1/platform/permissions",
            (_, _) => "/api/v1/platform/permissions"),
        new("/api/v1/platform/roles", IsolationKind.ListOrAggregateOwn,
            _ => "/api/v1/platform/roles",
            (_, _) => "/api/v1/platform/roles",
            t => t.CustomRoleId),
        new("/api/v1/platform/roles/{id:guid}", IsolationKind.SingleResource,
            t => $"/api/v1/platform/roles/{t.CustomRoleId}",
            (a, _) => $"/api/v1/platform/roles/{a.CustomRoleId}",
            t => t.CustomRoleId),
        new("/api/v1/platform/roles/{id:guid}/permissions", IsolationKind.SingleResource,
            t => $"/api/v1/platform/roles/{t.CustomRoleId}/permissions",
            (a, _) => $"/api/v1/platform/roles/{a.CustomRoleId}/permissions"),
        new("/api/v1/platform/roles/{id:guid}/limits", IsolationKind.SingleResource,
            t => $"/api/v1/platform/roles/{t.CustomRoleId}/limits",
            (a, _) => $"/api/v1/platform/roles/{a.CustomRoleId}/limits"),
        new("/api/v1/platform/users/{id:guid}/roles", IsolationKind.SingleResource,
            t => $"/api/v1/platform/users/{t.AdminUserId}/roles",
            (a, _) => $"/api/v1/platform/users/{a.AdminUserId}/roles"),
        new("/api/v1/platform/users", IsolationKind.ListOrAggregateOwn,
            _ => "/api/v1/platform/users",
            (_, _) => "/api/v1/platform/users",
            t => t.AdminUserId),
        new("/api/v1/platform/approvals/inbox", IsolationKind.ListOrAggregateOwn,
            _ => "/api/v1/platform/approvals/inbox",
            (_, _) => "/api/v1/platform/approvals/inbox"),
        new("/api/v1/platform/approvals/instances/{id:guid}", IsolationKind.SingleResource,
            t => $"/api/v1/platform/approvals/instances/{t.ApprovalInstanceId}",
            (a, _) => $"/api/v1/platform/approvals/instances/{a.ApprovalInstanceId}",
            t => t.ApprovalInstanceId),
        new("/api/v1/platform/approvals/instances/{id:guid}/decisions", IsolationKind.SingleResource,
            t => $"/api/v1/platform/approvals/instances/{t.ApprovalInstanceId}/decisions",
            (a, _) => $"/api/v1/platform/approvals/instances/{a.ApprovalInstanceId}/decisions",
            t => t.ApprovalInstanceId),
        new("/api/v1/platform/approvals/policies", IsolationKind.ListOrAggregateOwn,
            _ => "/api/v1/platform/approvals/policies",
            (_, _) => "/api/v1/platform/approvals/policies",
            t => t.ApprovalPolicyId),
        new("/api/v1/platform/files/{id:guid}", IsolationKind.SingleResource,
            t => $"/api/v1/platform/files/{t.FileId}",
            (a, _) => $"/api/v1/platform/files/{a.FileId}",
            t => t.FileId),
        new("/api/v1/platform/files/{id:guid}/links", IsolationKind.ProjectScopedListOrAggregate,
            t => $"/api/v1/platform/files/{t.FileId}/links",
            (a, _) => $"/api/v1/platform/files/{a.FileId}/links"),
        new("/api/v1/platform/files/by-entity", IsolationKind.ListOrAggregateOwn,
            t => $"/api/v1/platform/files/by-entity?entityType=project&entityId={t.ProjectId}",
            (a, _) => $"/api/v1/platform/files/by-entity?entityType=project&entityId={a.ProjectId}"),
        new("/api/v1/platform/import-types", IsolationKind.UserSpecific,
            _ => "/api/v1/platform/import-types",
            (_, _) => "/api/v1/platform/import-types"),
        new("/api/v1/platform/my-work", IsolationKind.UserSpecific,
            _ => "/api/v1/platform/my-work",
            (_, _) => "/api/v1/platform/my-work"),
        new("/api/v1/platform/tasks", IsolationKind.ListOrAggregateOwn,
            _ => "/api/v1/platform/tasks",
            (a, _) => $"/api/v1/platform/tasks?projectId={a.ProjectId}",
            t => t.TaskId),
        new("/api/v1/platform/tasks/{id:guid}", IsolationKind.SingleResource,
            t => $"/api/v1/platform/tasks/{t.TaskId}",
            (a, _) => $"/api/v1/platform/tasks/{a.TaskId}",
            t => t.TaskId),
        new("/api/v1/platform/tasks/{id:guid}/comments", IsolationKind.SingleResource,
            t => $"/api/v1/platform/tasks/{t.TaskId}/comments",
            (a, _) => $"/api/v1/platform/tasks/{a.TaskId}/comments",
            t => t.TaskCommentId),
        new("/api/v1/platform/imports/{id:guid}", IsolationKind.SingleResource,
            t => $"/api/v1/platform/imports/{t.ImportBatchId}",
            (a, _) => $"/api/v1/platform/imports/{a.ImportBatchId}",
            t => t.ImportBatchId),
        new("/api/v1/platform/imports/{id:guid}/rows", IsolationKind.ProjectScopedListOrAggregate,
            t => $"/api/v1/platform/imports/{t.ImportBatchId}/rows",
            (a, _) => $"/api/v1/platform/imports/{a.ImportBatchId}/rows"),
        new("/api/v1/platform/imports/{id:guid}/errors", IsolationKind.ProjectScopedListOrAggregate,
            t => $"/api/v1/platform/imports/{t.ImportBatchId}/errors",
            (a, _) => $"/api/v1/platform/imports/{a.ImportBatchId}/errors"),
        new("/api/v1/platform/imports/{id:guid}/error-file", IsolationKind.SingleResource,
            t => $"/api/v1/platform/imports/{t.ImportBatchId}/error-file",
            (a, _) => $"/api/v1/platform/imports/{a.ImportBatchId}/error-file"),
        new("/api/v1/platform/notifications/inbox", IsolationKind.UserSpecific,
            _ => "/api/v1/platform/notifications/inbox",
            (_, _) => "/api/v1/platform/notifications/inbox",
            t => t.NotificationId),
        new("/api/v1/platform/notifications/inbox/unread-count", IsolationKind.UserSpecific,
            _ => "/api/v1/platform/notifications/inbox/unread-count",
            (_, _) => "/api/v1/platform/notifications/inbox/unread-count"),
        new("/api/v1/platform/notifications/preferences", IsolationKind.UserSpecific,
            _ => "/api/v1/platform/notifications/preferences",
            (_, _) => "/api/v1/platform/notifications/preferences"),
        new("/api/v1/platform/notifications/templates", IsolationKind.ListOrAggregateOwn,
            _ => "/api/v1/platform/notifications/templates",
            (_, _) => "/api/v1/platform/notifications/templates",
            t => t.NotificationTemplateId),
        new("/api/v1/platform/number-series", IsolationKind.ListOrAggregateOwn,
            _ => "/api/v1/platform/number-series",
            (_, _) => "/api/v1/platform/number-series"),
        new("/api/v1/platform/number-series/{code}/allocations", IsolationKind.ProjectScopedListOrAggregate,
            t => $"/api/v1/platform/number-series/{t.NumberSeriesCode}/allocations",
            (a, _) => $"/api/v1/platform/number-series/{a.NumberSeriesCode}/allocations"),
        new("/api/v1/platform/outbox/dead", IsolationKind.ListOrAggregateOwn,
            _ => "/api/v1/platform/outbox/dead",
            (_, _) => "/api/v1/platform/outbox/dead",
            t => t.DeadOutboxId),
        new("/api/v1/platform/outbox/dead/{id:guid}", IsolationKind.SingleResource,
            t => $"/api/v1/platform/outbox/dead/{t.DeadOutboxId}",
            (a, _) => $"/api/v1/platform/outbox/dead/{a.DeadOutboxId}",
            t => t.DeadOutboxId),
        new("/api/v1/platform/outbox/lag", IsolationKind.ListOrAggregateOwn,
            _ => "/api/v1/platform/outbox/lag",
            (_, _) => "/api/v1/platform/outbox/lag"),

        // Procurement (19)
        new("/api/v1/procurement/purchase-orders/{id:guid}/pdf", IsolationKind.SingleResource,
            t => $"/api/v1/procurement/purchase-orders/{t.PurchaseOrderId}/pdf",
            (a, _) => $"/api/v1/procurement/purchase-orders/{a.PurchaseOrderId}/pdf"),
        new("/api/v1/procurement/return-notes", IsolationKind.ProjectScopedListOrAggregate,
            t => $"/api/v1/procurement/return-notes?projectId={t.ProjectId}",
            (a, _) => $"/api/v1/procurement/return-notes?projectId={a.ProjectId}"),
        new("/api/v1/procurement/return-notes/{id:guid}", IsolationKind.SingleResource,
            t => $"/api/v1/procurement/return-notes/{t.ReturnNoteId}",
            (a, _) => $"/api/v1/procurement/return-notes/{a.ReturnNoteId}",
            t => t.ReturnNoteId),
        new("/api/v1/procurement/goods-receipts", IsolationKind.ProjectScopedListOrAggregate,
            t => $"/api/v1/procurement/goods-receipts?projectId={t.ProjectId}",
            (a, _) => $"/api/v1/procurement/goods-receipts?projectId={a.ProjectId}",
            t => t.GoodsReceiptId),
        new("/api/v1/procurement/goods-receipts/{id:guid}", IsolationKind.SingleResource,
            t => $"/api/v1/procurement/goods-receipts/{t.GoodsReceiptId}",
            (a, _) => $"/api/v1/procurement/goods-receipts/{a.GoodsReceiptId}",
            t => t.GoodsReceiptId),
        new("/api/v1/procurement/payment-batches", IsolationKind.ProjectScopedListOrAggregate,
            t => $"/api/v1/procurement/payment-batches?projectId={t.ProjectId}",
            (a, _) => $"/api/v1/procurement/payment-batches?projectId={a.ProjectId}",
            t => t.PaymentBatchId),
        new("/api/v1/procurement/payment-batches/{id:guid}", IsolationKind.SingleResource,
            t => $"/api/v1/procurement/payment-batches/{t.PaymentBatchId}",
            (a, _) => $"/api/v1/procurement/payment-batches/{a.PaymentBatchId}",
            t => t.PaymentBatchId),
        new("/api/v1/procurement/payment-batches/{id:guid}/bank-file", IsolationKind.SingleResource,
            t => $"/api/v1/procurement/payment-batches/{t.PaymentBatchId}/bank-file",
            (a, _) => $"/api/v1/procurement/payment-batches/{a.PaymentBatchId}/bank-file"),
        new("/api/v1/procurement/purchase-orders", IsolationKind.ProjectScopedListOrAggregate,
            t => $"/api/v1/procurement/purchase-orders?projectId={t.ProjectId}",
            (a, _) => $"/api/v1/procurement/purchase-orders?projectId={a.ProjectId}",
            t => t.PurchaseOrderId),
        new("/api/v1/procurement/purchase-orders/{id:guid}", IsolationKind.SingleResource,
            t => $"/api/v1/procurement/purchase-orders/{t.PurchaseOrderId}",
            (a, _) => $"/api/v1/procurement/purchase-orders/{a.PurchaseOrderId}",
            t => t.PurchaseOrderId),
        new("/api/v1/procurement/purchase-requests", IsolationKind.ProjectScopedListOrAggregate,
            t => $"/api/v1/procurement/purchase-requests?projectId={t.ProjectId}",
            (a, _) => $"/api/v1/procurement/purchase-requests?projectId={a.ProjectId}",
            t => t.PurchaseRequestId),
        new("/api/v1/procurement/purchase-requests/{id:guid}", IsolationKind.SingleResource,
            t => $"/api/v1/procurement/purchase-requests/{t.PurchaseRequestId}",
            (a, _) => $"/api/v1/procurement/purchase-requests/{a.PurchaseRequestId}",
            t => t.PurchaseRequestId),
        new("/api/v1/procurement/rfqs", IsolationKind.ProjectScopedListOrAggregate,
            t => $"/api/v1/procurement/rfqs?projectId={t.ProjectId}",
            (a, _) => $"/api/v1/procurement/rfqs?projectId={a.ProjectId}",
            t => t.RfqId),
        new("/api/v1/procurement/rfqs/{id:guid}", IsolationKind.SingleResource,
            t => $"/api/v1/procurement/rfqs/{t.RfqId}",
            (a, _) => $"/api/v1/procurement/rfqs/{a.RfqId}",
            t => t.RfqId),
        new("/api/v1/procurement/rfqs/{id:guid}/comparison", IsolationKind.SingleResource,
            t => $"/api/v1/procurement/rfqs/{t.RfqId}/comparison",
            (a, _) => $"/api/v1/procurement/rfqs/{a.RfqId}/comparison"),
        new("/api/v1/procurement/suppliers", IsolationKind.ListOrAggregateOwn,
            _ => "/api/v1/procurement/suppliers",
            (_, _) => "/api/v1/procurement/suppliers",
            t => t.PartyId),
        new("/api/v1/procurement/suppliers/{partyId:guid}/profile", IsolationKind.SingleResource,
            t => $"/api/v1/procurement/suppliers/{t.PartyId}/profile",
            (a, _) => $"/api/v1/procurement/suppliers/{a.PartyId}/profile",
            t => t.PartyId),
        new("/api/v1/procurement/supplier-invoices", IsolationKind.ProjectScopedListOrAggregate,
            t => $"/api/v1/procurement/supplier-invoices?projectId={t.ProjectId}",
            (a, _) => $"/api/v1/procurement/supplier-invoices?projectId={a.ProjectId}",
            t => t.SupplierInvoiceId),
        new("/api/v1/procurement/supplier-invoices/{id:guid}", IsolationKind.SingleResource,
            t => $"/api/v1/procurement/supplier-invoices/{t.SupplierInvoiceId}",
            (a, _) => $"/api/v1/procurement/supplier-invoices/{a.SupplierInvoiceId}",
            t => t.SupplierInvoiceId),
        new("/api/v1/procurement/supplier-invoices/{id:guid}/match-result", IsolationKind.SingleResource,
            t => $"/api/v1/procurement/supplier-invoices/{t.SupplierInvoiceId}/match-result",
            (a, _) => $"/api/v1/procurement/supplier-invoices/{a.SupplierInvoiceId}/match-result"),

        // Reporting (11)
        new("/api/v1/company/portfolio", IsolationKind.ListOrAggregateOwn,
            _ => "/api/v1/company/portfolio",
            (_, _) => "/api/v1/company/portfolio",
            t => t.ProjectId),
        new("/api/v1/reporting/projects/{projectId:guid}/dashboard", IsolationKind.SingleResource,
            t => $"/api/v1/reporting/projects/{t.ProjectId}/dashboard",
            (a, _) => $"/api/v1/reporting/projects/{a.ProjectId}/dashboard",
            t => t.ProjectId),
        new("/api/v1/reporting/projects/{projectId:guid}/kpi-trends", IsolationKind.ProjectScopedListOrAggregate,
            t => $"/api/v1/reporting/projects/{t.ProjectId}/kpi-trends",
            (a, _) => $"/api/v1/reporting/projects/{a.ProjectId}/kpi-trends"),
        new("/api/v1/reporting/projects/{projectId:guid}/trade-scorecard", IsolationKind.SingleResource,
            t => $"/api/v1/reporting/projects/{t.ProjectId}/trade-scorecard",
            (a, _) => $"/api/v1/reporting/projects/{a.ProjectId}/trade-scorecard"),
        new("/api/v1/reporting/projects/{projectId:guid}/trade-scorecard/{workPackageId:guid}", IsolationKind.SingleResource,
            t => $"/api/v1/reporting/projects/{t.ProjectId}/trade-scorecard/{t.WorkPackageId}",
            (a, _) => $"/api/v1/reporting/projects/{a.ProjectId}/trade-scorecard/{a.WorkPackageId}"),
        new("/api/v1/reporting/exceptions", IsolationKind.ListOrAggregateOwn,
            _ => "/api/v1/reporting/exceptions",
            (a, _) => $"/api/v1/reporting/exceptions?projectId={a.ProjectId}",
            t => t.ExceptionId),
        new("/api/v1/reporting/exceptions/summary", IsolationKind.ListOrAggregateOwn,
            _ => "/api/v1/reporting/exceptions/summary",
            (a, _) => $"/api/v1/reporting/exceptions/summary?projectId={a.ProjectId}"),
        new("/api/v1/reporting/exceptions/{id:guid}", IsolationKind.SingleResource,
            t => $"/api/v1/reporting/exceptions/{t.ExceptionId}",
            (a, _) => $"/api/v1/reporting/exceptions/{a.ExceptionId}",
            t => t.ExceptionId),
        new("/api/v1/reporting/projects/{projectId:guid}/exception-rules", IsolationKind.ProjectScopedListOrAggregate,
            t => $"/api/v1/reporting/projects/{t.ProjectId}/exception-rules",
            (a, _) => $"/api/v1/reporting/projects/{a.ProjectId}/exception-rules"),
        new("/api/v1/reporting/approval-backlog", IsolationKind.ListOrAggregateOwn,
            _ => "/api/v1/reporting/approval-backlog",
            (a, _) => $"/api/v1/reporting/approval-backlog?projectId={a.ProjectId}",
            t => t.ApprovalInstanceId),
        new("/api/v1/reporting/approval-backlog/summary", IsolationKind.ListOrAggregateOwn,
            _ => "/api/v1/reporting/approval-backlog/summary",
            (a, _) => $"/api/v1/reporting/approval-backlog/summary?projectId={a.ProjectId}")
    ];

    public static IReadOnlySet<string> CoveredRoutes { get; } = Cases
        .Select(c => c.RoutePattern)
        .ToHashSet(StringComparer.OrdinalIgnoreCase);

    private static readonly SemaphoreSlim SeedLock = new(1, 1);
    private static string? _seededAdminConn;
    private static TenantSeedContext? _cachedSeed;

    private async Task<TenantSeedContext> EnsureSeededAsync()
    {
        if (_cachedSeed is not null && _seededAdminConn == fixture.AdminConnectionString)
        {
            return _cachedSeed;
        }

        await SeedLock.WaitAsync();
        try
        {
            if (_cachedSeed is not null && _seededAdminConn == fixture.AdminConnectionString)
            {
                return _cachedSeed;
            }

            _cachedSeed = await TenantSeedContext.SeedAllAsync(fixture);
            _seededAdminConn = fixture.AdminConnectionString;
            return _cachedSeed;
        }
        finally
        {
            SeedLock.Release();
        }
    }

    [TenantIsolationFact]
    public async Task All_120_TenantScoped_Get_Endpoints_Enforce_Tenant_Isolation()
    {
        var seed = await EnsureSeededAsync();
        var a = seed.TenantA;
        var b = seed.TenantB;

        using var clientA = fixture.CreateAuthenticatedClient(a.TenantId, a.AdminUserId);
        using var clientB = fixture.CreateAuthenticatedClient(b.TenantId, b.AdminUserId);

        var forbiddenMarkersForB = CollectSensitiveTokens(a);
        var forbiddenMarkersForA = CollectSensitiveTokens(b);
        var failures = new List<string>();

        foreach (var c in Cases)
        {
            // 1. Positive control: Tenant A reads its own resource/list.
            var urlA = c.BuildOwnUrl(a);
            using var respA = await clientA.GetAsync(urlA);
            var bodyA = await respA.Content.ReadAsStringAsync();

            if (respA.StatusCode != HttpStatusCode.OK)
            {
                failures.Add($"[A-Positive] {c.RoutePattern} ({urlA}) expected 200, got {(int)respA.StatusCode}: {Truncate(bodyA)}");
            }
            else
            {
                using var docA = TryParseJson(bodyA);
                if (c.ExpectedOwnId is not null)
                {
                    var ownId = c.ExpectedOwnId(a);
                    if (ownId is not null)
                    {
                        var expectedText = ownId.Value.ToString();
                        var foundOwn = docA is not null
                            ? JsonContainsExactStringValue(docA.RootElement, expectedText)
                            : bodyA.Contains(expectedText, StringComparison.OrdinalIgnoreCase);

                        if (!foundOwn)
                        {
                            failures.Add($"[A-Positive] {c.RoutePattern} ({urlA}) returned 200 but omitted seeded ID {ownId}.");
                        }
                    }
                }

                var leaksFromB = docA is not null
                    ? FindLeakedTokensInJson(docA.RootElement, forbiddenMarkersForA, allowedTopLevelEchoTokens: null)
                    : forbiddenMarkersForA.Where(tok => bodyA.Contains(tok, StringComparison.OrdinalIgnoreCase)).ToList();

                foreach (var leak in leaksFromB)
                {
                    failures.Add($"[A-LeakFromB] {c.RoutePattern} ({urlA}) leaked Tenant B token '{leak}'.");
                }
            }

            // 2. Negative control: Tenant B queries Tenant A's resource/project OR Tenant B's own endpoint.
            var crossUrl = c.BuildCrossTenantUrl(a, b);
            using var respB = await clientB.GetAsync(crossUrl);
            var bodyB = await respB.Content.ReadAsStringAsync();

            if (c.Kind == IsolationKind.SingleResource)
            {
                if (respB.StatusCode is not (HttpStatusCode.NotFound or HttpStatusCode.Forbidden))
                {
                    failures.Add($"[B-CrossSingle] {c.RoutePattern} ({crossUrl}) expected 403/404, got {(int)respB.StatusCode}: {Truncate(bodyB)}");
                }
            }
            else
            {
                var allow422 = c.RoutePattern.StartsWith("/api/v1/cost/earned-value", StringComparison.Ordinal);
                if (respB.StatusCode is not (HttpStatusCode.OK or HttpStatusCode.NotFound or HttpStatusCode.Forbidden)
                    && !(allow422 && respB.StatusCode == HttpStatusCode.UnprocessableEntity))
                {
                    failures.Add($"[B-CrossList] {c.RoutePattern} ({crossUrl}) unexpected status {(int)respB.StatusCode}: {Truncate(bodyB)}");
                }
            }

            using var docB = TryParseJson(bodyB);
            var urlTokens = forbiddenMarkersForB
                .Where(tok => crossUrl.Contains(tok, StringComparison.OrdinalIgnoreCase))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            if (respB.StatusCode == HttpStatusCode.OK)
            {
                // When Tenant B calls a tenant-agnostic shared-URL list/user endpoint (no Tenant A ID in crossUrl),
                // also verify Tenant B's own positive control so two empty responses cannot be mistaken for isolation.
                if (string.Equals(urlA, crossUrl, StringComparison.OrdinalIgnoreCase)
                    && urlTokens.Count == 0
                    && c.ExpectedOwnId is not null)
                {
                    var ownIdB = c.ExpectedOwnId(b);
                    if (ownIdB is not null)
                    {
                        var expectedBText = ownIdB.Value.ToString();
                        var foundOwnB = docB is not null
                            ? JsonContainsExactStringValue(docB.RootElement, expectedBText)
                            : bodyB.Contains(expectedBText, StringComparison.OrdinalIgnoreCase);

                        if (!foundOwnB)
                        {
                            failures.Add($"[B-Positive] {c.RoutePattern} ({crossUrl}) returned 200 but omitted Tenant B seeded ID {ownIdB}.");
                        }
                    }
                }

                // On 200 OK responses, inspect parsed JSON strictly: only top-level request-parameter echo
                // metadata ('projectId' / 'projectIds' exact scalar values) may repeat a query/route parameter.
                // Any Tenant A token inside nested objects or data arrays fails immediately.
                var leaksFromA = docB is not null
                    ? FindLeakedTokensInJson(docB.RootElement, forbiddenMarkersForB, urlTokens, OkRequestEchoProperties, requireExactEchoMatch: true)
                    : forbiddenMarkersForB.Where(tok => bodyB.Contains(tok, StringComparison.OrdinalIgnoreCase)).ToList();

                foreach (var leak in leaksFromA)
                {
                    failures.Add($"[B-LeakFromA] {c.RoutePattern} ({crossUrl}) returned 200 and leaked Tenant A token '{leak}'.");
                }
            }
            else
            {
                // Error responses (403/404/422 problem+json) may legitimately echo the requested URL/ID in top-level error fields.
                var leaksFromA = docB is not null
                    ? FindLeakedTokensInJson(docB.RootElement, forbiddenMarkersForB, urlTokens, ErrorEchoProperties, requireExactEchoMatch: false)
                    : forbiddenMarkersForB.Where(tok =>
                        !urlTokens.Contains(tok) && bodyB.Contains(tok, StringComparison.OrdinalIgnoreCase)).ToList();

                foreach (var leak in leaksFromA)
                {
                    failures.Add($"[B-LeakFromA] {c.RoutePattern} ({crossUrl}) leaked Tenant A token '{leak}' in {(int)respB.StatusCode} response.");
                }
            }
        }

        output.WriteLine($"Executed Tenant A vs Tenant B HTTP isolation assertions across {Cases.Count} tenant-scoped GET endpoints.");
        Assert.True(
            failures.Count == 0,
            $"{failures.Count} endpoint isolation failure(s):\n" + string.Join("\n", failures));
    }

    [TenantIsolationFact]
    public async Task Unauthenticated_Requests_Fail_Closed_With_401()
    {
        var seed = await EnsureSeededAsync();
        var a = seed.TenantA;
        using var anonClient = fixture.Factory.CreateClient();

        string[] sampleUrls =
        [
            "/api/v1/cash/receivables",
            $"/api/v1/core/projects/{a.ProjectId}",
            $"/api/v1/cost/periods?projectId={a.ProjectId}",
            "/api/v1/docs/documents",
            $"/api/v1/planning/daily-reports?projectId={a.ProjectId}",
            "/api/v1/platform/users",
            $"/api/v1/procurement/purchase-requests/{a.PurchaseRequestId}",
            $"/api/v1/reporting/projects/{a.ProjectId}/dashboard"
        ];

        foreach (var url in sampleUrls)
        {
            using var resp = await anonClient.GetAsync(url);
            Assert.True(
                resp.StatusCode == HttpStatusCode.Unauthorized,
                $"Unauthenticated GET {url} returned {(int)resp.StatusCode}, expected 401.");
        }
    }

    [TenantIsolationFact]
    public async Task Spoofed_X_Tenant_Id_Header_Does_Not_Expose_Tenant_B_Data()
    {
        var seed = await EnsureSeededAsync();
        var a = seed.TenantA;
        var b = seed.TenantB;

        using var clientA = fixture.CreateAuthenticatedClient(a.TenantId, a.AdminUserId);
        clientA.DefaultRequestHeaders.TryAddWithoutValidation("X-Tenant-ID", b.TenantId.ToString());

        var bTokens = CollectSensitiveTokens(b);

        string[] listUrls =
        [
            "/api/v1/cash/receivables",
            "/api/v1/core/parties",
            "/api/v1/core/projects",
            $"/api/v1/cost/periods?projectId={a.ProjectId}",
            "/api/v1/docs/documents",
            $"/api/v1/planning/daily-reports?projectId={a.ProjectId}",
            "/api/v1/platform/users",
            "/api/v1/procurement/suppliers",
            "/api/v1/reporting/exceptions"
        ];

        foreach (var url in listUrls)
        {
            using var resp = await clientA.GetAsync(url);
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            var body = await resp.Content.ReadAsStringAsync();
            foreach (var tok in bTokens)
            {
                Assert.DoesNotContain(tok, body, StringComparison.OrdinalIgnoreCase);
            }
        }
    }

    private static string[] CollectSensitiveTokens(TenantSeedData t) =>
        new[]
        {
            t.TenantId.ToString(),
            t.TenantCode,
            t.Marker,
            t.AdminUserId.ToString(),
            t.ApproverUserId.ToString(),
            t.CustomRoleId.ToString(),
            t.ProjectId.ToString(),
            t.DeletableProjectId.ToString(),
            t.WorkPackageId.ToString(),
            t.CostCodeId.ToString(),
            t.ZoneId.ToString(),
            t.UnitId.ToString(),
            t.MaterialCategoryId.ToString(),
            t.MaterialId.ToString(),
            t.PartyId.ToString(),
            t.PartyDuplicateCandidateId.ToString(),
            t.PartyMergeLogId.ToString(),
            t.TradeId.ToString(),
            t.TradeTemplateId.ToString(),
            t.ApprovalPolicyId.ToString(),
            t.ApprovalInstanceId.ToString(),
            t.FileId.ToString(),
            t.ImportBatchId.ToString(),
            t.NotificationId.ToString(),
            t.NotificationTemplateId.ToString(),
            t.NumberSeriesCode,
            t.DeadOutboxId.ToString(),
            t.AuditLogId.ToString(),
            t.ProjectMemberId.ToString(),
            t.ProjectMemberAuditLogId.ToString(),
            t.BudgetId.ToString(),
            t.EarnedValueSnapshotId.ToString(),
            t.CostPeriodId.ToString(),
            t.DocumentId.ToString(),
            t.ScheduleId.ToString(),
            t.BaselineId.ToString(),
            t.DailyReportId.ToString(),
            t.ProgressEntryId.ToString(),
            t.SiteRequestId.ToString(),
            t.PurchaseRequestId.ToString(),
            t.RfqId.ToString(),
            t.PurchaseOrderId.ToString(),
            t.GoodsReceiptId.ToString(),
            t.SupplierInvoiceId.ToString(),
            t.PaymentBatchId.ToString(),
            t.ReceivableId.ToString(),
            t.DateOverrideId.ToString(),
            t.FollowUpId.ToString(),
            t.WriteOffId.ToString(),
            t.BankStatementId.ToString(),
            t.PayableId.ToString(),
            t.ExceptionId.ToString(),
            t.ContractId.ToString(),
            t.ContractVersionId.ToString(),
            t.BoqItemId.ToString(),
            t.BoqImportBatchId.ToString(),
            t.MeasurementSheetId.ToString(),
            t.PaymentApplicationId.ToString(),
            t.CertificateId.ToString(),
            t.TaskId.ToString(),
            t.TaskCommentId.ToString()
        }
        .Where(s => !string.IsNullOrWhiteSpace(s))
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .ToArray();

    private static JsonDocument? TryParseJson(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return null;
        }

        var trimmed = body.TrimStart();
        if (trimmed[0] is not ('{' or '['))
        {
            return null;
        }

        try
        {
            return JsonDocument.Parse(body);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static bool JsonContainsExactStringValue(JsonElement element, string expected)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.String:
                return string.Equals(element.GetString(), expected, StringComparison.OrdinalIgnoreCase);

            case JsonValueKind.Array:
                foreach (var item in element.EnumerateArray())
                {
                    if (JsonContainsExactStringValue(item, expected))
                    {
                        return true;
                    }
                }
                return false;

            case JsonValueKind.Object:
                foreach (var prop in element.EnumerateObject())
                {
                    if (JsonContainsExactStringValue(prop.Value, expected))
                    {
                        return true;
                    }
                }
                return false;

            default:
                return false;
        }
    }

    private static readonly HashSet<string> OkRequestEchoProperties = new(StringComparer.OrdinalIgnoreCase)
    {
        "projectId",
        "projectIds"
    };

    private static readonly HashSet<string> ErrorEchoProperties = new(StringComparer.OrdinalIgnoreCase)
    {
        "instance",
        "detail",
        "title"
    };

    private static List<string> FindLeakedTokensInJson(
        JsonElement root,
        IReadOnlyList<string> forbiddenTokens,
        HashSet<string>? allowedTopLevelEchoTokens,
        HashSet<string>? allowedEchoProperties = null,
        bool requireExactEchoMatch = true)
    {
        var leaked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        CollectLeaks(root, depth: 0, parentProp: null, inScalarEchoArray: false, forbiddenTokens, allowedTopLevelEchoTokens, allowedEchoProperties, requireExactEchoMatch, leaked);
        return leaked.OrderBy(s => s, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static void CollectLeaks(
        JsonElement element,
        int depth,
        string? parentProp,
        bool inScalarEchoArray,
        IReadOnlyList<string> forbiddenTokens,
        HashSet<string>? allowedTopLevelEchoTokens,
        HashSet<string>? allowedEchoProperties,
        bool requireExactEchoMatch,
        HashSet<string> leaked)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.String:
                var value = element.GetString();
                if (!string.IsNullOrEmpty(value))
                {
                    var isAllowedEchoLocation = allowedTopLevelEchoTokens is not null
                        && allowedEchoProperties is not null
                        && ((depth == 1 && parentProp is not null && allowedEchoProperties.Contains(parentProp))
                            || inScalarEchoArray);

                    foreach (var tok in forbiddenTokens)
                    {
                        if (isAllowedEchoLocation && allowedTopLevelEchoTokens!.Contains(tok))
                        {
                            if (!requireExactEchoMatch || string.Equals(value, tok, StringComparison.OrdinalIgnoreCase))
                            {
                                continue;
                            }
                        }

                        if (value.Contains(tok, StringComparison.OrdinalIgnoreCase))
                        {
                            leaked.Add(tok);
                        }
                    }
                }
                break;

            case JsonValueKind.Array:
                var isEchoScalarArray = depth == 1
                    && parentProp is not null
                    && allowedEchoProperties is not null
                    && allowedEchoProperties.Contains(parentProp);
                foreach (var item in element.EnumerateArray())
                {
                    CollectLeaks(
                        item,
                        depth + 1,
                        parentProp: null,
                        inScalarEchoArray: isEchoScalarArray && item.ValueKind == JsonValueKind.String,
                        forbiddenTokens,
                        allowedTopLevelEchoTokens,
                        allowedEchoProperties,
                        requireExactEchoMatch,
                        leaked);
                }
                break;

            case JsonValueKind.Object:
                foreach (var prop in element.EnumerateObject())
                {
                    CollectLeaks(
                        prop.Value,
                        depth + 1,
                        parentProp: prop.Name,
                        inScalarEchoArray: false,
                        forbiddenTokens,
                        allowedTopLevelEchoTokens,
                        allowedEchoProperties,
                        requireExactEchoMatch,
                        leaked);
                }
                break;
        }
    }

    private static string Truncate(string s) => s.Length <= 240 ? s : s[..240] + "...";
}
