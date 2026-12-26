namespace Construction.Tenant.Isolation.Tests;

public enum EndpointClassification
{
    TenantScopedList,
    TenantScopedSingleRead,
    TenantScopedUserRead,
    TenantScopedAggregate,
    GlobalOrPublic,
    OperatorOnly
}

public sealed record EndpointIdentity(
    string HttpMethod,
    string NormalizedRoutePattern,
    string EndpointName);

public sealed record EndpointRegistryEntry(
    string HttpMethod,
    string NormalizedRoutePattern,
    string EndpointName,
    string Module,
    EndpointClassification Classification,
    string? ExclusionReason = null)
{
    public bool RequiresTenantIsolationTest => Classification is
        EndpointClassification.TenantScopedList or
        EndpointClassification.TenantScopedSingleRead or
        EndpointClassification.TenantScopedUserRead or
        EndpointClassification.TenantScopedAggregate;

    public EndpointIdentity Identity => new(
        HttpMethod.ToUpperInvariant(),
        NormalizeRoutePattern(NormalizedRoutePattern),
        EndpointName);

    public static string NormalizeRoutePattern(string? rawText)
    {
        if (string.IsNullOrWhiteSpace(rawText))
        {
            return "/";
        }

        var trimmed = rawText.Trim();
        if (!trimmed.StartsWith('/'))
        {
            trimmed = "/" + trimmed;
        }

        if (trimmed.Length > 1)
        {
            trimmed = trimmed.TrimEnd('/');
        }

        return trimmed.ToLowerInvariant();
    }
}

public static class EndpointCoverageRegistry
{
    public static IReadOnlyList<EndpointRegistryEntry> Entries { get; } =
    [
        // Host (4)
        new("GET", "/health", "Health", "Host", EndpointClassification.GlobalOrPublic, "Anonymous host liveness probe"),
        new("GET", "/health/live", "HealthLive", "Host", EndpointClassification.GlobalOrPublic, "Anonymous host liveness probe"),
        new("GET", "/health/ready", "HealthReady", "Host", EndpointClassification.GlobalOrPublic, "Anonymous host readiness probe"),
        new("GET", "/openapi/{documentname}.json", "HTTP: GET /openapi/{documentName}.json", "Host", EndpointClassification.GlobalOrPublic, "Development-only OpenAPI specification document"),

        // Cash (6)
        new("GET", "/api/v1/cash/receivables", "ListReceivables", "Cash", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/cash/receivables/{id:guid}", "GetReceivable", "Cash", EndpointClassification.TenantScopedSingleRead),
        new("GET", "/api/v1/cash/receivables/{id:guid}/history", "GetReceivableHistory", "Cash", EndpointClassification.TenantScopedSingleRead),
        new("GET", "/api/v1/cash/aging/receivables", "GetReceivablesAging", "Cash", EndpointClassification.TenantScopedAggregate),
        new("GET", "/api/v1/cash/aging/payables", "GetPayablesAging", "Cash", EndpointClassification.TenantScopedAggregate),
        new("GET", "/api/v1/cash/bank-accounts", "ListCashBankAccounts", "Cash", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/cash/bank-accounts/{id:guid}", "GetCashBankAccount", "Cash", EndpointClassification.TenantScopedSingleRead),
        new("GET", "/api/v1/cash/bank-statements", "ListCashBankStatements", "Cash", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/cash/bank-statements/{id:guid}", "GetCashBankStatement", "Cash", EndpointClassification.TenantScopedSingleRead),
        new("GET", "/api/v1/cash/bank-statements/{id:guid}/export", "ExportCashBankStatement", "Cash", EndpointClassification.TenantScopedSingleRead),
        new("GET", "/api/v1/cash/receivables/{receivableid:guid}/date-overrides", "ListReceivableDateOverrides", "Cash", EndpointClassification.TenantScopedSingleRead),
        new("GET", "/api/v1/cash/receivables/{receivableid:guid}/follow-ups", "ListReceivableFollowUps", "Cash", EndpointClassification.TenantScopedSingleRead),
        new("GET", "/api/v1/cash/receivables/{receivableid:guid}/write-offs", "ListReceivableWriteOffs", "Cash", EndpointClassification.TenantScopedSingleRead),
        new("GET", "/api/v1/cash/cheques", "ListCashCheques", "Cash", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/cash/cheques/{id:guid}", "GetCashCheque", "Cash", EndpointClassification.TenantScopedSingleRead),
        new("GET", "/api/v1/cash/commitments", "ListCashCommitments", "Cash", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/cash/commitments/{id:guid}", "GetCashCommitment", "Cash", EndpointClassification.TenantScopedSingleRead),
        new("GET", "/api/v1/cash/payment-proposals", "ListCashPaymentProposals", "Cash", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/cash/payment-proposals/{id:guid}", "GetCashPaymentProposal", "Cash", EndpointClassification.TenantScopedSingleRead),
        new("GET", "/api/v1/cash/payroll-plans", "ListCashPayrollPlans", "Cash", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/cash/payroll-plans/{id:guid}", "GetCashPayrollPlan", "Cash", EndpointClassification.TenantScopedSingleRead),
        new("GET", "/api/v1/cash/planned-items", "ListCashPlannedItems", "Cash", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/cash/planned-items/{id:guid}", "GetCashPlannedItem", "Cash", EndpointClassification.TenantScopedSingleRead),
        new("GET", "/api/v1/cash/payables", "ListPayables", "Cash", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/cash/payables/{id:guid}", "GetPayable", "Cash", EndpointClassification.TenantScopedSingleRead),
        new("GET", "/api/v1/cash/payables/{id:guid}/history", "GetPayablePlanHistory", "Cash", EndpointClassification.TenantScopedSingleRead),
        new("GET", "/api/v1/cash/forecast", "GetCashForecast", "Cash", EndpointClassification.TenantScopedAggregate),
        new("GET", "/api/v1/cash/forecast/consolidated", "GetConsolidatedCashForecast", "Cash", EndpointClassification.TenantScopedAggregate),
        new("GET", "/api/v1/cash/forecast/settings", "GetForecastSettings", "Cash", EndpointClassification.TenantScopedAggregate),

        // Core (43)
        new("GET", "/api/v1/core/company-settings", "HTTP: GET /api/v1/core/company-settings", "Core", EndpointClassification.TenantScopedSingleRead),
        new("GET", "/api/v1/core/currencies", "HTTP: GET /api/v1/core/currencies", "Core", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/core/lookups", "HTTP: GET /api/v1/core/lookups", "Core", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/core/reference-usage", "HTTP: GET /api/v1/core/reference-usage", "Core", EndpointClassification.TenantScopedAggregate),
        new("GET", "/api/v1/core/exchange-rates", "HTTP: GET /api/v1/core/exchange-rates", "Core", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/core/exchange-rates/resolve", "HTTP: GET /api/v1/core/exchange-rates/resolve", "Core", EndpointClassification.TenantScopedSingleRead),
        new("GET", "/api/v1/core/fiscal-periods", "HTTP: GET /api/v1/core/fiscal-periods", "Core", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/core/fiscal-years", "HTTP: GET /api/v1/core/fiscal-years", "Core", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/core/holidays", "HTTP: GET /api/v1/core/holidays", "Core", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/core/tax-codes", "HTTP: GET /api/v1/core/tax-codes", "Core", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/core/tax-codes/resolve", "HTTP: GET /api/v1/core/tax-codes/resolve", "Core", EndpointClassification.TenantScopedSingleRead),
        new("GET", "/api/v1/core/cost-codes", "ListCostCodes", "Core", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/core/cost-codes/tree", "GetCostCodeTree", "Core", EndpointClassification.TenantScopedAggregate),
        new("GET", "/api/v1/core/cost-codes/{id:guid}", "GetCostCode", "Core", EndpointClassification.TenantScopedSingleRead),
        new("GET", "/api/v1/core/cost-codes/{id:guid}/usage", "GetCostCodeUsage", "Core", EndpointClassification.TenantScopedSingleRead),
        new("GET", "/api/v1/core/material-categories", "ListMaterialCategories", "Core", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/core/material-categories/{id:guid}/attributes", "ListMaterialCategoryAttributes", "Core", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/core/materials", "ListMaterials", "Core", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/core/materials/{id:guid}", "GetMaterial", "Core", EndpointClassification.TenantScopedSingleRead),
        new("GET", "/api/v1/core/parties", "ListParties", "Core", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/core/parties/{id:guid}", "GetParty", "Core", EndpointClassification.TenantScopedSingleRead),
        new("GET", "/api/v1/core/parties/{id:guid}/block-history", "GetPartyBlockHistory", "Core", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/core/parties/{id:guid}/scopes", "GetPartyScopes", "Core", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/core/parties/{id:guid}/bank-accounts", "ListPartyBankAccounts", "Core", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/core/party-duplicates", "ListPartyDuplicates", "Core", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/core/merge-log", "ListMergeLog", "Core", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/core/projects/{id:guid}/members", "ListCoreProjectMembers", "Core", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/core/projects/{id:guid}", "GetProject", "Core", EndpointClassification.TenantScopedSingleRead),
        new("GET", "/api/v1/core/projects", "ListProjects", "Core", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/core/trades", "ListTrades", "Core", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/core/trade-templates", "ListTradeTemplates", "Core", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/core/trade-templates/{id:guid}", "GetTradeTemplate", "Core", EndpointClassification.TenantScopedSingleRead),
        new("GET", "/api/v1/core/projects/{id:guid}/setup", "GetProjectSetup", "Core", EndpointClassification.TenantScopedSingleRead),
        new("GET", "/api/v1/core/projects/{id:guid}/setup-steps", "GetProjectSetupSteps", "Core", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/core/projects/{id:guid}/readiness", "GetProjectReadiness", "Core", EndpointClassification.TenantScopedSingleRead),
        new("GET", "/api/v1/core/units", "ListUnits", "Core", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/core/units/{id:guid}", "GetUnit", "Core", EndpointClassification.TenantScopedSingleRead),
        new("GET", "/api/v1/core/unit-conversions", "ListUnitConversions", "Core", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/core/work-packages/validate", "ValidateWorkPackageCostCode", "Core", EndpointClassification.TenantScopedAggregate),
        new("GET", "/api/v1/core/work-packages/{id:guid}", "GetWorkPackage", "Core", EndpointClassification.TenantScopedSingleRead),
        new("GET", "/api/v1/core/work-packages", "ListWorkPackages", "Core", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/core/projects/{projectId:guid}/work-packages", "ListProjectWorkPackages", "Core", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/core/projects/{id:guid}/zones", "GetZoneTree", "Core", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/core/zones/{zid:guid}", "GetZone", "Core", EndpointClassification.TenantScopedSingleRead),

        // Cost (14)
        new("GET", "/api/v1/cost/budgets", "ListBudgets", "Cost", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/cost/budgets/{id:guid}", "GetBudget", "Cost", EndpointClassification.TenantScopedSingleRead),
        new("GET", "/api/v1/cost/budgets/{id:guid}/compare/{otherId:guid}", "CompareBudgets", "Cost", EndpointClassification.TenantScopedSingleRead),
        new("GET", "/api/v1/cost/budgets/{budgetId:guid}/transfers", "ListBudgetTransfers", "Cost", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/cost/budgets/{budgetId:guid}/transfers/{transferId:guid}", "GetBudgetTransfer", "Cost", EndpointClassification.TenantScopedSingleRead),
        new("GET", "/api/v1/cost/earned-value", "GetEarnedValue", "Cost", EndpointClassification.TenantScopedAggregate),
        new("GET", "/api/v1/cost/earned-value/s-curve", "GetEarnedValueSCurve", "Cost", EndpointClassification.TenantScopedAggregate),
        new("GET", "/api/v1/cost/earned-value/snapshots/{id:guid}", "GetEarnedValueSnapshot", "Cost", EndpointClassification.TenantScopedSingleRead),
        new("GET", "/api/v1/cost/earned-value/snapshots", "ListEarnedValueSnapshots", "Cost", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/cost/ledger", "ListCostLedgerEntries", "Cost", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/cost/ledger/summary", "GetCostLedgerSummary", "Cost", EndpointClassification.TenantScopedAggregate),
        new("GET", "/api/v1/cost/ledger/unallocated", "GetCostLedgerUnallocated", "Cost", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/cost/financials/work-packages", "GetWorkPackageFinancials", "Cost", EndpointClassification.TenantScopedAggregate),
        new("GET", "/api/v1/cost/financials/cost-codes", "GetCostCodeFinancials", "Cost", EndpointClassification.TenantScopedAggregate),
        new("GET", "/api/v1/cost/posting-suspense", "ListPostingSuspense", "Cost", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/cost/periods", "ListCostPeriods", "Cost", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/cost/periods/{id:guid}", "GetCostPeriod", "Cost", EndpointClassification.TenantScopedSingleRead),

        // Docs (2)
        new("GET", "/api/v1/docs/documents", "ListDocuments", "Docs", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/docs/documents/{id:guid}", "GetDocument", "Docs", EndpointClassification.TenantScopedSingleRead),

        // Planning (15)
        new("GET", "/api/v1/planning/projects/{projectId:guid}/settings", "GetPlanningSettings", "Planning", EndpointClassification.TenantScopedSingleRead),
        new("GET", "/api/v1/planning/projects/{projectId:guid}/baselines", "ListBaselines", "Planning", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/planning/projects/{projectId:guid}/progress-curve", "GetProgressCurve", "Planning", EndpointClassification.TenantScopedAggregate),
        new("GET", "/api/v1/planning/baselines/{baselineId:guid}", "GetBaseline", "Planning", EndpointClassification.TenantScopedSingleRead),
        new("GET", "/api/v1/planning/projects/{projectId:guid}/planned-progress", "GetPlannedProgress", "Planning", EndpointClassification.TenantScopedAggregate),
        new("GET", "/api/v1/planning/daily-reports/{id:guid}", "GetDailyReport", "Planning", EndpointClassification.TenantScopedSingleRead),
        new("GET", "/api/v1/planning/daily-reports", "ListDailyReports", "Planning", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/planning/progress-entries/{id:guid}", "GetProgressEntry", "Planning", EndpointClassification.TenantScopedSingleRead),
        new("GET", "/api/v1/planning/progress-entries", "ListProgressEntries", "Planning", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/planning/progress-entries/verification-queue", "ProgressVerificationQueue", "Planning", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/planning/projects/{projectId:guid}/schedule", "GetProjectSchedule", "Planning", EndpointClassification.TenantScopedSingleRead),
        new("GET", "/api/v1/planning/schedules/{scheduleId:guid}", "GetSchedule", "Planning", EndpointClassification.TenantScopedSingleRead),
        new("GET", "/api/v1/planning/site-requests/{id:guid}", "GetSiteRequest", "Planning", EndpointClassification.TenantScopedSingleRead),
        new("GET", "/api/v1/planning/site-requests", "ListSiteRequests", "Planning", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/planning/site-requests/queue", "SiteRequestQueue", "Planning", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/planning/work-packages/{workPackageId:guid}/stages", "GetWorkPackageStages", "Planning", EndpointClassification.TenantScopedList),

        // Platform (39: 34 tenant-scoped, 1 GlobalOrPublic, 4 OperatorOnly)
        new("GET", "/api/v1/platform/audit", "SearchAuditLog", "Platform", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/platform/audit/records/{entityType}/{entityId:guid}", "GetAuditRecordHistory", "Platform", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/platform/auth/me", "GetCurrentUser", "Platform", EndpointClassification.TenantScopedUserRead),
        new("GET", "/api/v1/platform/entitlements/me", "GetMyEntitlements", "Platform", EndpointClassification.TenantScopedUserRead),
        new("GET", "/api/v1/platform/plans", "GetPublicPlans", "Platform", EndpointClassification.GlobalOrPublic, "Anonymous public subscription plan catalogue"),
        new("GET", "/operator/v1/tenants", "OperatorListTenants", "Platform", EndpointClassification.OperatorOnly, "OperatorBearer-only control-plane endpoint"),
        new("GET", "/operator/v1/tenants/{id:guid}", "OperatorGetTenant", "Platform", EndpointClassification.OperatorOnly, "OperatorBearer-only control-plane endpoint"),
        new("GET", "/operator/v1/catalog", "OperatorGetCatalog", "Platform", EndpointClassification.OperatorOnly, "OperatorBearer-only control-plane endpoint"),
        new("GET", "/operator/v1/plans", "OperatorListPlans", "Platform", EndpointClassification.OperatorOnly, "OperatorBearer-only control-plane endpoint"),
        new("GET", "/api/v1/platform/projects/{projectId:guid}/members", "ListProjectMembers", "Platform", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/platform/me/permissions", "GetMyPermissions", "Platform", EndpointClassification.TenantScopedUserRead),
        new("GET", "/api/v1/platform/permissions", "ListPermissionsCatalogue", "Platform", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/platform/roles", "ListRoles", "Platform", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/platform/roles/{id:guid}", "GetRoleById", "Platform", EndpointClassification.TenantScopedSingleRead),
        new("GET", "/api/v1/platform/roles/{id:guid}/permissions", "GetRolePermissions", "Platform", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/platform/roles/{id:guid}/limits", "GetRoleLimits", "Platform", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/platform/users/{id:guid}/roles", "GetUserRoles", "Platform", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/platform/users", "ListUsers", "Platform", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/platform/approvals/instances/{id:guid}", "GetApprovalInstance", "Platform", EndpointClassification.TenantScopedSingleRead),
        new("GET", "/api/v1/platform/approvals/policies", "ListApprovalPolicies", "Platform", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/platform/approvals/inbox", "ListApprovalInbox", "Platform", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/platform/my-work", "GetMyWork", "Platform", EndpointClassification.TenantScopedUserRead),
        new("GET", "/api/v1/platform/approvals/instances/{id:guid}/decisions", "ListApprovalDecisions", "Platform", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/platform/files/{id:guid}", "GetFileMetadata", "Platform", EndpointClassification.TenantScopedSingleRead),
        new("GET", "/api/v1/platform/files/{id:guid}/links", "ListFileLinks", "Platform", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/platform/files/by-entity", "ListFilesByEntity", "Platform", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/platform/import-types", "ListImportTypes", "Platform", EndpointClassification.TenantScopedUserRead),
        new("GET", "/api/v1/platform/imports/{id:guid}", "GetImport", "Platform", EndpointClassification.TenantScopedSingleRead),
        new("GET", "/api/v1/platform/imports/{id:guid}/rows", "ListImportRows", "Platform", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/platform/imports/{id:guid}/errors", "ListImportErrors", "Platform", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/platform/imports/{id:guid}/error-file", "DownloadImportErrorFile", "Platform", EndpointClassification.TenantScopedSingleRead),
        new("GET", "/api/v1/platform/notifications/inbox", "GetNotificationInbox", "Platform", EndpointClassification.TenantScopedUserRead),
        new("GET", "/api/v1/platform/notifications/inbox/unread-count", "GetNotificationUnreadCount", "Platform", EndpointClassification.TenantScopedUserRead),
        new("GET", "/api/v1/platform/notifications/preferences", "GetNotificationPreferences", "Platform", EndpointClassification.TenantScopedUserRead),
        new("GET", "/api/v1/platform/notifications/templates", "ListNotificationTemplates", "Platform", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/platform/number-series", "ListNumberSeries", "Platform", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/platform/number-series/{code}/allocations", "ListNumberAllocations", "Platform", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/platform/outbox/dead", "ListDeadOutboxMessages", "Platform", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/platform/outbox/dead/{id:guid}", "GetDeadOutboxMessage", "Platform", EndpointClassification.TenantScopedSingleRead),
        new("GET", "/api/v1/platform/outbox/lag", "GetOutboxLag", "Platform", EndpointClassification.TenantScopedAggregate),
        new("GET", "/api/v1/platform/tasks", "ListTasks", "Platform", EndpointClassification.TenantScopedUserRead),
        new("GET", "/api/v1/platform/tasks/{id:guid}", "GetTask", "Platform", EndpointClassification.TenantScopedSingleRead),
        new("GET", "/api/v1/platform/tasks/{id:guid}/comments", "ListTaskComments", "Platform", EndpointClassification.TenantScopedList),

        // Procurement (19)
        new("GET", "/api/v1/procurement/purchase-orders/{id:guid}/pdf", "PurchaseOrderPdf", "Procurement", EndpointClassification.TenantScopedSingleRead),
        new("GET", "/api/v1/procurement/return-notes", "ListReturnNotes", "Procurement", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/procurement/return-notes/{id:guid}", "GetReturnNote", "Procurement", EndpointClassification.TenantScopedSingleRead),
        new("GET", "/api/v1/procurement/goods-receipts", "ListGoodsReceipts", "Procurement", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/procurement/goods-receipts/{id:guid}", "GetGoodsReceipt", "Procurement", EndpointClassification.TenantScopedSingleRead),
        new("GET", "/api/v1/procurement/payment-batches", "ListPaymentBatches", "Procurement", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/procurement/payment-batches/{id:guid}", "GetPaymentBatch", "Procurement", EndpointClassification.TenantScopedSingleRead),
        new("GET", "/api/v1/procurement/payment-batches/{id:guid}/bank-file", "ExportPaymentBatchBankFile", "Procurement", EndpointClassification.TenantScopedSingleRead),
        new("GET", "/api/v1/procurement/purchase-orders", "ListPurchaseOrders", "Procurement", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/procurement/purchase-orders/{id:guid}", "GetPurchaseOrder", "Procurement", EndpointClassification.TenantScopedSingleRead),
        new("GET", "/api/v1/procurement/purchase-requests", "ListPurchaseRequests", "Procurement", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/procurement/purchase-requests/{id:guid}", "GetPurchaseRequest", "Procurement", EndpointClassification.TenantScopedSingleRead),
        new("GET", "/api/v1/procurement/rfqs", "ListRfqs", "Procurement", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/procurement/rfqs/{id:guid}", "GetRfq", "Procurement", EndpointClassification.TenantScopedSingleRead),
        new("GET", "/api/v1/procurement/rfqs/{id:guid}/comparison", "CompareRfqQuotes", "Procurement", EndpointClassification.TenantScopedSingleRead),
        new("GET", "/api/v1/procurement/suppliers", "ListProcurementSuppliers", "Procurement", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/procurement/suppliers/{partyId:guid}/profile", "GetSupplierProfile", "Procurement", EndpointClassification.TenantScopedSingleRead),
        new("GET", "/api/v1/procurement/supplier-invoices", "ListSupplierInvoices", "Procurement", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/procurement/supplier-invoices/{id:guid}", "GetSupplierInvoice", "Procurement", EndpointClassification.TenantScopedSingleRead),
        new("GET", "/api/v1/procurement/supplier-invoices/{id:guid}/match-result", "GetSupplierInvoiceMatchResult", "Procurement", EndpointClassification.TenantScopedSingleRead),

        // Reporting (11)
        new("GET", "/api/v1/company/portfolio", "GetCompanyPortfolio", "Reporting", EndpointClassification.TenantScopedAggregate),
        new("GET", "/api/v1/reporting/projects/{projectId:guid}/dashboard", "GetProjectDashboard", "Reporting", EndpointClassification.TenantScopedAggregate),
        new("GET", "/api/v1/reporting/projects/{projectId:guid}/kpi-trends", "GetProjectKpiTrends", "Reporting", EndpointClassification.TenantScopedAggregate),
        new("GET", "/api/v1/reporting/projects/{projectId:guid}/trade-scorecard", "GetTradeScorecard", "Reporting", EndpointClassification.TenantScopedAggregate),
        new("GET", "/api/v1/reporting/projects/{projectId:guid}/trade-scorecard/{workPackageId:guid}", "GetTradeScorecardRow", "Reporting", EndpointClassification.TenantScopedSingleRead),
        new("GET", "/api/v1/reporting/exceptions", "ListReportingExceptions", "Reporting", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/reporting/exceptions/summary", "GetReportingExceptionSummary", "Reporting", EndpointClassification.TenantScopedAggregate),
        new("GET", "/api/v1/reporting/exceptions/{id:guid}", "GetReportingException", "Reporting", EndpointClassification.TenantScopedSingleRead),
        new("GET", "/api/v1/reporting/projects/{projectId:guid}/exception-rules", "GetProjectExceptionRules", "Reporting", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/reporting/approval-backlog", "GetApprovalBacklog", "Reporting", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/reporting/approval-backlog/summary", "GetApprovalBacklogSummary", "Reporting", EndpointClassification.TenantScopedAggregate),

        // Contracts (15)
        new("GET", "/api/v1/contracts", "ListContracts", "Contracts", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/contracts/{id:guid}", "GetContract", "Contracts", EndpointClassification.TenantScopedSingleRead),
        new("GET", "/api/v1/contracts/{id:guid}/versions", "ListContractVersions", "Contracts", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/contracts/{contractId:guid}/boq-items", "ListContractBoq", "Contracts", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/contracts/{contractId:guid}/boq-mapping-gaps", "GetContractBoqMappingGaps", "Contracts", EndpointClassification.TenantScopedSingleRead),
        new("GET", "/api/v1/contracts/{contractId:guid}/boq-imports/{batchId:guid}/preview", "PreviewBoqImport", "Contracts", EndpointClassification.TenantScopedSingleRead),
        new("GET", "/api/v1/contracts/{contractId:guid}/measurement-sheets", "ListMeasurementSheets", "Contracts", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/measurement-sheets/{sheetId:guid}/lines", "ListMeasurementSheetLines", "Contracts", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/measurement-sheets/{sheetId:guid}/revisions", "ListMeasurementSheetRevisions", "Contracts", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/contracts/{contractId:guid}/variations", "ListContractVariations", "Contracts", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/variations", "ListVariations", "Contracts", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/variations/{id:guid}", "GetVariation", "Contracts", EndpointClassification.TenantScopedSingleRead),
        new("GET", "/api/v1/contracts/{contractId:guid}/payment-applications", "ListContractPaymentApplications", "Contracts", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/payment-applications", "ListPaymentApplications", "Contracts", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/payment-applications/{applicationId:guid}", "GetPaymentApplication", "Contracts", EndpointClassification.TenantScopedSingleRead),
        new("GET", "/api/v1/payment-applications/{applicationId:guid}/readiness", "CheckPaymentApplicationReadiness", "Contracts", EndpointClassification.TenantScopedSingleRead),
        new("GET", "/api/v1/payment-applications/{applicationId:guid}/history", "ListPaymentApplicationHistory", "Contracts", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/certificates/{certificateId:guid}", "GetPaymentCertificate", "Contracts", EndpointClassification.TenantScopedSingleRead),
        new("GET", "/api/v1/contracts/{id:guid}/retention", "GetContractRetention", "Contracts", EndpointClassification.TenantScopedSingleRead),
        new("GET", "/api/v1/contracts/{id:guid}/retention/ledger", "GetContractRetentionLedger", "Contracts", EndpointClassification.TenantScopedSingleRead),
        new("GET", "/api/v1/guarantees", "ListGuarantees", "Contracts", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/guarantees/{id:guid}", "GetGuarantee", "Contracts", EndpointClassification.TenantScopedSingleRead),
        new("GET", "/api/v1/closeout/punch-items", "ListPunchItems", "Closeout", EndpointClassification.TenantScopedList),
        new("GET", "/api/v1/closeout/punch-items/{id:guid}", "GetPunchItem", "Closeout", EndpointClassification.TenantScopedSingleRead),
    ];
}
