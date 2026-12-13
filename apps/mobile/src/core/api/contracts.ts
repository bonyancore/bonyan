import type { components, paths } from '@contracts/openapi/v1';

export type OpenApiSchemas = components['schemas'];

/**
 * Request DTOs sourced directly from the committed OpenAPI contract (`contracts/openapi/v1.d.ts`).
 */
export type LoginRequest = OpenApiSchemas['LoginRequest'];
export type RefreshTokenRequest = OpenApiSchemas['RefreshTokenRequest'];
export type CreateUploadRequest = OpenApiSchemas['CreateUploadRequest'];
export type CreateFileLinkRequest = OpenApiSchemas['CreateFileLinkRequest'];
export type CreatePurchaseRequest = OpenApiSchemas['CreatePurchaseRequest'];
export type CreatePurchaseRequestLine = OpenApiSchemas['CreatePurchaseRequestLine'];
export type ApprovalDecisionRequest = OpenApiSchemas['ApprovalDecisionRequest'];
export type UpdateNotificationPreferenceRequest = OpenApiSchemas['UpdateNotificationPreferenceRequest'];

export interface NotificationDto {
  id: string;
  templateCode: string;
  category: string;
  title: string;
  body: string;
  link: string | null;
  priority: string;
  isRead: boolean;
  isArchived: boolean;
  createdAt: string;
}

export interface NotificationInboxPage {
  items: NotificationDto[];
  hasMore: boolean;
  nextCursorCreatedAt: string | null;
  nextCursorId: string | null;
}

export interface UnreadCountResponse {
  unreadCount: number;
}

export interface NotificationPreferenceDto {
  category: string;
  channel: string;
  enabled: boolean;
  digestMode: string;
  quietHoursFrom: string | null;
  quietHoursTo: string | null;
}

export interface ApprovalInstanceDto {
  id: string;
  recordType: string;
  recordId: string;
  projectId: string | null;
  amount: number;
  currency: string;
  status: string;
  requestedBy: string;
  policyCode: string;
  policyVersion: number;
  rowVersion: number;
  requestedAt: string;
  approverIds: string[];
  activeStepStatus: string | null;
}

export interface PurchaseRequestLineDetails {
  id: string;
  workPackageId: string | null;
  costCodeId: string | null;
  materialId: string | null;
  itemDescription: string;
  quantity: number;
  unitCode: string;
  neededByDate: string | null;
  estimatedUnitPrice: number | null;
  zoneId: string | null;
}

export interface PurchaseRequestDetails {
  id: string;
  prNumber: string | null;
  projectId: string;
  status: string;
  requestedBy: string | null;
  priority: string | null;
  notes: string | null;
  currency: string | null;
  estimatedAmount: number | null;
  approvalInstanceId: string | null;
  budgetStatus: string | null;
  rejectionReason: string | null;
  rowVersion: number;
  lines: PurchaseRequestLineDetails[];
}

export interface CreateUploadResponse {
  fileId: string;
  uploadSessionId: string;
  uploadUrl: string;
  expiresAt: string;
  requiredHeaders: Record<string, string>;
}

export interface FileMetadataDto {
  id: string;
  originalName: string;
  contentType: string;
  sizeBytes: number;
  sha256: string | null;
  status: string;
  scanStatus: string;
  category: string | null;
  visibility: string;
  projectId: string | null;
  legalHold: boolean;
  rowVersion: number;
  createdAt: string;
}

export interface CompleteUploadResponse {
  fileId: string;
  status: string;
  scanStatus: string;
}

export interface FileDownloadResponse {
  url: string;
  expiresAt: string;
  fileName: string;
}

export interface FileLinkDto {
  id: string;
  fileId: string;
  entityType: string;
  entityId: string;
  linkRole: string | null;
  caption: string | null;
  createdAt: string;
}

/**
 * Response DTO shapes matching backend `Platform.Contracts.Identity` and `Core.Contracts.Dtos`.
 * Note: the committed `contracts/openapi/v1.d.ts` (generated at 4d7721a) emits `content?: never` on
 * Minimal API `IResult` endpoints and precedes the Dec 6-7 `ListProjects`, `ListWorkPackages`,
 * `GetMyPermissions`, and `GetMyEntitlements` backend additions. Keep these aligned with the
 * backend C# records until `contracts/openapi/v1.d.ts` is regenerated on .NET 10.
 */
export interface UserProfileResponse {
  id: string;
  tenantId: string;
  email: string;
  fullNameAr: string | null;
  fullNameEn: string | null;
  phone: string | null;
  jobTitle: string | null;
  status: string;
  locale: string;
  numerals: string;
  calendarPref: string;
  timeZone: string | null;
  mfaEnabled: boolean;
  lastLoginAt: string | null;
  roles?: string[] | null;
  permissions?: string[] | null;
}

export interface AuthTokenResponse {
  accessToken: string;
  refreshToken: string;
  expiresIn: number;
  tokenType: string;
  user?: UserProfileResponse | null;
}

export interface ProjectMemberLimitDto {
  maxAmount: number;
  currency: string;
}

export interface ProjectMemberEffectiveScope {
  projectId: string;
  roleCodes: string[];
  limits: Record<string, ProjectMemberLimitDto>;
  canSeeCosts: boolean | null;
  endedOn: string | null;
}

export interface MePermissionsResponse {
  userId: string;
  tenantId: string;
  projectId: string | null;
  roles: string[];
  permissions: string[];
  hasProjectViewAll: boolean;
  visibleProjectIds: string[];
  projectScope: ProjectMemberEffectiveScope | null;
}

export interface ModuleEntitlementDto {
  moduleCode: string;
  sectionCode: string;
  kind: string | number;
  storedStatus: string | number | null;
  effectiveStatus: string | number;
  source: string | number | null;
  planCode: string | null;
  startsOn: string | null;
  endsOn: string | null;
  features: string[];
  limits: Record<string, number>;
}

export interface EntitlementSnapshotDto {
  tenantId: string;
  planCode: string;
  version: number;
  evaluatedOn: string;
  modules: ModuleEntitlementDto[];
}

export interface ProjectSummary {
  id: string;
  code: string;
  nameAr: string;
  nameEn: string | null;
  status: string;
  projectType: string;
  contractCurrency: string;
  clientPartyId: string | null;
  plannedStartDate: string | null;
  plannedEndDate: string | null;
  originType: string;
  rowVersion: number;
}

export interface ProjectDetail {
  id: string;
  code: string;
  nameAr: string;
  nameEn: string | null;
  status: string;
  projectType: string;
  contractCurrency: string;
  clientPartyId: string | null;
  consultantPartyId: string | null;
  contractType: string | null;
  contractValueAmount: number | null;
  contractValueIncludesVat: boolean;
  address: string | null;
  city: string | null;
  governorate: string | null;
  plannedStartDate: string | null;
  plannedEndDate: string | null;
  actualStartDate: string | null;
  actualEndDate: string | null;
  grossFloorAreaM2: number | null;
  siteTimezone: string;
  countryCode: string;
  originType: string;
  currentSetupStep: string;
  tradeTemplateId: string | null;
  siteRolesSeeCosts: boolean;
  rowVersion: number;
}

export interface ProjectPage {
  items: ProjectSummary[];
  nextCursor: string | null;
}

export interface ZoneSummary {
  id: string;
  projectId: string;
  parentId: string | null;
  code: string;
  nameAr: string;
  nameEn: string | null;
  zoneType: string;
  status: string;
  path: string;
  depth: number;
  sortOrder: number;
  levelNo: number | null;
  grossAreaM2: number | null;
  rowVersion: number;
}

export interface WorkPackageSummary {
  id: string;
  projectId: string;
  tradeId: string;
  zoneId: string | null;
  parentId: string | null;
  code: string;
  nameAr: string;
  nameEn: string;
  status: string;
  progressMethod: string;
  isTimeRelated: boolean;
  rowVersion: number;
}

export interface WorkPackagePage {
  items: WorkPackageSummary[];
  nextCursor: string | null;
}

export interface UnitSummary {
  id: string;
  code: string;
  nameAr: string;
  nameEn: string;
  symbolAr: string | null;
  symbolEn: string | null;
  dimension: string;
  baseUnitCode: string | null;
  toBaseFactor: number | null;
  quantityDecimals: number;
  isSystem: boolean;
  isActive: boolean;
  sortOrder: number;
  rowVersion: number;
}

export interface CostCodeSummary {
  id: string;
  code: string;
  parentId: string | null;
  level: number;
  path: string;
  nameAr: string;
  nameEn: string;
  tradeId: string | null;
  category: string | null;
  isPostable: boolean;
  defaultUnitCode: string | null;
  isActive: boolean;
  sortOrder: number;
  rowVersion: number;
}

type JsonSuccess<T> = {
  responses: {
    200: {
      content: {
        'application/json': T;
      };
    };
  };
};

/**
 * Operations merged in backend after OpenAPI snapshot `4d7721a` (`contracts/openapi/v1.d.ts`).
 * Remove entries here once `contracts/openapi/v1.d.ts` is regenerated from `Construction.Api`.
 */
export interface PendingBackendPaths {
  '/api/v1/platform/me/permissions': {
    get: {
      parameters: {
        query?: {
          projectId?: string;
        };
      };
    } & JsonSuccess<MePermissionsResponse>;
  };
  '/api/v1/platform/entitlements/me': {
    get: JsonSuccess<EntitlementSnapshotDto>;
  };
}

/**
 * Merges committed OpenAPI `paths` with backend operations added after `4d7721a`.
 */
export type ApiPaths = Omit<
  paths,
  '/api/v1/core/projects' | '/api/v1/core/work-packages'
> &
  PendingBackendPaths & {
    '/api/v1/core/projects': Omit<paths['/api/v1/core/projects'], 'get'> & {
      get: {
        parameters: {
          query?: {
            status?: string;
            projectType?: string;
            clientPartyId?: string;
            q?: string;
            cursor?: string;
            limit?: number;
          };
        };
      } & JsonSuccess<ProjectPage>;
    };
    '/api/v1/core/work-packages': Omit<paths['/api/v1/core/work-packages'], 'get'> & {
      get: {
        parameters: {
          query?: {
            projectId?: string;
            status?: string;
            tradeId?: string;
            cursor?: string;
            limit?: number;
          };
        };
      } & JsonSuccess<WorkPackagePage>;
    };
  };
