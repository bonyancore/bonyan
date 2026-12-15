import { openapiRequest } from "@/lib/api/openapi";

export interface SupplierContact {
  id: string;
  fullName: string;
  jobTitle: string | null;
  contactType: string;
  email: string | null;
  phone: string | null;
  language: string;
  isPrimary: boolean;
  isActive: boolean;
}

export interface SupplierSummary {
  partyId: string;
  partyNo: string;
  nameAr: string | null;
  nameEn: string | null;
  partyStatus: string;
  status: string;
}

export interface SupplierProfile extends SupplierSummary {
  partyKind: string;
  statusReason: string | null;
  paymentTermsCode: string | null;
  creditDays: number | null;
  creditLimitAmount: number | null;
  deliversToSites: boolean;
  leadTimeDaysTypical: number | null;
  taxRegistrationCheckedOn: string | null;
  blockedAt: string | null;
  blockedBy: string | null;
  notes: string | null;
  contacts: SupplierContact[];
}

export async function listSuppliers(
  status?: string,
  q?: string,
  signal?: AbortSignal,
): Promise<SupplierSummary[]> {
  const res = await openapiRequest("/api/v1/procurement/suppliers", "get", {
    query: { status, q },
    signal,
  });
  return (res.data as unknown as SupplierSummary[]) ?? [];
}

export async function getSupplierProfile(
  partyId: string,
  signal?: AbortSignal,
): Promise<SupplierProfile> {
  const res = await openapiRequest("/api/v1/procurement/suppliers/{partyId}/profile", "get", {
    pathParams: { partyId },
    signal,
  });
  return res.data as unknown as SupplierProfile;
}

export async function changeSupplierStatus(
  partyId: string,
  status: string,
  reason?: string,
): Promise<SupplierProfile> {
  const res = await openapiRequest("/api/v1/procurement/suppliers/{partyId}/status", "post", {
    pathParams: { partyId },
    body: { status, reason },
  });
  return res.data as unknown as SupplierProfile;
}
