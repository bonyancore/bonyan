import type { components } from "@contracts/openapi/v1";
import { openapiRequest } from "@/lib/api/openapi";

export type InviteUserRequest = components["schemas"]["InviteUserRequest"];

export interface UserListItemDto {
  id: string;
  tenantId: string;
  email: string;
  fullNameAr: string | null;
  fullNameEn: string | null;
  phone: string | null;
  jobTitle: string | null;
  status: string;
  roles: string[];
  lastLoginAt: string | null;
  createdAt: string;
}

export async function listUsers(signal?: AbortSignal): Promise<UserListItemDto[]> {
  const res = await openapiRequest("/api/v1/platform/users", "get", { signal });
  const raw = res.data as unknown as UserListItemDto[] | { items?: UserListItemDto[] } | undefined;
  if (Array.isArray(raw)) return raw;
  return Array.isArray(raw?.items) ? raw.items : [];
}

export async function inviteUser(body: InviteUserRequest): Promise<UserListItemDto> {
  const res = await openapiRequest("/api/v1/platform/users", "post", {
    body,
    idempotent: true,
  });
  return res.data as unknown as UserListItemDto;
}

export async function resendInvitation(id: string): Promise<UserListItemDto> {
  const res = await openapiRequest("/api/v1/platform/users/{id}/resend-invitation", "post", {
    pathParams: { id },
  });
  return res.data as unknown as UserListItemDto;
}