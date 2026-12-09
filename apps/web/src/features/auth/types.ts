import type { components } from "@contracts/openapi/v1";

export type LoginRequest = components["schemas"]["LoginRequest"];

export interface CurrentUser {
  id: string;
  email: string;
  name?: string | null;
  nameAr?: string | null;
  tenantId?: string | null;
  tenantName?: string | null;
  roles: string[];
  permissions: string[];
}

export interface AuthTokenResponse {
  accessToken: string;
  expiresIn?: number;
}
