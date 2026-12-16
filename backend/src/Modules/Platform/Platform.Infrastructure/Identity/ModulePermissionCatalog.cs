using Construction.Platform.Core.Domain.Identity;

namespace Construction.Platform.Infrastructure.Identity;

/// <summary>Module-owned permissions that participate in the shared RBAC catalogue.</summary>
public static class ModulePermissionCatalog
{
    private static readonly IReadOnlyDictionary<string, string[]> DefaultRoleGrants =
        new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            ["procurement.purchase_request.create"] = ["tenant_admin", "procurement_officer"],
            ["procurement.purchase_request.view"] = ["tenant_admin", "procurement_officer", "project_manager", "superintendent", "foreman", "cost_qs_engineer"],
            ["procurement.purchase_order.create"] = ["tenant_admin", "procurement_officer"],
            ["procurement.purchase_order.view"] = ["tenant_admin", "procurement_officer", "project_manager", "superintendent", "cost_qs_engineer"],
            ["procurement.purchase_order.issue"] = ["tenant_admin", "procurement_officer"],
            ["procurement.purchase_order.amend"] = ["tenant_admin", "procurement_officer"],
            ["procurement.purchase_order.cancel"] = ["tenant_admin", "procurement_officer", "project_manager"],
            ["procurement.supplier.view"] = ["tenant_admin", "procurement_officer", "project_manager", "cost_qs_engineer"],
            ["procurement.goods_receipt.view"] = ["tenant_admin", "procurement_officer", "project_manager", "superintendent", "cost_qs_engineer"],
            ["procurement.supplier_invoice.view"] = ["tenant_admin", "procurement_officer", "project_manager", "finance_controller", "cost_qs_engineer"],
            ["procurement.price.view"] = ["tenant_admin", "procurement_officer", "project_manager", "finance_controller", "cost_qs_engineer"],
            ["planning.schedule.view"] = ["tenant_admin", "owner_executive", "project_manager", "superintendent", "foreman", "procurement_officer", "cost_qs_engineer", "contracts_manager", "document_controller", "qa_qc_engineer", "safety_officer"],
            ["planning.schedule.manage"] = ["tenant_admin", "project_manager", "superintendent"],
            ["planning.activity.view"] = ["tenant_admin", "owner_executive", "project_manager", "superintendent", "foreman", "procurement_officer", "cost_qs_engineer", "contracts_manager", "document_controller", "qa_qc_engineer", "safety_officer"],
            ["planning.activity.manage"] = ["tenant_admin", "project_manager", "superintendent"],
            ["planning.baseline.view"] = ["tenant_admin", "owner_executive", "project_manager", "superintendent", "cost_qs_engineer", "contracts_manager"],
            ["planning.baseline.create"] = ["tenant_admin", "project_manager"],
            ["planning.baseline.approve"] = ["tenant_admin", "project_manager"],
            ["reporting.dashboard.view"] = ["tenant_admin", "owner_executive", "project_manager", "superintendent", "finance_controller", "cost_qs_engineer", "contracts_manager"],
            ["reporting.dashboard.view_cost"] = ["tenant_admin", "owner_executive", "project_manager", "finance_controller", "cost_qs_engineer"],
            ["reporting.scorecard.view"] = ["tenant_admin", "owner_executive", "project_manager", "superintendent", "finance_controller", "cost_qs_engineer", "contracts_manager"],
            ["reporting.exception.view"] = ["tenant_admin", "owner_executive", "project_manager", "superintendent", "finance_controller", "cost_qs_engineer", "contracts_manager"],
            ["reporting.exception.acknowledge"] = ["tenant_admin", "owner_executive", "project_manager", "finance_controller", "cost_qs_engineer"],
            ["reporting.exception.dismiss"] = ["tenant_admin", "owner_executive", "project_manager"],
            ["reporting.exception_rule.view"] = ["tenant_admin", "owner_executive", "project_manager", "finance_controller", "cost_qs_engineer", "contracts_manager"],
            ["reporting.exception_rule.manage"] = ["tenant_admin", "owner_executive", "project_manager"],
            ["reporting.approval_backlog.view"] = ["tenant_admin", "owner_executive", "project_manager", "finance_controller"],
            ["planning.daily_report.create"] = ["tenant_admin", "project_manager", "superintendent", "foreman"],
            ["planning.daily_report.view"] = ["tenant_admin", "owner_executive", "project_manager", "superintendent", "foreman", "cost_qs_engineer"],
            ["planning.daily_report.review"] = ["tenant_admin", "project_manager", "superintendent"],
            ["planning.site_request.create"] = ["tenant_admin", "project_manager", "superintendent", "foreman"],
            ["planning.site_request.view"] = ["tenant_admin", "project_manager", "superintendent", "foreman", "procurement_officer"],
            ["planning.site_request.view_all"] = ["tenant_admin", "project_manager", "superintendent", "procurement_officer"],
            ["planning.site_request.confirm"] = ["tenant_admin", "project_manager", "superintendent"],
            ["planning.progress.create"] = ["tenant_admin", "project_manager", "superintendent", "foreman"],
            ["planning.progress.view"] = ["tenant_admin", "owner_executive", "project_manager", "superintendent", "foreman", "cost_qs_engineer", "contracts_manager"],
            ["planning.progress.verify"] = ["tenant_admin", "project_manager", "superintendent"],
            ["planning.progress_config.manage"] = ["tenant_admin", "project_manager", "superintendent"],
            ["core.party.view"] = ["tenant_admin", "owner_executive", "project_manager", "superintendent", "foreman", "procurement_officer", "finance_controller", "cost_qs_engineer", "contracts_manager", "document_controller", "qa_qc_engineer", "safety_officer", "estimator"],
            ["core.party.create"] = ["tenant_admin", "owner_executive", "procurement_officer"],
            ["core.party.manage"] = ["tenant_admin", "owner_executive", "procurement_officer"],
            ["core.party.approve"] = ["tenant_admin", "owner_executive"],
            ["core.party.block"] = ["tenant_admin", "owner_executive"],
            ["core.party.request_block"] = ["tenant_admin", "owner_executive", "procurement_officer", "project_manager"],
            ["core.party.merge"] = ["tenant_admin", "owner_executive"],
            ["core.party.bank_view"] = ["tenant_admin", "owner_executive", "finance_controller"],
            ["core.party.import"] = ["tenant_admin", "owner_executive", "procurement_officer"],
            ["core.unit.import"] = ["tenant_admin", "owner_executive", "project_manager", "cost_qs_engineer"],
            ["core.cost_code.import"] = ["tenant_admin", "owner_executive", "cost_qs_engineer", "finance_controller"],
            ["core.material.import"] = ["tenant_admin", "owner_executive", "procurement_officer", "cost_qs_engineer"],
            ["core.zone.view"] = ["tenant_admin", "owner_executive", "project_manager", "superintendent", "foreman", "procurement_officer", "cost_qs_engineer", "contracts_manager", "document_controller", "qa_qc_engineer", "safety_officer", "estimator"],
            ["core.zone.manage"] = ["tenant_admin", "owner_executive", "project_manager", "superintendent"],
            ["core.project.view"] = ["tenant_admin", "owner_executive", "project_manager", "superintendent", "foreman", "procurement_officer", "finance_controller", "cost_qs_engineer", "contracts_manager", "document_controller", "qa_qc_engineer", "safety_officer", "estimator"],
            ["core.project.create"] = ["tenant_admin", "owner_executive", "project_manager"],
            ["core.project.manage"] = ["tenant_admin", "owner_executive", "project_manager"],
            ["core.project.activate_override"] = ["owner_executive"],
            ["core.project.close"] = ["tenant_admin", "owner_executive", "project_manager"],
            ["core.project.reopen"] = ["tenant_admin", "owner_executive"],
            ["core.trade.view"] = ["tenant_admin", "owner_executive", "project_manager", "superintendent", "foreman", "procurement_officer", "finance_controller", "cost_qs_engineer", "contracts_manager", "document_controller", "qa_qc_engineer", "safety_officer", "estimator"],
            ["core.trade.manage"] = ["tenant_admin", "owner_executive", "project_manager", "cost_qs_engineer"],
            ["core.template.view"] = ["tenant_admin", "owner_executive", "project_manager", "superintendent", "foreman", "procurement_officer", "finance_controller", "cost_qs_engineer", "contracts_manager", "document_controller", "qa_qc_engineer", "safety_officer", "estimator"],
            ["core.template.apply"] = ["project_manager", "cost_qs_engineer"],
            ["core.template.manage"] = ["tenant_admin", "owner_executive", "cost_qs_engineer"],
            ["core.trade.import"] = ["tenant_admin", "owner_executive", "cost_qs_engineer"],
            ["core.seed.run"] = ["tenant_admin"],
            ["core.work_package.view"] = ["tenant_admin", "owner_executive", "project_manager", "superintendent", "foreman", "procurement_officer", "cost_qs_engineer", "contracts_manager", "qa_qc_engineer", "safety_officer", "estimator"],
            ["core.work_package.manage"] = ["tenant_admin", "project_manager", "superintendent"],
            ["core.unit.view"] = ["tenant_admin", "owner_executive", "project_manager", "superintendent", "foreman", "procurement_officer", "finance_controller", "cost_qs_engineer", "contracts_manager", "document_controller", "qa_qc_engineer", "safety_officer", "estimator"],
            ["core.unit.manage"] = ["tenant_admin", "owner_executive", "project_manager", "cost_qs_engineer"],
            ["core.cost_code.view"] = ["tenant_admin", "owner_executive", "project_manager", "superintendent", "foreman", "procurement_officer", "finance_controller", "cost_qs_engineer", "contracts_manager", "estimator"],
            ["core.cost_code.manage"] = ["tenant_admin", "owner_executive", "cost_qs_engineer", "finance_controller"],
            ["core.material.view"] = ["tenant_admin", "owner_executive", "project_manager", "superintendent", "foreman", "procurement_officer", "finance_controller", "cost_qs_engineer", "contracts_manager", "document_controller", "qa_qc_engineer", "safety_officer", "estimator"],
            ["core.material.create"] = ["tenant_admin", "owner_executive", "project_manager", "superintendent", "procurement_officer", "cost_qs_engineer", "estimator"],
            ["core.material.manage"] = ["tenant_admin", "owner_executive", "procurement_officer", "cost_qs_engineer"],
            ["core.material.manage_catalog"] = ["tenant_admin", "owner_executive", "cost_qs_engineer"],
            ["core.material.approve"] = ["tenant_admin", "owner_executive", "procurement_officer", "cost_qs_engineer"],
            ["core.material.merge"] = ["tenant_admin"],
            ["cost.budget.view"] = ["tenant_admin", "owner_executive", "project_manager", "finance_controller", "cost_qs_engineer", "contracts_manager"],
            ["cost.budget.view_amounts"] = ["tenant_admin", "owner_executive", "project_manager", "finance_controller", "cost_qs_engineer"],
            ["cost.budget.create"] = ["tenant_admin", "project_manager", "cost_qs_engineer"],
            ["cost.budget.update"] = ["tenant_admin", "project_manager", "cost_qs_engineer"],
            ["cost.budget.submit"] = ["tenant_admin", "project_manager", "cost_qs_engineer"],
            ["cost.budget.cancel"] = ["tenant_admin", "project_manager"],
            ["cost.budget.approve"] = ["tenant_admin", "owner_executive", "project_manager", "finance_controller"],
            ["cost.budget.import"] = ["tenant_admin", "cost_qs_engineer"],
            ["cost.period.view"] = ["tenant_admin", "owner_executive", "project_manager", "finance_controller", "cost_qs_engineer", "contracts_manager"],
            ["cost.period.prepare"] = ["tenant_admin", "finance_controller", "cost_qs_engineer"],
            ["cost.period.close"] = ["tenant_admin", "project_manager", "finance_controller"],
            ["cost.period.reopen"] = ["tenant_admin", "finance_controller"],
            ["cost.ledger.view"] = ["tenant_admin", "owner_executive", "project_manager", "finance_controller", "cost_qs_engineer", "contracts_manager"],
            // Spec 10 §10 permission matrix, plus the legacy Cash codes already granted on main.
            // The legacy write codes stay so existing grants keep working; tenant_admin keeps them
            // and keeps no Spec 10 write code. cost_qs_engineer has no Cash access in R1.
            ["cash.receivable.view"] = ["tenant_admin", "owner_executive", "project_manager", "finance_controller", "contracts_manager"],
            ["cash.receivable.create"] = ["tenant_admin", "finance_controller"],
            ["cash.receivable.update"] = ["tenant_admin", "finance_controller"],
            ["cash.receivable.manage"] = ["finance_controller"],
            ["cash.payable.view"] = ["tenant_admin", "owner_executive", "project_manager", "finance_controller", "procurement_officer"],
            ["cash.payable.create"] = ["tenant_admin", "finance_controller"],
            ["cash.payable.update"] = ["tenant_admin", "finance_controller"],
            ["cash.payable.plan"] = ["finance_controller"],
            ["cash.payable.propose"] = ["finance_controller", "procurement_officer"],
            ["cash.forecast.view"] = ["tenant_admin", "owner_executive", "project_manager", "finance_controller", "contracts_manager"]
        };

    public static readonly IReadOnlyList<PermissionCatalogSeed> Catalog =
    [
        new("planning.schedule.view", "planning", "schedule", "view", "عرض الخطة الزمنية", "View Schedule", "View the project schedule and activities", IsProjectScoped: true),
        new("planning.schedule.manage", "planning", "schedule", "manage", "إدارة الخطة الزمنية", "Manage Schedule", "Create and edit a project schedule", IsProjectScoped: true),
        new("planning.activity.view", "planning", "activity", "view", "عرض الأنشطة", "View Activities", "View planning activities", IsProjectScoped: true),
        new("planning.activity.manage", "planning", "activity", "manage", "إدارة الأنشطة", "Manage Activities", "Create, edit and remove planning activities", IsProjectScoped: true),
        new("planning.baseline.view", "planning", "baseline", "view", "عرض الخطة الأساسية", "View Baselines", "View baselines and planned progress", IsProjectScoped: true),
        new("planning.baseline.create", "planning", "baseline", "create", "إنشاء خطة أساسية", "Create Baseline", "Create and refresh a draft baseline", IsProjectScoped: true),
        new("planning.baseline.approve", "planning", "baseline", "approve", "اعتماد الخطة الأساسية", "Approve Baseline", "Approve a baseline", IsProjectScoped: true),
        new("reporting.dashboard.view", "reporting", "dashboard", "view", "عرض لوحة المشروع", "View Project Dashboard", "View the project dashboard", IsProjectScoped: true),
        new("reporting.dashboard.view_cost", "reporting", "dashboard", "view_cost", "عرض أرقام التكلفة في التقارير", "View Report Costs", "See cost figures on reports", IsProjectScoped: true),
        new("reporting.scorecard.view", "reporting", "scorecard", "view", "عرض بطاقة أداء البنود", "View Trade Scorecard", "View the trade scorecard", IsProjectScoped: true),
        new("reporting.exception.view", "reporting", "exception", "view", "عرض الاستثناءات", "View Exceptions", "View reporting exceptions", IsProjectScoped: true),
        new("reporting.exception.acknowledge", "reporting", "exception", "acknowledge", "إقرار وتأجيل الاستثناءات", "Acknowledge Exceptions", "Acknowledge and snooze reporting exceptions", IsProjectScoped: true),
        new("reporting.exception.dismiss", "reporting", "exception", "dismiss", "استبعاد الاستثناءات", "Dismiss Exceptions", "Dismiss reporting exceptions", IsProjectScoped: true),
        new("reporting.exception_rule.view", "reporting", "exception_rule", "view", "عرض قواعد الاستثناءات", "View Exception Rules", "View effective exception rule thresholds and overrides", IsProjectScoped: true),
        new("reporting.exception_rule.manage", "reporting", "exception_rule", "manage", "إدارة قواعد الاستثناءات", "Manage Exception Rules", "Manage exception rule thresholds and overrides", IsProjectScoped: true),
        new("reporting.approval_backlog.view", "reporting", "approval_backlog", "view", "عرض طابور الموافقات", "View Approval Backlog", "View pending and overdue approvals", IsProjectScoped: true),
        new("planning.daily_report.create", "planning", "daily_report", "create", "إنشاء تقرير يومي", "Create Daily Report", "Create and submit daily reports", IsProjectScoped: true),
        new("planning.daily_report.view", "planning", "daily_report", "view", "عرض التقارير اليومية", "View Daily Reports", "View daily reports within accessible projects", IsProjectScoped: true),
        new("planning.daily_report.review", "planning", "daily_report", "review", "مراجعة التقارير اليومية", "Review Daily Reports", "Review and return daily reports", IsProjectScoped: true),
        new("planning.site_request.create", "planning", "site_request", "create", "إنشاء طلب موقع", "Create Site Request", "Create and submit site requests", IsProjectScoped: true),
        new("planning.site_request.view", "planning", "site_request", "view", "عرض طلبات الموقع", "View Site Requests", "View site requests within accessible projects", IsProjectScoped: true),
        new("planning.site_request.view_all", "planning", "site_request", "view_all", "عرض كل طلبات الموقع", "View All Site Requests", "View all site requests within accessible projects", IsProjectScoped: true),
        new("planning.site_request.confirm", "planning", "site_request", "confirm", "تأكيد طلب الموقع", "Confirm Site Request", "Confirm and review site requests", IsProjectScoped: true),
        new("planning.progress.create", "planning", "progress", "create", "تسجيل التقدم", "Record Progress", "Record progress entries", IsProjectScoped: true),
        new("planning.progress.view", "planning", "progress", "view", "عرض التقدم", "View Progress", "View progress entries", IsProjectScoped: true),
        new("planning.progress.verify", "planning", "progress", "verify", "التحقق من التقدم", "Verify Progress", "Verify and reject progress entries", IsProjectScoped: true),
        new("planning.progress_config.manage", "planning", "progress_config", "manage", "إدارة إعدادات التقدم", "Manage Progress Configuration", "Configure work-package progress stages", IsProjectScoped: true),
        new("core.party.view", "core", "party", "view", "عرض الأطراف", "View Parties", "View parties in the active tenant"),
        new("core.party.create", "core", "party", "create", "إنشاء طرف", "Create Party", "Create parties in the active tenant"),
        new("core.party.manage", "core", "party", "manage", "إدارة الأطراف", "Manage Parties", "Manage party details and related records"),
        new("core.party.approve", "core", "party", "approve", "اعتماد الأطراف", "Approve Parties", "Approve or reject parties"),
        new("core.party.block", "core", "party", "block", "حظر الأطراف", "Block Parties", "Block parties"),
        new("core.party.request_block", "core", "party", "request_block", "طلب حظر طرف", "Request Party Block", "Ask for a party to be blocked"),
        new("core.party.merge", "core", "party", "merge", "دمج الأطراف", "Merge Parties", "Merge parties and review duplicate candidates", IsSensitive: true),
        new("core.party.bank_view", "core", "party", "bank_view", "عرض أرقام الحسابات البنكية", "View Party Bank Account Numbers", "View party bank account numbers unmasked", IsSensitive: true),
        new(
            "procurement.purchase_request.create", "procurement", "purchase_request", "create",
            "إنشاء طلب شراء", "Create Purchase Request", "Create and submit manual purchase requests",
            IsProjectScoped: true),
        new(
            "procurement.purchase_request.view", "procurement", "purchase_request", "view",
            "عرض طلبات الشراء", "View Purchase Requests", "View purchase requests within accessible projects",
            IsProjectScoped: true),
        new(
            "procurement.price.view", "procurement", "price", "view",
            "عرض الأسعار", "View Procurement Prices", "View estimated purchase prices",
            IsProjectScoped: true,
            IsSensitive: true),
        new(
            "procurement.purchase_order.view", "procurement", "purchase_order", "view",
            "عرض أوامر الشراء", "View Purchase Orders", "View purchase orders within accessible projects",
            IsProjectScoped: true),
        new(
            "procurement.purchase_order.create", "procurement", "purchase_order", "create",
            "إنشاء أوامر الشراء", "Create Purchase Orders", "Create, edit and submit purchase orders",
            IsProjectScoped: true),
        new(
            "procurement.purchase_order.issue", "procurement", "purchase_order", "issue",
            "إصدار أوامر الشراء", "Issue Purchase Orders", "Issue approved purchase orders",
            IsProjectScoped: true),
        new(
            "procurement.purchase_order.amend", "procurement", "purchase_order", "amend",
            "تعديل أوامر الشراء الصادرة", "Amend Purchase Orders", "Amend issued purchase orders",
            IsProjectScoped: true),
        new(
            "procurement.purchase_order.cancel", "procurement", "purchase_order", "cancel",
            "إلغاء أوامر الشراء", "Cancel Purchase Orders", "Cancel purchase orders",
            IsProjectScoped: true),
        new(
            "procurement.supplier.view", "procurement", "supplier", "view",
            "عرض الموردين", "View Suppliers", "View supplier profiles"),
        new(
            "procurement.goods_receipt.view", "procurement", "goods_receipt", "view",
            "عرض إذونات الاستلام", "View Goods Receipts", "View goods receipts within accessible projects",
            IsProjectScoped: true),
        new(
            "procurement.supplier_invoice.view", "procurement", "supplier_invoice", "view",
            "عرض فواتير الموردين", "View Supplier Invoices", "View supplier invoices within accessible projects",
            IsProjectScoped: true),
        new(
            "core.zone.view", "core", "zone", "view",
            "عرض مناطق المشروع", "View Project Zones", "View hierarchical project zones within accessible projects",
            IsProjectScoped: true),
        new(
            "core.zone.manage", "core", "zone", "manage",
            "إدارة مناطق المشروع", "Manage Project Zones", "Create, rename, move, and archive project zones",
            IsProjectScoped: true),
        new(
            "core.project.view", "core", "project", "view",
            "عرض المشاريع", "View Projects", "View project details within accessible projects",
            IsProjectScoped: true),
        new(
            "core.project.create", "core", "project", "create",
            "إنشاء مشروع", "Create Project", "Create new projects with generated PRJ codes"),
        new(
            "core.project.manage", "core", "project", "manage",
            "إدارة المشاريع", "Manage Projects", "Activate, hold, resume, cancel, and update projects",
            IsProjectScoped: true),
        new(
            "core.project.activate_override", "core", "project", "activate_override",
            "تفعيل المشروع رغم العوائق", "Activate Project Over Blockers", "Activate a project even though readiness blockers are open",
            IsProjectScoped: true,
            IsSensitive: true),
        new(
            "core.trade.view", "core", "trade", "view",
            "عرض بنود الأعمال", "View Trades", "View the trade library"),
        new(
            "core.template.manage", "core", "template", "manage",
            "إدارة القوالب", "Manage Trade Templates", "Create and edit trade templates and their items"),
        new(
            "core.trade.manage", "core", "trade", "manage",
            "إدارة التخصصات", "Manage Trades", "Create and edit trades in the tenant's library"),
        new("core.trade.import", "core", "trade", "import", "استيراد التخصصات", "Import Trades", "Import trades from a file"),
        new("core.template.view", "core", "template", "view",
            "عرض قوالب الأعمال", "View Trade Templates", "View trade templates and their items"),
        new(
            "core.template.apply", "core", "template", "apply",
            "تطبيق قالب الأعمال", "Apply Trade Template", "Create a project's work packages from a trade template",
            IsProjectScoped: true),
        new(
            "core.seed.run", "core", "seed", "run",
            "تهيئة البيانات المرجعية", "Seed Reference Data", "Create or refresh the tenant's seeded units, trades, cost codes and templates",
            IsSensitive: true),
        new(
            "core.project.close", "core", "project", "close",
            "إغلاق المشاريع", "Close Projects", "Begin closing and close projects",
            IsProjectScoped: true),
        new(
            "core.project.reopen", "core", "project", "reopen",
            "إعادة فتح المشاريع", "Reopen Projects", "Reopen closed projects",
            IsProjectScoped: true,
            IsSensitive: true),
        new(
            "core.work_package.view", "core", "work_package", "view",
            "عرض حزم العمل", "View Work Packages", "View work packages within accessible projects",
            IsProjectScoped: true),
        new(
            "core.work_package.manage", "core", "work_package", "manage",
            "إدارة حزم العمل", "Manage Work Packages", "Create and manage work package lifecycle states",
            IsProjectScoped: true),
        new(
            "core.unit.view", "core", "unit", "view",
            "عرض وحدات القياس", "View Units of Measure", "View the unit catalogue and run quantity conversions"),
        new(
            "core.unit.manage", "core", "unit", "manage",
            "إدارة وحدات القياس", "Manage Units of Measure", "Create, update, deactivate, and configure unit conversions"),
        new(
            "core.cost_code.view", "core", "cost_code", "view",
            "عرض أكواد التكلفة", "View Cost Codes", "View the cost code tree and its details"),
        new(
            "core.cost_code.manage", "core", "cost_code", "manage",
            "إدارة أكواد التكلفة", "Manage Cost Codes", "Create, update, deactivate, and reactivate cost codes"),
        new(
            "core.material.view", "core", "material", "view",
            "عرض المواد", "View Materials", "View the material catalog, categories and aliases"),
        new(
            "core.material.create", "core", "material", "create",
            "إنشاء مادة", "Create Material", "Create materials and add aliases"),
        new(
            "core.material.manage", "core", "material", "manage",
            "إدارة المواد", "Manage Materials", "Deactivate and reactivate materials and remove aliases"),
        new("core.unit.import", "core", "unit", "import", "استيراد وحدات القياس", "Import Units of Measure", "Import units of measure from a file"),
        new("core.cost_code.import", "core", "cost_code", "import", "استيراد أكواد التكلفة", "Import Cost Codes", "Import cost codes from a file"),
        new("core.party.import", "core", "party", "import", "استيراد الأطراف", "Import Parties", "Import parties from a file"),
        new("core.material.import", "core", "material", "import", "استيراد المواد", "Import Materials", "Import materials from a file"),
        new(
            "core.material.manage_catalog", "core", "material", "manage_catalog",
            "إدارة كتالوج المواد", "Manage Material Catalog", "Manage material categories and their specs schema"),
        new(
            "core.material.approve", "core", "material", "approve",
            "اعتماد مادة", "Approve Material", "Approve materials that are pending review"),
        new(
            "core.material.merge", "core", "material", "merge",
            "دمج المواد", "Merge Materials", "Merge a duplicate material into another one"),
        new(
            "cost.budget.view", "cost", "budget", "view",
            "عرض الموازنات", "View Project Budgets", "View budget versions, their lines and status"),
        new(
            "cost.budget.view_amounts", "cost", "budget", "view_amounts",
            "عرض مبالغ الموازنة", "View Budget Amounts", "See the money on a budget (amounts are hidden without it)"),
        new(
            "cost.budget.create", "cost", "budget", "create",
            "إنشاء موازنة", "Create Project Budgets", "Start a budget or a new version of an approved budget"),
        new(
            "cost.budget.update", "cost", "budget", "update",
            "تعديل بنود الموازنة", "Edit Budget Lines", "Replace or remove lines of a budget draft"),
        new(
            "cost.budget.submit", "cost", "budget", "submit",
            "إرسال الموازنة للاعتماد", "Submit Budgets for Approval", "Submit a draft budget for approval"),
        new(
            "cost.budget.cancel", "cost", "budget", "cancel",
            "إلغاء الموازنة", "Cancel Budgets", "Cancel a draft or submitted budget"),
        new(
            "cost.budget.approve", "cost", "budget", "approve",
            "اعتماد الموازنة", "Approve Budgets", "Approve or reject a submitted budget"),
        new(
            "cost.budget.import", "cost", "budget", "import",
            "استيراد بنود الموازنة", "Import Budget Lines", "Import budget lines from a spreadsheet"),
        new(
            "cost.period.view", "cost", "period", "view",
            "عرض فترات التكلفة", "View Cost Periods", "View cost periods and their close state"),
        new(
            "cost.period.prepare", "cost", "period", "prepare",
            "تحضير فترة التكلفة", "Prepare Cost Periods", "Prepare a cost period for accrual review and close"),
        new(
            "cost.period.close", "cost", "period", "close",
            "إغلاق فترة التكلفة", "Close Cost Periods", "Close a prepared cost period and write its snapshot"),
        new(
            "cost.period.reopen", "cost", "period", "reopen",
            "إعادة فتح فترة التكلفة", "Reopen Cost Periods", "Reopen the latest closed cost period with a reason"),
        new(
            "cost.ledger.view", "cost", "ledger", "view",
            "عرض دفتر التكلفة", "View Cost Ledger", "View ledger entries and the totals per cost measure"),
        new(
            "cash.receivable.view", "cash", "receivable", "view",
            "عرض الذمم المدينة النقدية", "View Cash Receivables", "View project cash receivables",
            IsProjectScoped: true),
        new(
            "cash.receivable.create", "cash", "receivable", "create",
            "إنشاء مستحق", "Create Receivables", "Create cash receivable entries"),
        new(
            "cash.receivable.update", "cash", "receivable", "update",
            "تحديث مستحق", "Update Receivables", "Update cash receivable status"),
        new(
            "cash.receivable.manage", "cash", "receivable", "manage",
            "إدارة الذمم المدينة النقدية", "Manage Cash Receivables", "Create, update and cancel manual cash receivables",
            IsProjectScoped: true),
        new(
            "cash.payable.view", "cash", "payable", "view",
            "عرض الذمم الدائنة النقدية", "View Cash Payables", "View project cash payables",
            IsProjectScoped: true),
        new(
            "cash.payable.create", "cash", "payable", "create",
            "إنشاء مدفوع", "Create Payables", "Create cash payable entries"),
        new(
            "cash.payable.update", "cash", "payable", "update",
            "تحديث مدفوع", "Update Payables", "Update cash payable status"),
        new(
            "cash.payable.plan", "cash", "payable", "plan",
            "تخطيط الدفعات النقدية", "Plan Cash Payables", "Set effective payment priority and planned pay date",
            IsProjectScoped: true),
        new(
            "cash.payable.propose", "cash", "payable", "propose",
            "اقتراح مواعيد الدفعات النقدية", "Propose Cash Payable Dates", "Propose a payment priority and pay date for finance confirmation",
            IsProjectScoped: true),
        new(
            "cash.forecast.view", "cash", "forecast", "view",
            "عرض التدفق النقدي المتوقع", "View Cash Forecast", "View the 13-week cash flow forecast",
            IsProjectScoped: true)
    ];

    public static readonly IReadOnlySet<string> All = new HashSet<string>(
        Catalog.Select(permission => permission.Code),
        StringComparer.Ordinal);

    public static IReadOnlyList<SystemRoleTemplate> ApplyDefaultRoleGrants(
        IReadOnlyList<SystemRoleTemplate> templates,
        IReadOnlySet<string> availablePermissionCodes)
    {
        return templates.Select(template =>
        {
            var moduleGrants = DefaultRoleGrants
                .Where(pair => availablePermissionCodes.Contains(pair.Key) && pair.Value.Contains(template.Code, StringComparer.Ordinal))
                .Select(pair => new RoleGrantTemplate(pair.Key, FieldScope.All));
            return template with { Grants = template.Grants.Concat(moduleGrants).ToArray() };
        }).ToArray();
    }
}
