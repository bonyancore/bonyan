namespace Construction.Core.Contracts;

public static class CorePermissions
{
    public const string PartyView = "core.party.view";
    public const string PartyCreate = "core.party.create";
    public const string PartyManage = "core.party.manage";
    public const string PartyApprove = "core.party.approve";
    public const string PartyBlock = "core.party.block";
    public const string PartyRequestBlock = "core.party.request_block";
    public const string PartyMerge = "core.party.merge";
    public const string PartyBankView = "core.party.bank_view";
    public const string PartyImport = "core.party.import";

    public const string ZoneView = "core.zone.view";
    public const string ZoneManage = "core.zone.manage";
    public const string ProjectView = "core.project.view";
    public const string ProjectCreate = "core.project.create";
    public const string ProjectManage = "core.project.manage";
    public const string ProjectActivateOverride = "core.project.activate_override";
    public const string ProjectClose = "core.project.close";
    public const string ProjectReopen = "core.project.reopen";
    public const string CostVisibilityView = "core.cost_visibility.view";

    public const string TradeView = "core.trade.view";
    public const string TradeManage = "core.trade.manage";
    public const string TradeImport = "core.trade.import";
    public const string TemplateView = "core.template.view";
    public const string TemplateApply = "core.template.apply";
    public const string TemplateManage = "core.template.manage";
    public const string SeedRun = "core.seed.run";

    public const string WorkPackageView = "core.work_package.view";
    public const string WorkPackageManage = "core.work_package.manage";

    public const string UnitView = "core.unit.view";
    public const string UnitManage = "core.unit.manage";
    public const string UnitImport = "core.unit.import";

    public const string CostCodeView = "core.cost_code.view";
    public const string CostCodeManage = "core.cost_code.manage";
    public const string CostCodeImport = "core.cost_code.import";

    public const string MaterialView = "core.material.view";
    public const string MaterialCreate = "core.material.create";
    public const string MaterialManage = "core.material.manage";
    public const string MaterialManageCatalog = "core.material.manage_catalog";
    public const string MaterialApprove = "core.material.approve";
    public const string MaterialMerge = "core.material.merge";
    public const string MaterialImport = "core.material.import";

    // COR-E1: Company settings, currencies, tax codes, fiscal calendar, exchange rates, holidays
    public const string CompanyView = "core.company.view";
    public const string CompanyManage = "core.company.manage";
    public const string TaxCodeView = "core.tax_code.view";
    public const string TaxCodeManage = "core.tax_code.manage";
    public const string FiscalCalendarView = "core.fiscal_calendar.view";
    public const string FiscalCalendarManage = "core.fiscal_calendar.manage";
    public const string ExchangeRateView = "core.exchange_rate.view";
    public const string ExchangeRateManage = "core.exchange_rate.manage";
    public const string CalendarView = "core.calendar.view";
    public const string CalendarManage = "core.calendar.manage";
}
