import {
  Banknote,
  BarChart3,
  HardHat,
  House,
  LayoutGrid,
  ListChecks,
  Settings,
  ShieldCheck,
  ShoppingBag,
  FileText,
  type LucideIcon,
} from "lucide-react";
import { PERMISSIONS, type PermissionCode } from "@/features/authorization";

export const sections = ["procurement", "documents", "projects"] as const;

export type Section = (typeof sections)[number];

export const isSection = (value: string): value is Section => sections.includes(value as Section);

export type NavGroup =
  | "command"
  | "work"
  | "projects"
  | "site"
  | "procurement"
  | "commercial"
  | "control"
  | "admin";

export type RouteStatus = "ready" | "partial" | "development";

/** Design-acceptance state, separate from product readiness (plan Phase 0). */
export type DesignStatus =
  | "not-reviewed"
  | "review-needed"
  | "in-progress"
  | "matched"
  | "blocked-by-backend"
  | "deferred";

export interface RouteNode {
  id: string;
  path: string;
  labelKey: string;
  parent?: string;
  status: RouteStatus;
  /** Visual/design acceptance against the artboards. Defaults to `not-reviewed`. */
  designStatus?: DesignStatus;
  /** Backend capability this screen still needs, when known. */
  backendDependency?: string;
  permission?: PermissionCode | readonly PermissionCode[];
  moduleCode?: string;
  icon?: LucideIcon;
  missing?: readonly string[];
}

export interface NavItemConfig {
  key: "home" | "tasks" | "procurement" | "site" | "money" | "documents" | "contracts" | "projects" | "reporting" | "portfolio" | "system";
  href: string;
  icon: typeof House;
  moduleCode?: string;
  group: NavGroup;
  permission?: PermissionCode | readonly PermissionCode[];
  hidden?: boolean;
}

export const navItems: readonly NavItemConfig[] = [
  { key: "home", href: "/dashboard", icon: House, group: "command" },
  { key: "portfolio", href: "/portfolio", icon: BarChart3, moduleCode: "reporting", group: "command" },
  { key: "tasks", href: "/tasks", icon: ListChecks, group: "work" },
  { key: "procurement", href: "/procurement", icon: ShoppingBag, moduleCode: "procurement", group: "procurement" },
  { key: "site", href: "/site", icon: HardHat, moduleCode: "planning", group: "site" },
  { key: "money", href: "/money", icon: Banknote, moduleCode: "cost", group: "commercial" },
  { key: "documents", href: "/documents", icon: ShieldCheck, moduleCode: "docs", group: "commercial" },
  { key: "contracts", href: "/contracts", icon: FileText, moduleCode: "contracts", group: "commercial", permission: PERMISSIONS.CONTRACTS_CONTRACT_VIEW },
  { key: "reporting", href: "/reporting/exceptions", icon: BarChart3, moduleCode: "reporting", group: "control" },
  { key: "projects", href: "/projects", icon: LayoutGrid, group: "projects" },
  {
    key: "system",
    href: "/system",
    icon: Settings,
    group: "admin",
    permission: [
      PERMISSIONS.USER_VIEW,
      PERMISSIONS.ROLE_VIEW,
      PERMISSIONS.AUDIT_VIEW,
      PERMISSIONS.APPROVAL_POLICY_VIEW,
      PERMISSIONS.APPROVAL_DECIDE,
      PERMISSIONS.APPROVAL_VIEW_ALL,
    ],
  },
];

export interface SystemTabConfig {
  slug: string;
  key: "roles" | "approvals" | "automation" | "masterData" | "notifications" | "users" | "audit" | "company" | "buildStatus";
  permission?: PermissionCode | readonly PermissionCode[];
  hidden?: boolean;
}

export const systemTabs: readonly SystemTabConfig[] = [
  { slug: "roles", key: "roles", permission: PERMISSIONS.ROLE_VIEW },
  { slug: "approvals", key: "approvals", permission: [
    PERMISSIONS.APPROVAL_POLICY_VIEW,
    PERMISSIONS.APPROVAL_DECIDE,
    PERMISSIONS.APPROVAL_VIEW_ALL,
    PERMISSIONS.REPORTING_APPROVAL_BACKLOG_VIEW,
  ] },
  { slug: "master-data", key: "masterData" },
  { slug: "automation", key: "automation", hidden: true },
  { slug: "notifications", key: "notifications" },
  { slug: "users", key: "users", permission: PERMISSIONS.USER_VIEW },
  { slug: "audit", key: "audit", permission: PERMISSIONS.AUDIT_VIEW },
  { slug: "company", key: "company", permission: [PERMISSIONS.CORE_COMPANY_VIEW, PERMISSIONS.ROLE_VIEW] },
  {
    slug: "build-status",
    key: "buildStatus",
    permission: [PERMISSIONS.ROLE_VIEW, PERMISSIONS.USER_VIEW],
  },
];

export const routeRegistry: readonly RouteNode[] = [
  { id: "home", path: "/dashboard", labelKey: "home", status: "partial", designStatus: "in-progress", icon: House, backendDependency: "AI draft endpoint", missing: ["AI draft card (no backend)"] },
  { id: "tasks", path: "/tasks", labelKey: "tasks", status: "ready", icon: ListChecks },
  { id: "portfolio", path: "/portfolio", labelKey: "portfolio", status: "ready", moduleCode: "reporting", icon: BarChart3 },

  { id: "procurement", path: "/procurement", labelKey: "procurement", status: "ready", designStatus: "in-progress", moduleCode: "procurement", icon: ShoppingBag },
  { id: "procurement-requests", path: "/procurement/purchase-requests", labelKey: "purchaseRequests", parent: "procurement", status: "ready", moduleCode: "procurement" },
  { id: "procurement-request-detail", path: "/procurement/purchase-requests/[id]", labelKey: "record", parent: "procurement-requests", status: "ready", moduleCode: "procurement" },
  { id: "procurement-rfqs", path: "/procurement/rfqs", labelKey: "rfqs", parent: "procurement", status: "ready", moduleCode: "procurement" },
  { id: "procurement-rfq-detail", path: "/procurement/rfqs/[id]", labelKey: "record", parent: "procurement-rfqs", status: "ready", moduleCode: "procurement" },
  { id: "procurement-orders", path: "/procurement/purchase-orders", labelKey: "purchaseOrders", parent: "procurement", status: "ready", moduleCode: "procurement" },
  { id: "procurement-order-detail", path: "/procurement/purchase-orders/[id]", labelKey: "record", parent: "procurement-orders", status: "ready", moduleCode: "procurement" },
  { id: "procurement-receipts", path: "/procurement/goods-receipts", labelKey: "goodsReceipts", parent: "procurement", status: "ready", moduleCode: "procurement" },
  { id: "procurement-receipt-detail", path: "/procurement/goods-receipts/[id]", labelKey: "record", parent: "procurement-receipts", status: "ready", moduleCode: "procurement" },
  { id: "procurement-returns", path: "/procurement/return-notes", labelKey: "returnNotes", parent: "procurement", status: "ready", moduleCode: "procurement" },
  { id: "procurement-return-detail", path: "/procurement/return-notes/[id]", labelKey: "record", parent: "procurement-returns", status: "ready", moduleCode: "procurement" },
  { id: "procurement-invoices", path: "/procurement/supplier-invoices", labelKey: "supplierInvoices", parent: "procurement", status: "ready", moduleCode: "procurement" },
  { id: "procurement-invoice-detail", path: "/procurement/supplier-invoices/[id]", labelKey: "record", parent: "procurement-invoices", status: "ready", moduleCode: "procurement" },
  { id: "procurement-batches", path: "/procurement/payment-batches", labelKey: "paymentBatches", parent: "procurement", status: "ready", moduleCode: "procurement" },
  { id: "procurement-suppliers", path: "/procurement/suppliers", labelKey: "suppliers", parent: "procurement", status: "ready", moduleCode: "procurement" },
  { id: "procurement-sourcing", path: "/procurement/sourcing", labelKey: "sourcing", parent: "procurement", status: "development", designStatus: "deferred", moduleCode: "procurement", backendDependency: "Sourcing run endpoints" },
  { id: "procurement-price-book", path: "/procurement/price-book", labelKey: "priceBook", parent: "procurement", status: "development", designStatus: "deferred", moduleCode: "procurement", backendDependency: "Price-book endpoints" },

  { id: "site", path: "/site", labelKey: "site", status: "ready", moduleCode: "planning", icon: HardHat },
  { id: "site-requests", path: "/site/requests", labelKey: "siteRequests", parent: "site", status: "ready", moduleCode: "planning" },
  { id: "site-request-detail", path: "/site/requests/[id]", labelKey: "record", parent: "site-requests", status: "ready", moduleCode: "planning" },
  { id: "site-daily-reports", path: "/site/daily-reports", labelKey: "dailyReports", parent: "site", status: "ready", moduleCode: "planning" },
  { id: "site-progress", path: "/site/progress", labelKey: "progress", parent: "site", status: "ready", moduleCode: "planning" },
  { id: "site-schedule", path: "/site/schedule", labelKey: "schedule", parent: "site", status: "ready", moduleCode: "planning" },
  { id: "site-closeout", path: "/site/closeout", labelKey: "closeout", parent: "site", status: "ready", moduleCode: "planning" },
  { id: "site-closeout-punch", path: "/site/closeout/punch-items/[id]", labelKey: "record", parent: "site-closeout", status: "ready", moduleCode: "planning" },

  { id: "money", path: "/money", labelKey: "money", status: "ready", moduleCode: "cost", icon: Banknote },
  { id: "cost-budgets", path: "/cost/budgets", labelKey: "budgets", parent: "money", status: "ready", moduleCode: "cost" },
  { id: "cost-ledger", path: "/cost/ledger", labelKey: "costLedger", parent: "money", status: "ready", moduleCode: "cost" },
  { id: "cost-periods", path: "/cost/periods", labelKey: "costPeriods", parent: "money", status: "ready", moduleCode: "cost" },
  { id: "cost-earned-value", path: "/cost/earned-value", labelKey: "earnedValue", parent: "money", status: "ready", moduleCode: "cost" },
  { id: "cash-forecast", path: "/cash/forecast", labelKey: "cashForecast", parent: "money", status: "ready", moduleCode: "cash" },
  { id: "cash-receivables", path: "/cash/receivables", labelKey: "receivables", parent: "money", status: "ready", moduleCode: "cash" },
  { id: "cash-payables", path: "/cash/payables", labelKey: "payables", parent: "money", status: "ready", moduleCode: "cash" },

  { id: "contracts", path: "/contracts", labelKey: "contracts", status: "ready", moduleCode: "contracts", icon: FileText, permission: PERMISSIONS.CONTRACTS_CONTRACT_VIEW },
  { id: "contract-detail", path: "/contracts/[id]", labelKey: "record", parent: "contracts", status: "ready", moduleCode: "contracts", permission: PERMISSIONS.CONTRACTS_CONTRACT_VIEW },
  { id: "contract-boq", path: "/contracts/[id]/boq", labelKey: "boq", parent: "contract-detail", status: "ready", moduleCode: "contracts" },
  { id: "contract-variations", path: "/contracts/[id]/variations", labelKey: "variations", parent: "contract-detail", status: "ready", moduleCode: "contracts" },
  { id: "contract-measurements", path: "/contracts/[id]/measurements", labelKey: "measurements", parent: "contract-detail", status: "ready", moduleCode: "contracts" },
  { id: "contract-retention", path: "/contracts/[id]/retention", labelKey: "retention", parent: "contract-detail", status: "ready", moduleCode: "contracts" },
  { id: "contract-versions", path: "/contracts/[id]/versions", labelKey: "versions", parent: "contract-detail", status: "ready", moduleCode: "contracts" },
  { id: "payment-applications", path: "/contracts/payment-applications", labelKey: "paymentApplications", parent: "contracts", status: "ready", moduleCode: "contracts" },
  { id: "payment-application-detail", path: "/contracts/payment-applications/[id]", labelKey: "record", parent: "payment-applications", status: "ready", moduleCode: "contracts" },

  { id: "documents", path: "/documents", labelKey: "documents", status: "partial", designStatus: "blocked-by-backend", moduleCode: "docs", icon: ShieldCheck, backendDependency: "RFI & transmittal endpoints", missing: ["RFI & transmittals (no backend)"] },
  { id: "reporting", path: "/reporting/exceptions", labelKey: "reporting", status: "ready", moduleCode: "reporting", icon: BarChart3 },

  { id: "projects", path: "/projects", labelKey: "projects", status: "ready", icon: LayoutGrid },
  { id: "project-new", path: "/projects/new", labelKey: "newProject", parent: "projects", status: "ready" },
  { id: "project-detail", path: "/projects/[id]", labelKey: "record", parent: "projects", status: "ready" },
  { id: "project-setup", path: "/projects/[id]/setup", labelKey: "setup", parent: "project-detail", status: "ready" },
  { id: "project-work-packages", path: "/projects/[id]/work-packages", labelKey: "workPackages", parent: "project-detail", status: "ready" },
  { id: "project-trade-detail", path: "/projects/[id]/trades/[wpId]", labelKey: "record", parent: "project-work-packages", status: "ready", moduleCode: "reporting" },
  { id: "project-zones", path: "/projects/[id]/zones", labelKey: "zones", parent: "project-detail", status: "ready" },
  { id: "project-members", path: "/projects/[id]/members", labelKey: "members", parent: "project-detail", status: "ready" },

  { id: "system", path: "/system", labelKey: "system", status: "ready", icon: Settings, permission: [PERMISSIONS.USER_VIEW, PERMISSIONS.ROLE_VIEW, PERMISSIONS.AUDIT_VIEW, PERMISSIONS.APPROVAL_POLICY_VIEW, PERMISSIONS.APPROVAL_DECIDE, PERMISSIONS.APPROVAL_VIEW_ALL] },
  { id: "system-users", path: "/system/users", labelKey: "users", parent: "system", status: "ready", permission: PERMISSIONS.USER_VIEW },
  { id: "system-roles", path: "/system/roles", labelKey: "roles", parent: "system", status: "ready", permission: PERMISSIONS.ROLE_VIEW },
  { id: "system-approvals", path: "/system/approvals", labelKey: "approvals", parent: "system", status: "ready" },
  { id: "system-notifications", path: "/system/notifications", labelKey: "notifications", parent: "system", status: "ready" },
  { id: "system-audit", path: "/system/audit", labelKey: "audit", parent: "system", status: "ready", permission: PERMISSIONS.AUDIT_VIEW },
  { id: "system-company", path: "/system/company", labelKey: "company", parent: "system", status: "ready", permission: [PERMISSIONS.CORE_COMPANY_VIEW, PERMISSIONS.ROLE_VIEW] },
  { id: "system-master-data", path: "/system/master-data", labelKey: "masterData", parent: "system", status: "ready" },
  { id: "master-data-parties", path: "/master-data/parties", labelKey: "parties", parent: "system", status: "ready" },
  { id: "master-data-materials", path: "/master-data/materials", labelKey: "materials", parent: "system", status: "ready" },
  { id: "master-data-units", path: "/units", labelKey: "units", parent: "system", status: "ready" },
  { id: "master-data-cost-codes", path: "/cost-codes", labelKey: "costCodes", parent: "system", status: "ready" },
  { id: "system-build-status", path: "/system/build-status", labelKey: "buildStatus", parent: "system", status: "ready", permission: [PERMISSIONS.ROLE_VIEW, PERMISSIONS.USER_VIEW] },
  { id: "system-automation", path: "/system/automation", labelKey: "automation", parent: "system", status: "development", designStatus: "deferred", backendDependency: "Automation rules endpoints" },
  { id: "estimating", path: "/estimating", labelKey: "estimating", parent: "projects", status: "development", designStatus: "deferred", backendDependency: "Estimating endpoints" },
  { id: "tenders", path: "/tenders", labelKey: "tenders", parent: "projects", status: "development", designStatus: "deferred", backendDependency: "Tendering endpoints" },
  { id: "subcontracts", path: "/site/subcontractors", labelKey: "subcontractors", parent: "site", status: "development", designStatus: "deferred", backendDependency: "Subcontract endpoints" },
  { id: "site-weekly", path: "/site/weekly-plan", labelKey: "weeklyPlan", parent: "site", status: "development", designStatus: "deferred", backendDependency: "Weekly plan endpoints" },
  { id: "quality-hub", path: "/quality", labelKey: "quality", status: "development", designStatus: "deferred", backendDependency: "Quality inspection endpoints" },
  { id: "safety-hub", path: "/quality/safety", labelKey: "safety", parent: "quality-hub", status: "development", designStatus: "deferred", backendDependency: "Safety incident endpoints" },
  { id: "warranty-hub", path: "/quality/warranty", labelKey: "warranty", parent: "quality-hub", status: "development", designStatus: "deferred", backendDependency: "Warranty endpoints" },
  { id: "claims", path: "/money/claims", labelKey: "claims", parent: "money", status: "development", designStatus: "deferred", backendDependency: "Claims endpoints" },
  { id: "cycles", path: "/reporting/cycles", labelKey: "cycles", parent: "reporting", status: "development", designStatus: "deferred", backendDependency: "Cycle endpoints" },
  { id: "review", path: "/reporting/review", labelKey: "review", parent: "reporting", status: "development", designStatus: "deferred", backendDependency: "Review endpoints" },
  { id: "reports", path: "/reporting/reports", labelKey: "reports", parent: "reporting", status: "development", designStatus: "deferred", backendDependency: "Report builder endpoints" },
  { id: "portal-client", path: "/portal/client", labelKey: "portalClient", status: "development", designStatus: "deferred", backendDependency: "Client portal endpoints" },
  { id: "portal-supplier", path: "/portal/supplier", labelKey: "portalSupplier", status: "development", designStatus: "deferred", backendDependency: "Supplier portal endpoints" },
];

export const isActive = (pathname: string, href: string) =>
  href === "/dashboard" ? pathname === "/dashboard" : pathname === href || pathname.startsWith(`${href}/`);

function patternMatchesPath(pattern: string, pathname: string): boolean {
  const pParts = pattern.split("/").filter(Boolean);
  const aParts = pathname.split("/").filter(Boolean);
  if (pParts.length !== aParts.length) {
    return false;
  }
  return pParts.every((part, idx) => part.startsWith("[") || part === aParts[idx]);
}

export function matchRouteNode(pathname: string): RouteNode | undefined {
  const exact = routeRegistry.find((node) => node.path === pathname);
  if (exact) {
    return exact;
  }
  return routeRegistry
    .filter((node) => node.path.includes("["))
    .find((node) => patternMatchesPath(node.path, pathname));
}

export function findRouteNodeById(id: string): RouteNode | undefined {
  return routeRegistry.find((node) => node.id === id);
}

export function getBreadcrumbsChain(node: RouteNode): RouteNode[] {
  const chain: RouteNode[] = [];
  const seen = new Set<string>();
  let current: RouteNode | undefined = node;
  while (current && !seen.has(current.id)) {
    seen.add(current.id);
    chain.unshift(current);
    current = current.parent ? findRouteNodeById(current.parent) : undefined;
  }
  return chain;
}

export function getChildRoutes(parentId: string): RouteNode[] {
  return routeRegistry.filter((node) => node.parent === parentId);
}
