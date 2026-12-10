import type { components } from "@contracts/openapi/v1";

export type LoginRequest = components["schemas"]["LoginRequest"];

export interface CurrentUser {
  id: string;
  tenantId: string | null;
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
  roles: string[];
  permissions: string[];
}

export interface AuthTokenResponse {
  accessToken: string;
  expiresIn?: number;
  tokenType?: string;
  user?: CurrentUser | null;
}

export interface ProjectScopeDto {
  roleCodes: string[];
  limits?: Record<string, number> | null;
  canSeeCosts: boolean;
  endedOn?: string | null;
}

export interface MePermissionsResponse {
  userId: string;
  tenantId: string;
  projectId: string | null;
  roles: string[];
  permissions: string[];
  hasProjectViewAll: boolean;
  visibleProjectIds: string[];
  projectScope: ProjectScopeDto | null;
}
