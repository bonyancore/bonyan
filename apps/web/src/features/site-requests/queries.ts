import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useAuth } from "@/features/auth/auth-provider";
import {
  completeSiteRequest,
  cancelSiteRequest,
  confirmSiteRequest,
  createSiteRequest,
  getSiteRequest,
  listSiteRequestQueue,
  listSiteRequests,
  rejectSiteRequest,
  returnSiteRequest,
  submitSiteRequest,
  type ConfirmSiteRequestBody,
  type CreateSiteRequestBody,
  type SiteRequestDecisionBody,
} from "./api";
import { siteRequestKeys } from "./keys";

function useTenantId() {
  const { user } = useAuth();
  return user?.tenantId;
}

export function useSiteRequests(projectId: string | undefined) {
  const tenantId = useTenantId();

  return useQuery({
    queryKey: siteRequestKeys.list(tenantId, projectId ?? ""),
    queryFn: ({ signal }) => listSiteRequests(projectId!, signal),
    enabled: Boolean(tenantId && projectId),
  });
}

/** Only mounted behind `planning.site_request.confirm`. */
export function useSiteRequestQueue(projectId: string | undefined, enabled = true) {
  const tenantId = useTenantId();

  return useQuery({
    queryKey: siteRequestKeys.queue(tenantId, projectId ?? ""),
    queryFn: ({ signal }) => listSiteRequestQueue(projectId!, signal),
    enabled: Boolean(tenantId && projectId && enabled),
  });
}

export function useSiteRequest(id: string | undefined) {
  const tenantId = useTenantId();

  return useQuery({
    queryKey: siteRequestKeys.detail(tenantId, "", id ?? ""),
    queryFn: ({ signal }) => getSiteRequest(id!, signal),
    enabled: Boolean(tenantId && id),
  });
}

function useInvalidateSiteRequests(projectId: string) {
  const qc = useQueryClient();
  const tenantId = useTenantId();

  return () => {
    qc.invalidateQueries({ queryKey: siteRequestKeys.lists(tenantId, projectId) });
    qc.invalidateQueries({ queryKey: siteRequestKeys.details(tenantId, projectId) });
  };
}

export function useCreateSiteRequest(projectId: string) {
  const invalidate = useInvalidateSiteRequests(projectId);

  return useMutation({
    mutationFn: (body: CreateSiteRequestBody) => createSiteRequest(body),
    onSuccess: invalidate,
  });
}

export function useSubmitSiteRequest(projectId: string) {
  const invalidate = useInvalidateSiteRequests(projectId);

  return useMutation({
    mutationFn: ({ id, ifMatch }: { id: string; ifMatch: string }) =>
      submitSiteRequest(id, ifMatch),
    onSuccess: invalidate,
  });
}

export function useConfirmSiteRequest(projectId: string) {
  const invalidate = useInvalidateSiteRequests(projectId);

  return useMutation({
    mutationFn: ({
      id,
      body,
      ifMatch,
    }: {
      id: string;
      body: ConfirmSiteRequestBody;
      ifMatch: string;
    }) => confirmSiteRequest(id, body, ifMatch),
    onSuccess: invalidate,
  });
}

export function useRejectSiteRequest(projectId: string) {
  const invalidate = useInvalidateSiteRequests(projectId);

  return useMutation({
    mutationFn: ({
      id,
      body,
      ifMatch,
    }: {
      id: string;
      body: SiteRequestDecisionBody;
      ifMatch: string;
    }) => rejectSiteRequest(id, body, ifMatch),
    onSuccess: invalidate,
  });
}

export function useReturnSiteRequest(projectId: string) {
  const invalidate = useInvalidateSiteRequests(projectId);

  return useMutation({
    mutationFn: ({
      id,
      body,
      ifMatch,
    }: {
      id: string;
      body: SiteRequestDecisionBody;
      ifMatch: string;
    }) => returnSiteRequest(id, body, ifMatch),
    onSuccess: invalidate,
  });
}

export function useCancelSiteRequest(projectId: string) {
  const invalidate = useInvalidateSiteRequests(projectId);

  return useMutation({
    mutationFn: ({
      id,
      body,
      ifMatch,
    }: {
      id: string;
      body: SiteRequestDecisionBody;
      ifMatch: string;
    }) => cancelSiteRequest(id, body, ifMatch),
    onSuccess: invalidate,
  });
}

export function useCompleteSiteRequest(projectId: string) {
  const invalidate = useInvalidateSiteRequests(projectId);

  return useMutation({
    mutationFn: ({ id, ifMatch }: { id: string; ifMatch: string }) =>
      completeSiteRequest(id, ifMatch),
    onSuccess: invalidate,
  });
}
