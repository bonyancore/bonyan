import { openapiRequest } from "@/lib/api/openapi";
import type { EntitlementSnapshotDto } from "./types";

export async function fetchMyEntitlements(
  signal?: AbortSignal,
): Promise<EntitlementSnapshotDto> {
  const res = await openapiRequest("/api/v1/platform/entitlements/me", "get", {
    signal,
  });
  return res.data as unknown as EntitlementSnapshotDto;
}
