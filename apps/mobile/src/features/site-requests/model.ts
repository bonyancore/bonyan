export type SiteRequestStatus =
  | 'draft'
  | 'submitted'
  | 'confirmed'
  | 'returned'
  | 'rejected'
  | 'cancelled';

export type SiteRequestType = 'material' | 'equipment' | 'labour';
export type SiteRequestPriority = 'normal' | 'urgent';

export type SiteRequestLineInput = {
  costCodeId: string;
  materialId: string | null;
  itemDescription: string | null;
  quantity: number;
  unitCode: string;
  neededByDate: string;
  /** Optional: requesters without procurement.price.view cannot see or enter prices. */
  estimatedUnitPrice: number | null;
};

export type CreateSiteRequestInput = {
  projectId: string;
  workPackageId: string;
  activityId: string | null;
  zoneId: string | null;
  clientRequestId: string;
  neededByDate: string;
  requestType: SiteRequestType;
  priority: SiteRequestPriority;
  currency: string;
  lines: SiteRequestLineInput[];
  notes: string | null;
};

export type SiteRequestLineDto = {
  id: string;
  lineNo: number;
  costCodeId: string;
  materialId: string | null;
  itemDescription: string | null;
  quantity: number;
  unitCode: string;
  neededByDate: string;
  estimatedUnitPrice?: number | null;
};

export type SiteRequestDto = {
  id: string;
  requestNo: string;
  projectId: string;
  workPackageId: string;
  activityId: string | null;
  zoneId: string | null;
  clientRequestId: string;
  requestedBy: string;
  confirmedBy: string | null;
  neededByDate: string;
  requestType: SiteRequestType;
  priority: SiteRequestPriority;
  currency: string;
  status: SiteRequestStatus;
  decisionNote: string | null;
  notes: string | null;
  lines: SiteRequestLineDto[];
  rowVersion: number;
};

export const SITE_REQUEST_STATUSES: readonly SiteRequestStatus[] = [
  'draft',
  'submitted',
  'confirmed',
  'returned',
  'rejected',
  'cancelled',
];

export function isSiteRequestStatus(value: string): value is SiteRequestStatus {
  return (SITE_REQUEST_STATUSES as readonly string[]).includes(value);
}

export function canSubmit(status: SiteRequestStatus): boolean {
  return status === 'draft' || status === 'returned';
}

export function canCancel(status: SiteRequestStatus): boolean {
  return status === 'draft' || status === 'submitted' || status === 'returned';
}

export function isFrozen(status: SiteRequestStatus): boolean {
  return status === 'confirmed' || status === 'rejected' || status === 'cancelled';
}

export function canEditAsNew(status: SiteRequestStatus): boolean {
  return status === 'returned';
}

export function hasVisiblePrice(line: SiteRequestLineDto): boolean {
  return typeof line.estimatedUnitPrice === 'number' && line.estimatedUnitPrice > 0;
}

export function getSiteRequestStatusSpec(status: SiteRequestStatus): {
  badge: 'draft' | 'inProgress' | 'onTrack' | 'atRisk' | 'blocked' | 'neutral';
  labelKey:
    | 'status.draft'
    | 'status.submitted'
    | 'status.confirmed'
    | 'status.returned'
    | 'status.rejected'
    | 'status.cancelled';
} {
  switch (status) {
    case 'draft':
      return { badge: 'draft', labelKey: 'status.draft' };
    case 'submitted':
      return { badge: 'inProgress', labelKey: 'status.submitted' };
    case 'confirmed':
      return { badge: 'onTrack', labelKey: 'status.confirmed' };
    case 'returned':
      return { badge: 'atRisk', labelKey: 'status.returned' };
    case 'rejected':
      return { badge: 'blocked', labelKey: 'status.rejected' };
    case 'cancelled':
      return { badge: 'neutral', labelKey: 'status.cancelled' };
  }
}
