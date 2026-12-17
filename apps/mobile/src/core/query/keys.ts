export interface ProjectListFilters {
  status?: string;
  projectType?: string;
  q?: string;
}

export interface WorkPackageListFilters {
  status?: string;
  tradeId?: string;
}

export interface CostCodeListFilters {
  parentId?: string;
  isActive?: boolean;
}

export interface UnitListFilters {
  dimension?: string;
  isActive?: boolean;
}

const ANON_TENANT = '__anonymous_tenant__';
const ANON_USER = '__anonymous_user__';

function scope(tenantId?: string | null, userId?: string | null) {
  return [tenantId ?? ANON_TENANT, userId ?? ANON_USER] as const;
}

/**
 * Tenant- and user-scoped TanStack Query keys.
 * Every authenticated query key includes `tenantId` (and `userId` where project visibility
 * or role permissions apply) so one company's or account's cache can never leak into another.
 */
export const queryKeys = {
  tenantScope: (tenantId?: string | null) => ['tenant', tenantId ?? ANON_TENANT] as const,

  auth: {
    me: (tenantId?: string | null, userId?: string | null) =>
      [...scope(tenantId, userId), 'auth', 'me'] as const,
    permissions: (tenantId?: string | null, userId?: string | null, projectId?: string | null) =>
      [...scope(tenantId, userId), 'auth', 'permissions', projectId ?? 'global'] as const,
    entitlements: (tenantId?: string | null) =>
      ['tenant', tenantId ?? ANON_TENANT, 'entitlements'] as const,
  },

  projects: {
    all: (tenantId?: string | null, userId?: string | null) =>
      [...scope(tenantId, userId), 'projects'] as const,
    list: (tenantId?: string | null, userId?: string | null, filters: ProjectListFilters = {}) =>
      [...scope(tenantId, userId), 'projects', 'list', filters] as const,
    detail: (tenantId?: string | null, userId?: string | null, projectId?: string | null) =>
      [...scope(tenantId, userId), 'projects', 'detail', projectId ?? 'none'] as const,
    zones: (tenantId?: string | null, userId?: string | null, projectId?: string | null) =>
      [...scope(tenantId, userId), 'projects', 'zones', projectId ?? 'none'] as const,
  },

  workPackages: {
    all: (tenantId?: string | null, userId?: string | null, projectId?: string | null) =>
      [...scope(tenantId, userId), 'work-packages', projectId ?? 'none'] as const,
    list: (
      tenantId?: string | null,
      userId?: string | null,
      projectId?: string | null,
      filters: WorkPackageListFilters = {},
    ) => [...scope(tenantId, userId), 'work-packages', projectId ?? 'none', 'list', filters] as const,
  },

  units: {
    all: (tenantId?: string | null) => ['tenant', tenantId ?? ANON_TENANT, 'units'] as const,
    list: (tenantId?: string | null, filters: UnitListFilters = {}) =>
      ['tenant', tenantId ?? ANON_TENANT, 'units', 'list', filters] as const,
  },

  costCodes: {
    all: (tenantId?: string | null) => ['tenant', tenantId ?? ANON_TENANT, 'cost-codes'] as const,
    tree: (tenantId?: string | null) =>
      ['tenant', tenantId ?? ANON_TENANT, 'cost-codes', 'tree'] as const,
    list: (tenantId?: string | null, filters: CostCodeListFilters = {}) =>
      ['tenant', tenantId ?? ANON_TENANT, 'cost-codes', 'list', filters] as const,
  },

  files: {
    detail: (tenantId?: string | null, fileId?: string | null) =>
      ['tenant', tenantId ?? ANON_TENANT, 'files', 'detail', fileId ?? 'none'] as const,
    links: (tenantId?: string | null, fileId?: string | null) =>
      ['tenant', tenantId ?? ANON_TENANT, 'files', 'links', fileId ?? 'none'] as const,
  },

  reporting: {
    all: (tenantId?: string | null, userId?: string | null) =>
      [...scope(tenantId, userId), 'reporting'] as const,
    dashboard: (tenantId?: string | null, userId?: string | null, projectId?: string | null) =>
      [...scope(tenantId, userId), 'reporting', 'dashboard', projectId ?? 'none'] as const,
    kpiTrends: (tenantId?: string | null, userId?: string | null, projectId?: string | null) =>
      [...scope(tenantId, userId), 'reporting', 'kpi-trends', projectId ?? 'none'] as const,
    tradeScorecard: (tenantId?: string | null, userId?: string | null, projectId?: string | null) =>
      [...scope(tenantId, userId), 'reporting', 'trade-scorecard', projectId ?? 'none'] as const,
    tradeRow: (
      tenantId?: string | null,
      userId?: string | null,
      projectId?: string | null,
      workPackageId?: string | null,
    ) =>
      [
        ...scope(tenantId, userId),
        'reporting',
        'trade-scorecard',
        projectId ?? 'none',
        workPackageId ?? 'none',
      ] as const,
    exceptions: (tenantId?: string | null, userId?: string | null, projectId?: string | null) =>
      [...scope(tenantId, userId), 'reporting', 'exceptions', projectId ?? 'all'] as const,
    approvalBacklog: (
      tenantId?: string | null,
      userId?: string | null,
      projectId?: string | null,
    ) =>
      [...scope(tenantId, userId), 'reporting', 'approval-backlog', projectId ?? 'all'] as const,
  },

  siteRequests: {
    all: (tenantId?: string | null, userId?: string | null) =>
      [...scope(tenantId, userId), 'site-requests'] as const,
    list: (tenantId?: string | null, userId?: string | null, projectId?: string | null) =>
      [...scope(tenantId, userId), 'site-requests', 'list', projectId ?? 'none'] as const,
    detail: (tenantId?: string | null, userId?: string | null, id?: string | null) =>
      [...scope(tenantId, userId), 'site-requests', 'detail', id ?? 'none'] as const,
  },

  schedules: {
    byProject: (tenantId?: string | null, userId?: string | null, projectId?: string | null) =>
      [...scope(tenantId, userId), 'schedules', projectId ?? 'none'] as const,
    stages: (
      tenantId?: string | null,
      userId?: string | null,
      projectId?: string | null,
      workPackageId?: string | null,
    ) =>
      [
        ...scope(tenantId, userId),
        'work-package-stages',
        projectId ?? 'none',
        workPackageId ?? 'none',
      ] as const,
  },

  purchaseRequests: {
    all: (tenantId?: string | null, userId?: string | null) =>
      [...scope(tenantId, userId), 'purchase-requests'] as const,
    detail: (tenantId?: string | null, userId?: string | null, id?: string | null) =>
      [...scope(tenantId, userId), 'purchase-requests', 'detail', id ?? 'none'] as const,
  },

  rfqs: {
    list: (tenantId?: string | null, userId?: string | null, projectId?: string | null) =>
      [...scope(tenantId, userId), 'rfqs', 'list', projectId ?? 'none'] as const,
    comparison: (tenantId?: string | null, userId?: string | null, rfqId?: string | null) =>
      [...scope(tenantId, userId), 'rfqs', 'comparison', rfqId ?? 'none'] as const,
  },

  purchaseOrders: {
    all: (tenantId?: string | null, userId?: string | null) =>
      [...scope(tenantId, userId), 'purchase-orders'] as const,
    list: (tenantId?: string | null, userId?: string | null, projectId?: string | null) =>
      [...scope(tenantId, userId), 'purchase-orders', 'list', projectId ?? 'none'] as const,
    detail: (tenantId?: string | null, userId?: string | null, id?: string | null) =>
      [...scope(tenantId, userId), 'purchase-orders', 'detail', id ?? 'none'] as const,
  },

  deliveries: {
    all: (tenantId?: string | null, userId?: string | null) =>
      [...scope(tenantId, userId), 'deliveries'] as const,
    list: (
      tenantId?: string | null,
      userId?: string | null,
      projectId?: string | null,
      purchaseOrderId?: string | null,
    ) =>
      [
        ...scope(tenantId, userId),
        'deliveries',
        'list',
        projectId ?? 'none',
        purchaseOrderId ?? 'all',
      ] as const,
    detail: (tenantId?: string | null, userId?: string | null, id?: string | null) =>
      [...scope(tenantId, userId), 'deliveries', 'detail', id ?? 'none'] as const,
  },

  siteReports: {
    all: (tenantId?: string | null, userId?: string | null) =>
      [...scope(tenantId, userId), 'site-reports'] as const,
    list: (tenantId?: string | null, userId?: string | null, projectId?: string | null) =>
      [...scope(tenantId, userId), 'site-reports', 'list', projectId ?? 'none'] as const,
    detail: (tenantId?: string | null, userId?: string | null, id?: string | null) =>
      [...scope(tenantId, userId), 'site-reports', 'detail', id ?? 'none'] as const,
  },

  progress: {
    all: (tenantId?: string | null, userId?: string | null) =>
      [...scope(tenantId, userId), 'progress'] as const,
    list: (tenantId?: string | null, userId?: string | null, projectId?: string | null) =>
      [...scope(tenantId, userId), 'progress', 'list', projectId ?? 'none'] as const,
  },

  approvals: {
    all: (tenantId?: string | null, userId?: string | null) =>
      [...scope(tenantId, userId), 'approvals'] as const,
    detail: (tenantId?: string | null, userId?: string | null, id?: string | null) =>
      [...scope(tenantId, userId), 'approvals', 'detail', id ?? 'none'] as const,
  },

  cash: {
    all: (tenantId?: string | null, userId?: string | null) =>
      [...scope(tenantId, userId), 'cash'] as const,
    forecast: (
      tenantId?: string | null,
      userId?: string | null,
      projectId?: string | null,
      weeks = 13,
    ) => [...scope(tenantId, userId), 'cash', 'forecast', projectId ?? 'none', weeks] as const,
    payables: (tenantId?: string | null, userId?: string | null, projectId?: string | null) =>
      [...scope(tenantId, userId), 'cash', 'payables', projectId ?? 'all'] as const,
    receivables: (tenantId?: string | null, userId?: string | null, projectId?: string | null) =>
      [...scope(tenantId, userId), 'cash', 'receivables', projectId ?? 'all'] as const,
    costSummary: (tenantId?: string | null, userId?: string | null, projectId?: string | null) =>
      [...scope(tenantId, userId), 'cost', 'ledger-summary', projectId ?? 'none'] as const,
  },

  notifications: {
    all: (tenantId?: string | null, userId?: string | null) =>
      [...scope(tenantId, userId), 'notifications'] as const,
    inbox: (tenantId?: string | null, userId?: string | null) =>
      [...scope(tenantId, userId), 'notifications', 'inbox'] as const,
    unreadCount: (tenantId?: string | null, userId?: string | null) =>
      [...scope(tenantId, userId), 'notifications', 'unread-count'] as const,
  },
} as const;
