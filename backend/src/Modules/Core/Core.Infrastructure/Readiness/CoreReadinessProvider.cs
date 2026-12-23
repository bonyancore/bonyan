using System.Text.Json;
using Construction.Core.Contracts.Queries;
using Construction.Core.Core.Domain.Parties;
using Construction.Core.Core.Domain.Projects;
using Construction.Core.Core.Domain.WorkPackages;
using Construction.Core.Core.Domain.Zones;
using Construction.Core.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Construction.Core.Infrastructure.Readiness;

/// <summary>Core's own activation checks (Spec 02 §4.2.4).</summary>
internal sealed class CoreReadinessProvider(CoreDbContext db) : IReadinessProvider
{
    public const string ClientSet = "core.client_set";
    public const string DatesSet = "core.dates_set";
    public const string FiscalPeriodCovers = "core.fiscal_period_covers";
    public const string FxAvailable = "core.fx_available";
    public const string WorkPackagesExist = "core.work_packages_exist";
    public const string WorkPackagesHaveCostCodes = "core.work_packages_have_cost_codes";
    public const string ZonesExist = "core.zones_exist";
    public const string CostCodesExist = "core.cost_codes_exist";
    public const string UnitsExist = "core.units_exist";

    private const string Passed = "core.checklist.passed";

    public string ProviderName => "core";

    public async Task<IReadOnlyList<ReadinessCheckDto>> EvaluateAsync(Guid projectId, CancellationToken ct = default)
    {
        var project = await db.Projects.AsNoTracking()
            .SingleOrDefaultAsync(p => p.Id == projectId, ct)
            .ConfigureAwait(false);
        if (project is null)
        {
            return [];
        }

        PartyStatus? clientStatus = project.ClientPartyId is { } clientId
            ? await db.Parties.Where(p => p.Id == clientId).Select(p => (PartyStatus?)p.Status)
                .SingleOrDefaultAsync(ct).ConfigureAwait(false)
            : null;

        var datesSet = project.PlannedStartDate is { } start
                       && project.PlannedEndDate is { } end
                       && end >= start;

        var live = db.WorkPackages.Where(w => w.ProjectId == projectId && w.Status != WorkPackageStatus.Archived);
        var workPackages = await live.CountAsync(ct).ConfigureAwait(false);
        var withoutCostCodes = await live
            .CountAsync(w => !db.WorkPackageCostCodes.Any(c => c.WorkPackageId == w.Id), ct)
            .ConfigureAwait(false);
        var hasZones = await db.Zones
            .AnyAsync(z => z.ProjectId == projectId && z.Status == ZoneStatus.Active, ct)
            .ConfigureAwait(false);
        var hasCostCodes = await db.CostCodes
            .AnyAsync(c => c.IsActive, ct)
            .ConfigureAwait(false);
        var hasUnits = await db.Units
            .AnyAsync(ct)
            .ConfigureAwait(false);

        var fiscalPeriodOk = project.PlannedStartDate is { } plannedStart &&
            await db.FiscalPeriods
                .AnyAsync(p => p.StartDate <= plannedStart && p.EndDate >= plannedStart && p.PeriodNo <= 12, ct)
                .ConfigureAwait(false);

        var baseCurrency = await db.CompanySettings
            .AsNoTracking()
            .Select(s => s.BaseCurrency)
            .FirstOrDefaultAsync(ct)
            .ConfigureAwait(false) ?? "EGP";

        var fxOk = string.Equals(project.ContractCurrency, baseCurrency, StringComparison.OrdinalIgnoreCase) ||
            await db.ExchangeRates
                .AnyAsync(r =>
                    (r.FromCurrency == project.ContractCurrency && r.ToCurrency == baseCurrency) ||
                    (r.FromCurrency == baseCurrency && r.ToCurrency == project.ContractCurrency), ct)
                .ConfigureAwait(false);

        return
        [
            Blocker(ClientSet, SetupSteps.Details, clientStatus == PartyStatus.Active,
                project.ClientPartyId is null ? "core.checklist.client_missing" : "core.checklist.client_not_active"),
            Blocker(DatesSet, SetupSteps.Details, datesSet, "core.checklist.dates_missing"),
            Blocker(FiscalPeriodCovers, SetupSteps.Details, fiscalPeriodOk, "core.checklist.fiscal_period_missing"),
            Blocker(FxAvailable, SetupSteps.Details, fxOk, "core.checklist.fx_rate_missing"),
            Blocker(WorkPackagesExist, SetupSteps.Template, workPackages > 0, "core.checklist.work_packages_missing"),
            Warning(WorkPackagesHaveCostCodes, withoutCostCodes == 0, "core.checklist.cost_codes_missing",
                withoutCostCodes > 0 ? JsonSerializer.SerializeToDocument(new { count = withoutCostCodes }) : null),
            Warning(ZonesExist, hasZones, "core.checklist.zones_missing"),
            Warning(CostCodesExist, hasCostCodes, "core.checklist.cost_codes_master_missing"),
            Warning(UnitsExist, hasUnits, "core.checklist.units_master_missing"),
        ];
    }

    private static ReadinessCheckDto Blocker(string key, string step, bool passed, string failure) => new(
        key, step, ReadinessSeverities.Blocker,
        passed ? ReadinessResults.Pass : ReadinessResults.Fail,
        passed ? Passed : failure);

    private static ReadinessCheckDto Warning(string key, bool passed, string failure, JsonDocument? parameters = null) => new(
        key, SetupSteps.Template, ReadinessSeverities.Warning,
        passed ? ReadinessResults.Pass : ReadinessResults.Fail,
        passed ? Passed : failure, parameters);
}
