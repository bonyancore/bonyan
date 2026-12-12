import type { StatusName } from '@/components/ui/StatusBadge';
import type {
  CostCodeSummary,
  UserProfileResponse,
  WorkPackageSummary,
  ZoneSummary,
} from '@/core/api/contracts';
import type { Language } from '@/core/i18n/languages';

export function pickLocalizedName(
  nameAr: string | null | undefined,
  nameEn: string | null | undefined,
  language: Language,
): string {
  if (language === 'ar') {
    return nameAr?.trim() || nameEn?.trim() || '';
  }
  return nameEn?.trim() || nameAr?.trim() || '';
}

export function getUserDisplayName(
  user: Pick<UserProfileResponse, 'fullNameAr' | 'fullNameEn' | 'email'> | null | undefined,
  language: Language,
): string {
  if (!user) return '';
  const localized = pickLocalizedName(user.fullNameAr, user.fullNameEn, language);
  return localized || user.email;
}

export function getProjectTypeLabel(
  projectType: string,
  translate: (key: ProjectTypeLabelKey) => string,
): string {
  const key = projectTypeLabelKeys[projectType.trim().toLowerCase().replace(/[_\s-]/g, '')];
  return key ? translate(key) : projectType;
}

export type ProjectTypeLabelKey =
  | 'project.typeResidential'
  | 'project.typeCommercial'
  | 'project.typeInfrastructure'
  | 'project.typeFitOut'
  | 'project.typeIndustrial'
  | 'project.typeMixed';

const projectTypeLabelKeys: Record<string, ProjectTypeLabelKey> = {
  residential: 'project.typeResidential',
  commercial: 'project.typeCommercial',
  infrastructure: 'project.typeInfrastructure',
  fitout: 'project.typeFitOut',
  industrial: 'project.typeIndustrial',
  mixed: 'project.typeMixed',
};

export function getInitials(name: string): string {
  const trimmed = name.trim();
  if (!trimmed) return '?';
  const parts = trimmed.split(/\s+/).filter(Boolean);
  if (parts.length === 1) {
    return parts[0].slice(0, 2).toUpperCase();
  }
  return `${parts[0][0] ?? ''}${parts[1][0] ?? ''}`.toUpperCase();
}

export function getStatusBadgeSpec(status: string): {
  badge: StatusName;
  labelKey:
    | 'status.draft'
    | 'status.setup'
    | 'status.active'
    | 'status.onHold'
    | 'status.closing'
    | 'status.closed'
    | 'status.cancelled'
    | 'status.completed'
    | 'status.archived'
    | 'status.planned';
} {
  switch (status.toLowerCase()) {
    case 'active':
      return { badge: 'onTrack', labelKey: 'status.active' };
    case 'setup':
      return { badge: 'inProgress', labelKey: 'status.setup' };
    case 'planned':
      return { badge: 'inProgress', labelKey: 'status.planned' };
    case 'on_hold':
    case 'onhold':
      return { badge: 'atRisk', labelKey: 'status.onHold' };
    case 'closing':
      return { badge: 'atRisk', labelKey: 'status.closing' };
    case 'completed':
      return { badge: 'onTrack', labelKey: 'status.completed' };
    case 'closed':
      return { badge: 'neutral', labelKey: 'status.closed' };
    case 'cancelled':
      return { badge: 'blocked', labelKey: 'status.cancelled' };
    case 'archived':
      return { badge: 'neutral', labelKey: 'status.archived' };
    default:
      return { badge: 'draft', labelKey: 'status.draft' };
  }
}

export function getStatusDotColor(
  status: string,
  palette: { action: string; success: string; warning: string; danger: string; foregroundMuted: string },
): string {
  switch (status.toLowerCase()) {
    case 'active':
    case 'completed':
      return palette.success;
    case 'setup':
    case 'planned':
      return palette.action;
    case 'on_hold':
    case 'onhold':
    case 'closing':
      return palette.warning;
    case 'cancelled':
      return palette.danger;
    default:
      return palette.foregroundMuted;
  }
}

export function filterActiveZones(
  zones: readonly ZoneSummary[],
  query: string,
): ZoneSummary[] {
  const active = zones.filter((z) => z.status.toLowerCase() !== 'archived');
  const q = query.trim().toLowerCase();
  if (!q) return active;

  return active.filter((z) => {
    const ar = z.nameAr.toLowerCase();
    const en = (z.nameEn ?? '').toLowerCase();
    const code = z.code.toLowerCase();
    const path = z.path.toLowerCase();
    return ar.includes(q) || en.includes(q) || code.includes(q) || path.includes(q);
  });
}

export function filterWorkPackages(
  packages: readonly WorkPackageSummary[],
  options: {
    query: string;
    zoneId?: string | null;
    onlySelectedZone?: boolean;
  },
): WorkPackageSummary[] {
  const nonArchived = packages.filter((wp) => wp.status.toLowerCase() !== 'archived');
  const zoneFiltered =
    options.onlySelectedZone && options.zoneId
      ? nonArchived.filter((wp) => wp.zoneId === options.zoneId)
      : nonArchived;

  const q = options.query.trim().toLowerCase();
  if (!q) return zoneFiltered;

  return zoneFiltered.filter(
    (wp) =>
      wp.nameAr.toLowerCase().includes(q) ||
      wp.nameEn.toLowerCase().includes(q) ||
      wp.code.toLowerCase().includes(q),
  );
}

export function filterCostCodes(
  codes: readonly CostCodeSummary[],
  query: string,
): CostCodeSummary[] {
  const active = codes.filter((c) => c.isActive);
  const q = query.trim().toLowerCase();
  if (!q) return active;

  return active.filter(
    (c) =>
      c.code.toLowerCase().includes(q) ||
      c.nameAr.toLowerCase().includes(q) ||
      c.nameEn.toLowerCase().includes(q) ||
      (c.category ?? '').toLowerCase().includes(q),
  );
}
