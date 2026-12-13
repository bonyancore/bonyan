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

  purchaseRequests: {
    all: (tenantId?: string | null, userId?: string | null) =>
      [...scope(tenantId, userId), 'purchase-requests'] as const,
    detail: (tenantId?: string | null, userId?: string | null, id?: string | null) =>
      [...scope(tenantId, userId), 'purchase-requests', 'detail', id ?? 'none'] as const,
  },

  notifications: {
    all: (tenantId?: string | null, userId?: string | null) =>
      [...scope(tenantId, userId), 'notifications'] as const,
    inbox: (
      tenantId?: string | null,
      userId?: string | null,
      filters: { unreadOnly?: boolean; includeArchived?: boolean } = {},
    ) => [...scope(tenantId, userId), 'notifications', 'inbox', filters] as const,
    unreadCount: (tenantId?: string | null, userId?: string | null) =>
      [...scope(tenantId, userId), 'notifications', 'unread-count'] as const,
    preferences: (tenantId?: string | null, userId?: string | null) =>
      [...scope(tenantId, userId), 'notifications', 'preferences'] as const,
  },

  approvals: {
    all: (tenantId?: string | null, userId?: string | null) =>
      [...scope(tenantId, userId), 'approvals'] as const,
    instance: (tenantId?: string | null, userId?: string | null, id?: string | null) =>
      [...scope(tenantId, userId), 'approvals', 'instance', id ?? 'none'] as const,
  },
} as const;
