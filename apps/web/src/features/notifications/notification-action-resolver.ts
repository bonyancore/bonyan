import { encodeNotificationId, getSafeNotificationLink } from "./notification-link";

/**
 * What should happen when the user opens a notification:
 * - `navigate`: go straight to the exact related resource or workflow page.
 * - `details`: open the notification details drawer (with an optional safe related CTA).
 */
export type NotificationActionResolution =
  | {
      type: "navigate";
      href: string;
      actionLabelKey: string;
      destination: NotificationDestination;
    }
  | {
      type: "details";
      relatedHref?: string;
      relatedActionLabelKey?: string;
    };

export type NotificationDestination =
  | "approval_instance"
  | "purchase_order"
  | "purchase_request"
  | "supplier_invoice"
  | "payment_batch"
  | "goods_receipt"
  | "site_request"
  | "budget"
  | "cash_forecast"
  | "role"
  | "project"
  | "guarantee"
  | "user_invitation"
  | "link"
  | "details";

export interface NotificationActionSource {
  templateCode: string;
  category: string;
  entityType?: string | null;
  entityId?: string | null;
  projectId?: string | null;
  moduleCode?: string | null;
  link?: string | null;
}

interface EntityRouteConfig {
  href: (encodedId: string) => string;
  labelKey: string;
  destination: NotificationDestination;
}

const DETAIL_ENTITY_ROUTES: Record<string, EntityRouteConfig> = {
  approval_instance: {
    href: (id) => `/system/approvals/instances/${id}`,
    labelKey: "viewApproval",
    destination: "approval_instance",
  },
  purchase_order: {
    href: (id) => `/procurement/purchase-orders/${id}`,
    labelKey: "viewPurchaseOrder",
    destination: "purchase_order",
  },
  purchase_request: {
    href: (id) => `/procurement/purchase-requests/${id}`,
    labelKey: "viewPurchaseRequest",
    destination: "purchase_request",
  },
  supplier_invoice: {
    href: (id) => `/procurement/supplier-invoices/${id}`,
    labelKey: "viewSupplierInvoice",
    destination: "supplier_invoice",
  },
  payment_batch: {
    href: (id) => `/procurement/payment-batches/${id}`,
    labelKey: "viewPaymentBatch",
    destination: "payment_batch",
  },
  goods_receipt: {
    href: (id) => `/procurement/goods-receipts/${id}`,
    labelKey: "viewGoodsReceipt",
    destination: "goods_receipt",
  },
  site_request: {
    href: (id) => `/site/requests/${id}`,
    labelKey: "viewSiteRequest",
    destination: "site_request",
  },
  budget: {
    href: (id) => `/cost/budgets?budgetId=${id}`,
    labelKey: "viewBudget",
    destination: "budget",
  },
  role: {
    href: (id) => `/system/roles?roleId=${id}`,
    labelKey: "viewRole",
    destination: "role",
  },
  project: {
    href: (id) => `/projects/${id}`,
    labelKey: "viewProject",
    destination: "project",
  },
  guarantee: {
    href: (id) => `/contracts/guarantees/${id}`,
    labelKey: "viewGuarantee",
    destination: "guarantee",
  },
};

/**
 * Entity types that have no dedicated detail screen. They open the details drawer and offer a
 * safe CTA to the closest existing screen instead of guessing a deep-link path.
 */
const ENTITY_RELATED_SCREENS: Record<
  string,
  { relatedHref: string; relatedActionLabelKey: string }
> = {
  party: { relatedHref: "/master-data/parties", relatedActionLabelKey: "viewParty" },
  party_duplicate_candidate: {
    relatedHref: "/master-data/parties",
    relatedActionLabelKey: "viewParty",
  },
  material: { relatedHref: "/master-data/materials", relatedActionLabelKey: "viewMaterial" },
  material_duplicate_candidate: {
    relatedHref: "/master-data/materials",
    relatedActionLabelKey: "viewMaterial",
  },
  fiscal_year: { relatedHref: "/system/company", relatedActionLabelKey: "viewFiscalYears" },
  currency: {
    relatedHref: "/system/master-data?adminTab=exchangeRates",
    relatedActionLabelKey: "viewExchangeRates",
  },
  "platform.task": { relatedHref: "/tasks", relatedActionLabelKey: "viewTask" },
};

const ENTITY_LINK_LABELS: Record<string, string> = {
  approval_instance: "viewApproval",
  purchase_order: "viewPurchaseOrder",
  purchase_request: "viewPurchaseRequest",
  supplier_invoice: "viewSupplierInvoice",
  payment_batch: "viewPaymentBatch",
  goods_receipt: "viewGoodsReceipt",
  site_request: "viewSiteRequest",
  budget: "viewBudget",
  cash_forecast: "viewCashForecast",
  role: "viewRole",
  project: "viewProject",
  guarantee: "viewGuarantee",
  party: "viewParty",
  material: "viewMaterial",
  fiscal_year: "viewFiscalYears",
  currency: "viewExchangeRates",
  "platform.task": "viewTask",
  user_invitation: "openInvitation",
};

const DETAILS_ONLY_TEMPLATES = new Set([
  "platform.tenant_plan_changed",
  "platform.entitlement_changed",
  "digest.daily",
  "file.available",
  "file.quarantined",
]);

const GUARANTEE_TEMPLATES = new Set(["con.guarantee.expiring", "con.guarantee.expired"]);

function normalizeEntityType(entityType: string | null | undefined): string | null {
  const normalized = entityType?.trim().toLowerCase() ?? "";
  return normalized.length > 0 ? normalized : null;
}

function navigate(
  href: string,
  actionLabelKey: string,
  destination: NotificationDestination,
): NotificationActionResolution {
  return { type: "navigate", href, actionLabelKey, destination };
}

function resolveEntityRoute(
  source: NotificationActionSource,
  labelOverride?: string,
): NotificationActionResolution | null {
  const entityType = normalizeEntityType(source.entityType);
  if (!entityType) {
    return null;
  }

  const config = DETAIL_ENTITY_ROUTES[entityType];
  if (config) {
    const encodedId = encodeNotificationId(source.entityId);
    if (!encodedId) {
      return null;
    }
    return navigate(config.href(encodedId), labelOverride ?? config.labelKey, config.destination);
  }

  if (entityType === "cash_forecast") {
    return navigate("/cash/forecast", labelOverride ?? "viewCashForecast", "cash_forecast");
  }

  if (entityType === "user_invitation") {
    return {
      type: "details",
      relatedHref: "/system/users",
      relatedActionLabelKey: labelOverride ?? "openInvitation",
    };
  }

  const related = ENTITY_RELATED_SCREENS[entityType];
  if (related) {
    return {
      type: "details",
      relatedHref: related.relatedHref,
      relatedActionLabelKey: related.relatedActionLabelKey,
    };
  }

  return null;
}

/** Tier 1: template-specific rules that need a more precise action than the entity mapping. */
function resolveByTemplate(source: NotificationActionSource): NotificationActionResolution | null {
  const templateCode = source.templateCode?.trim() ?? "";

  switch (templateCode) {
    case "approval.requested":
      return resolveEntityRoute(source, "reviewApproval");
    case "approval.approved":
    case "approval.rejected":
      return resolveEntityRoute(source, "viewApproval");
    case "platform.user_invited":
      return {
        type: "details",
        relatedHref: "/system/users",
        relatedActionLabelKey: "openInvitation",
      };
    case "PLT.SECURITY.SENSITIVE_GRANT": {
      const route = resolveEntityRoute(source);
      if (route) {
        return route;
      }
      return {
        type: "details",
        relatedHref: "/system/roles",
        relatedActionLabelKey: "viewRoles",
      };
    }
    case "cost.budget_approved":
    case "cost.budget_revised":
      return resolveEntityRoute(source, "viewBudget");
    case "cash.shortfall_detected":
      return navigate("/cash/forecast", "reviewCashForecast", "cash_forecast");
    case "cash.forecast_refreshed":
      return navigate("/cash/forecast", "viewCashForecast", "cash_forecast");
    default:
      if (DETAILS_ONLY_TEMPLATES.has(templateCode)) {
        return { type: "details" };
      }
      if (GUARANTEE_TEMPLATES.has(templateCode)) {
        return null;
      }
      return null;
  }
}

function labelKeyForLink(source: NotificationActionSource): string {
  const templateCode = source.templateCode?.trim() ?? "";
  if (GUARANTEE_TEMPLATES.has(templateCode)) {
    return "viewGuarantee";
  }
  const entityType = normalizeEntityType(source.entityType);
  if (entityType && ENTITY_LINK_LABELS[entityType]) {
    return ENTITY_LINK_LABELS[entityType];
  }
  return "viewRelatedAction";
}

/**
 * Central, pure resolver for notification click behavior. Never grants permissions and never
 * derives entity types or IDs from translated text.
 *
 * Precedence:
 * 1. Template-specific destination rules.
 * 2. Entity-type destination mapping (with a safe encoded ID when the route needs one).
 * 3. Validated internal application link.
 * 4. Details drawer fallback.
 */
export function resolveNotificationAction(
  source: NotificationActionSource | null | undefined,
): NotificationActionResolution {
  if (!source) {
    return { type: "details" };
  }

  const byTemplate = resolveByTemplate(source);
  if (byTemplate) {
    return byTemplate;
  }

  const byEntity = resolveEntityRoute(source);
  if (byEntity) {
    return byEntity;
  }

  const safeLink = getSafeNotificationLink(source.link);
  if (safeLink === "/welcome") {
    return {
      type: "details",
      relatedHref: "/system/users",
      relatedActionLabelKey: "openInvitation",
    };
  }
  if (safeLink === "/settings/subscription") {
    // No subscription settings screen exists in this application; do not navigate to a 404.
    return { type: "details" };
  }
  if (safeLink) {
    return navigate(safeLink, labelKeyForLink(source), "link");
  }

  return { type: "details" };
}

export function notificationActionHref(
  source: NotificationActionSource | null | undefined,
): string | null {
  const resolution = resolveNotificationAction(source);
  return resolution.type === "navigate"
    ? resolution.href
    : (resolution.relatedHref ?? null);
}
