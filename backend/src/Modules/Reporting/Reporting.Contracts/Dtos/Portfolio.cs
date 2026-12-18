namespace Construction.Reporting.Contracts.Dtos;

public sealed record CompanyPortfolioDto(
    string SchemaVersion,
    PortfolioPeriodDto Period,
    PortfolioSummaryDto Summary,
    PortfolioProjectHealthDto ProjectHealth,
    PortfolioFinancialOverviewDto? FinancialOverview,
    PortfolioWorkQueueDto WorkQueue,
    PortfolioProjectPageDto Projects,
    IReadOnlyList<PortfolioActivityDto> RecentActivity,
    DateTimeOffset GeneratedAt);

public sealed record PortfolioPeriodDto(DateOnly From, DateOnly To, string Period);

public sealed record PortfolioSummaryDto(
    int TotalProjects,
    int ActiveProjects,
    int CompletedProjects,
    int DelayedProjects,
    int AttentionProjects,
    int PendingApprovals,
    int OpenExceptions,
    int CriticalExceptions);

public sealed record PortfolioProjectHealthDto(int Healthy, int Attention, int Critical, int NotAssessed);

public sealed record PortfolioFinancialOverviewDto(
    string Currency,
    IReadOnlyDictionary<string, decimal> ContractValueByCurrency,
    decimal? Budget,
    decimal? Committed,
    decimal? Accrued,
    decimal? Invoiced,
    decimal? Paid,
    decimal? Collected,
    decimal? OutstandingReceivables,
    decimal? RetentionHeld,
    decimal? RemainingBudget);

public sealed record PortfolioWorkQueueDto(
    int PendingApprovals,
    int PendingPurchaseRequests,
    int PendingPurchaseOrders,
    int PendingGoodsReceipts,
    int OverdueDeliveries,
    int SupplierInvoiceExceptions,
    int PendingPaymentBatches,
    int PendingCertificates);

public sealed record PortfolioProjectPageDto(
    IReadOnlyList<PortfolioProjectRowDto> Items,
    int Page,
    int PageSize,
    int TotalCount);

public sealed record PortfolioProjectRowDto(
    Guid ProjectId,
    string Code,
    string NameAr,
    string? NameEn,
    string Status,
    string ProjectType,
    string? ClientNameAr,
    string? ClientNameEn,
    string? Location,
    string? ProjectManagerNameAr,
    string? ProjectManagerNameEn,
    string ContractCurrency,
    decimal? ContractValue,
    PortfolioProjectFinanceDto? Finance,
    decimal? ActualPct,
    decimal? PlannedPct,
    DateOnly? PlannedCompletionDate,
    DateOnly? ForecastCompletionDate,
    decimal? ScheduleVarianceDays,
    string Health,
    int OpenApprovals,
    int OutstandingCertificates,
    int OpenExceptions,
    DateTimeOffset? LastActivityAt);

public sealed record PortfolioProjectFinanceDto(
    decimal? ApprovedBudget,
    decimal? CommittedCost,
    decimal? ActualCost,
    decimal? FinancialUtilization);

public sealed record PortfolioActivityDto(
    Guid Id,
    DateTimeOffset At,
    string ModuleCode,
    string EntityType,
    Guid? EntityId,
    Guid? ProjectId,
    string? ProjectCode,
    string Action,
    Guid? UserId);