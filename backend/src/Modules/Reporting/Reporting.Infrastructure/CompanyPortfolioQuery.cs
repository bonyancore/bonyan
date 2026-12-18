using Construction.Core.Contracts.Queries;
using Construction.Cash.Contracts;
using Construction.Contracts.Contracts;
using Construction.Cost.Contracts.Queries;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts;
using Construction.Platform.Contracts.Identity;
using Construction.Procurement.Contracts;
using Construction.Reporting.Contracts;
using Construction.Reporting.Contracts.Dtos;
using Construction.Reporting.Core.Application;
using Construction.Reporting.Core.Domain;
using Construction.Reporting.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Construction.Reporting.Infrastructure;

internal sealed class CompanyPortfolioQuery(
    ReportingDbContext db,
    ITenantContext tenant,
    IProjectContext projects,
    ICompanyProjectSource core,
    ICostPortfolioQuery costs,
    ICashPortfolioQuery cash,
    IContractsPortfolioQuery contracts,
    IProcurementPortfolioQuery procurement,
    IPortfolioPlatformQuery platform,
    IPendingApprovalQuery approvals,
    IClock clock) : ICompanyPortfolioQuery
{
    public async Task<Result<CompanyPortfolioDto>> GetAsync(CompanyPortfolioRequest request, CancellationToken ct = default)
    {
        var validationError = PortfolioPeriodResolver.Validate(new CompanyPortfolioValidationInput(
            request.Period, request.From, request.To, request.ProjectStatus, request.Search, request.Page, request.PageSize, request.SortBy, request.SortDirection));
        if (validationError is not null)
        {
            var code = ReportingErrorCodes.PortfolioFilterInvalid;
            return Result.Failure<CompanyPortfolioDto>(Error.Validation(code, ReportingErrorCodes.English(code)));
        }

        var periodName = string.IsNullOrWhiteSpace(request.Period) ? "month" : request.Period!.Trim().ToLowerInvariant();
        var today = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);
        var (from, to) = PortfolioPeriodResolver.Resolve(periodName, request.From, request.To, today);

        var visibility = await projects.GetVisibleProjectsAsync(ct).ConfigureAwait(false);
    var tenantId = tenant.Current.Value;
        IReadOnlyCollection<Guid>? visibleIds = visibility.HasViewAll ? null : visibility.ProjectIds;
        if (visibleIds is not null && visibleIds.Count == 0)
            visibleIds = Array.Empty<Guid>();

        var projectStatus = request.ProjectStatus?.Trim().ToLowerInvariant();
        var search = string.IsNullOrWhiteSpace(request.Search) ? null : request.Search.Trim();

        var allProjects = await core.ListProjectsAsync(visibleIds, projectStatus, search, ct).ConfigureAwait(false);

        var baseCurrency = await core.GetBaseCurrencyAsync(ct).ConfigureAwait(false);

        var page = request.Page is > 0 ? request.Page.Value : 1;
        var pageSize = request.PageSize is > 0 and <= 100 ? request.PageSize.Value : 20;
        var sortBy = string.IsNullOrWhiteSpace(request.SortBy) ? "name" : request.SortBy!.Trim().ToLowerInvariant();
        var sortDirection = string.IsNullOrWhiteSpace(request.SortDirection) ? "asc" : request.SortDirection!.Trim().ToLowerInvariant();
        var descending = sortDirection == "desc";

        var projectIds = allProjects.Select(p => p.Id).ToArray();

        var costSummaries = projectIds.Length == 0
            ? []
            : await costs.GetPortfolioAsync(projectIds, to, ct).ConfigureAwait(false);
        var cashSummaries = projectIds.Length == 0
            ? []
            : await cash.GetPortfolioAsync(projectIds, to, ct).ConfigureAwait(false);
        var contractSummaries = projectIds.Length == 0
            ? []
            : await contracts.GetPortfolioAsync(projectIds, to, ct).ConfigureAwait(false);
        var procurementSummaries = projectIds.Length == 0
            ? []
            : await procurement.GetPortfolioAsync(projectIds, to, ct).ConfigureAwait(false);

        var costById = costSummaries.ToDictionary(x => x.ProjectId);
        var cashById = cashSummaries.ToDictionary(x => x.ProjectId);
        var contractById = contractSummaries.ToDictionary(x => x.ProjectId);
        var procurementById = procurementSummaries.ToDictionary(x => x.ProjectId);

        var rmProjects = projectIds.Length == 0
            ? []
            : await db.Projects.AsNoTracking()
                .Where(x => projectIds.Contains(x.ProjectId))
                .ToListAsync(ct)
                .ConfigureAwait(false);
        var rmByProject = rmProjects.ToDictionary(x => x.ProjectId);

        var tradeRows = projectIds.Length == 0
            ? []
            : await db.Trades.AsNoTracking()
                .Where(x => projectIds.Contains(x.ProjectId))
                .ToListAsync(ct)
                .ConfigureAwait(false);
        var lateTradeProjectIds = new HashSet<Guid>();
        var atRiskTradeProjectIds = new HashSet<Guid>();
        // Reporting read model does not carry per-trade status classification inputs cheaply;
        // trade status is derived from exceptions and progress below instead.

        var exceptionRows = projectIds.Length == 0
            ? []
            : await db.Exceptions.AsNoTracking()
                .Where(x => projectIds.Contains(x.ProjectId)
                    && (x.State == ExceptionStates.Open || x.State == ExceptionStates.Acknowledged))
                .ToListAsync(ct)
                .ConfigureAwait(false);
        var exceptionsByProject = exceptionRows
            .GroupBy(x => x.ProjectId)
            .ToDictionary(
                g => g.Key,
                g => new
                {
                    Critical = g.Count(x => x.Severity == ExceptionSeverities.Critical),
                    Warning = g.Count(x => x.Severity == ExceptionSeverities.Warning),
                    Total = g.Count()
                });

        var pendingApprovals = await approvals.ListAsync(ct).ConfigureAwait(false);
        var projectIdSet = projectIds.ToHashSet();
        var visibleApprovalRows = pendingApprovals
            .Where(a => a.ProjectId is null
                ? visibility.HasViewAll
                : projectIdSet.Contains(a.ProjectId.Value))
            .ToList();
        var approvalsByProject = visibleApprovalRows
            .Where(a => a.ProjectId is not null)
            .GroupBy(a => a.ProjectId!.Value)
            .ToDictionary(g => g.Key, g => g.Count());

        var platformLastActivity = projectIds.Length == 0
            ? new Dictionary<Guid, DateTimeOffset>()
            : await platform.GetLastActivityByProjectAsync(tenantId, visibility.HasViewAll ? null : projectIds, ct).ConfigureAwait(false);

        var managers = projectIds.Length == 0
            ? new Dictionary<Guid, ProjectManagerRecord>()
            : await platform.GetProjectManagersAsync(
                tenantId, projectIds, ct).ConfigureAwait(false);

        var healthCounts = new Dictionary<string, int>
        {
            ["healthy"] = 0,
            ["attention"] = 0,
            ["critical"] = 0,
            ["not_assessed"] = 0
        };
        var delayedProjects = 0;
        var attentionProjects = 0;
        var activeProjects = 0;
        var completedProjects = 0;

        var rows = new List<PortfolioProjectRowDto>();
        foreach (var project in allProjects)
        {
            var rm = rmByProject.GetValueOrDefault(project.Id);
            var cost = costById.GetValueOrDefault(project.Id);
            var cash = cashById.GetValueOrDefault(project.Id);
            var contract = contractById.GetValueOrDefault(project.Id);
            var proc = procurementById.GetValueOrDefault(project.Id);
            var exceptions = exceptionsByProject.GetValueOrDefault(project.Id);
            var openApprovals = approvalsByProject.GetValueOrDefault(project.Id);
            var openExceptions = exceptions?.Total ?? 0;
            var criticalExceptions = exceptions?.Critical ?? 0;

            var health = ClassifyHealth(project.Status, project.PlannedEndDate, rm?.ActualPct, exceptions?.Critical ?? 0, exceptions?.Warning ?? 0);
            healthCounts[health]++;

            if (project.Status is "active" or "closing" or "on_hold")
            {
                activeProjects++;
                if (project.PlannedEndDate is not null && project.PlannedEndDate < today)
                    delayedProjects++;
            }
            if (project.Status == "completed")
                completedProjects++;
            if (health is "attention" or "critical")
                attentionProjects++;

            var contractValueByCurrency = contract?.ContractValueByCurrency ?? new Dictionary<string, decimal>();
            var contractValue = contractValueByCurrency.TryGetValue(project.ContractCurrency, out var cv) ? cv : (decimal?)null;
            if (contractValue is null && contractValueByCurrency.Count == 0)
                contractValue = project.ContractValueAmount;

            var outstandingCertificates = contract?.SubmittedApplications ?? 0;

            var finance = request.IncludeCost && cost is not null
                ? new PortfolioProjectFinanceDto(
                    cost.Budget,
                    cost.Committed,
                    cost.Accrued,
                    cost.Budget is > 0 && cost.Accrued is not null
                        ? cost.Accrued.Value / cost.Budget.Value
                        : (decimal?)null)
                : null;

            var actualPct = rm?.ActualPct;
            var manager = managers.GetValueOrDefault(project.Id);

            rows.Add(new PortfolioProjectRowDto(
                project.Id,
                project.Code,
                project.NameAr,
                project.NameEn,
                project.Status,
                project.ProjectType,
                project.ClientNameAr,
                project.ClientNameEn,
                project.City ?? project.Governorate,
                manager?.NameAr,
                manager?.NameEn,
                project.ContractCurrency,
                contractValue ?? project.ContractValueAmount,
                finance,
                actualPct,
                null,
                project.PlannedEndDate,
                null,
                null,
                health,
                openApprovals,
                outstandingCertificates,
                openExceptions,
                platformLastActivity.TryGetValue(project.Id, out var last) ? last : project.UpdatedAt));
        }

        // Sort
        IEnumerable<PortfolioProjectRowDto> sorted = sortBy switch
        {
            "code" => descending ? rows.OrderByDescending(x => x.Code) : rows.OrderBy(x => x.Code),
            "status" => descending ? rows.OrderByDescending(x => x.Status) : rows.OrderBy(x => x.Status),
            "contractvalue" => descending ? rows.OrderByDescending(x => x.ContractValue) : rows.OrderBy(x => x.ContractValue),
            "plannedcompletiondate" => descending ? rows.OrderByDescending(x => x.PlannedCompletionDate) : rows.OrderBy(x => x.PlannedCompletionDate),
            "physicalprogress" => descending ? rows.OrderByDescending(x => x.ActualPct) : rows.OrderBy(x => x.ActualPct),
            "health" => descending ? rows.OrderByDescending(x => x.Health) : rows.OrderBy(x => x.Health),
            "lastactivity" => descending ? rows.OrderByDescending(x => x.LastActivityAt) : rows.OrderBy(x => x.LastActivityAt),
            _ => descending ? rows.OrderByDescending(x => x.NameAr) : rows.OrderBy(x => x.NameAr)
        };
        var ordered = ((IOrderedEnumerable<PortfolioProjectRowDto>)sorted).ThenBy(x => x.Code).ToList();

        var totalCount = ordered.Count;
        var paged = ordered.Skip((page - 1) * pageSize).Take(pageSize).ToList();

        // Financial overview
        PortfolioFinancialOverviewDto? financialOverview = null;
        if (request.IncludeCost)
        {
            decimal? SumNullable(IEnumerable<decimal?> values)
            {
                var list = values.Where(v => v.HasValue).Select(v => v!.Value).ToList();
                return list.Count == 0 ? null : list.Sum();
            }

            var contractValueByCurrency = new Dictionary<string, decimal>();
            foreach (var c in contractSummaries)
            {
                foreach (var kv in c.ContractValueByCurrency)
                {
                    contractValueByCurrency[kv.Key] = contractValueByCurrency.TryGetValue(kv.Key, out var existing)
                        ? existing + kv.Value
                        : kv.Value;
                }
            }

            var retentionByCurrency = new Dictionary<string, decimal>();
            foreach (var c in contractSummaries)
            {
                foreach (var kv in c.RetentionHeldByCurrency)
                {
                    retentionByCurrency[kv.Key] = retentionByCurrency.TryGetValue(kv.Key, out var existing)
                        ? existing + kv.Value
                        : kv.Value;
                }
            }

            var budget = SumNullable(costSummaries.Select(x => x.Budget));
            var committed = SumNullable(costSummaries.Select(x => x.Committed));
            var accrued = SumNullable(costSummaries.Select(x => x.Accrued));
            var invoiced = SumNullable(costSummaries.Select(x => x.Invoiced));
            var paid = SumNullable(costSummaries.Select(x => x.Paid));
            var collected = SumNullable(cashSummaries.Select(x => x.Collected));
            var outstanding = SumNullable(cashSummaries.Select(x => x.Outstanding));
            var remainingBudget = budget.HasValue && accrued.HasValue ? budget.Value - accrued.Value : (decimal?)null;
            var retentionHeld = retentionByCurrency.TryGetValue(baseCurrency, out var rh) ? (decimal?)rh : (decimal?)null;

            financialOverview = new PortfolioFinancialOverviewDto(
                baseCurrency,
                contractValueByCurrency,
                budget,
                committed,
                accrued,
                invoiced,
                paid,
                collected,
                outstanding,
                retentionHeld,
                remainingBudget);
        }

        // Work queue
        var workQueue = new PortfolioWorkQueueDto(
            visibleApprovalRows.Count,
            procurementSummaries.Sum(x => x.PendingPurchaseRequests),
            procurementSummaries.Sum(x => x.PendingPurchaseOrders),
            procurementSummaries.Sum(x => x.PendingGoodsReceipts),
            procurementSummaries.Sum(x => x.OverdueDeliveries),
            procurementSummaries.Sum(x => x.SupplierInvoiceExceptions),
            procurementSummaries.Sum(x => x.PendingPaymentBatches),
            contractSummaries.Sum(x => x.PendingApplications + x.SubmittedApplications));

        // Recent activity
        var activityFrom = new DateTimeOffset(from.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var activityTo = new DateTimeOffset(to.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var activityProjectIds = projectIds.Length == 0
            ? (visibility.HasViewAll ? null : Array.Empty<Guid>())
            : projectIds;
        var activityRows = await platform.ListActivityAsync(
            tenantId,
            activityProjectIds,
            activityFrom,
            activityTo,
            20,
            ct).ConfigureAwait(false);

        var projectCodeById = allProjects.ToDictionary(p => p.Id, p => p.Code);
        var recentActivity = activityRows.Select(a => new PortfolioActivityDto(
            a.Id,
            a.At,
            a.ModuleCode,
            a.EntityType,
            a.EntityId,
            a.ProjectId,
            a.ProjectId is not null && projectCodeById.TryGetValue(a.ProjectId.Value, out var code) ? code : null,
            a.Action,
            a.UserId)).ToList();

        var summary = new PortfolioSummaryDto(
            allProjects.Count,
            activeProjects,
            completedProjects,
            delayedProjects,
            attentionProjects,
            visibleApprovalRows.Count,
            exceptionRows.Count,
            exceptionRows.Count(x => x.Severity == ExceptionSeverities.Critical));

        var projectHealth = new PortfolioProjectHealthDto(
            healthCounts["healthy"],
            healthCounts["attention"],
            healthCounts["critical"],
            healthCounts["not_assessed"]);

        return Result.Success(new CompanyPortfolioDto(
            "1.0",
            new PortfolioPeriodDto(from, to, periodName),
            summary,
            projectHealth,
            financialOverview,
            workQueue,
            new PortfolioProjectPageDto(paged, page, pageSize, totalCount),
            recentActivity,
            clock.UtcNow));
    }

    private static string ClassifyHealth(
        string status,
        DateOnly? plannedEndDate,
        decimal? actualPct,
        int criticalExceptions,
        int warningExceptions)
    {
        var normalized = status.ToLowerInvariant();
        if (normalized is "draft" or "setup" or "closed" or "cancelled")
            return "not_assessed";
        if (normalized == "on_hold")
            return "critical";
        if (criticalExceptions > 0)
            return "critical";
        if (warningExceptions > 0)
            return "attention";
        if (plannedEndDate is not null && plannedEndDate < DateOnly.FromDateTime(DateTime.UtcNow))
            return "attention";
        if (actualPct is not null && actualPct < 0.5m && plannedEndDate is not null)
            return "attention";
        return "healthy";
    }
}