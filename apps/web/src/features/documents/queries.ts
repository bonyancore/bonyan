import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useAuth } from "@/features/auth/auth-provider";
import {
  addDocumentRevision,
  getDocument,
  listDocuments,
  recordDocumentDecision,
  registerDocument,
  voidDocument,
  type DocumentDetail,
} from "./api";
import { documentKeys } from "./keys";

export function useDocuments(projectId: string | undefined, status?: string) {
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return useQuery({
    queryKey: documentKeys.list(tenantId, projectId ?? "", status),
    queryFn: ({ signal }) => listDocuments(projectId!, status, signal),
    enabled: Boolean(tenantId && projectId),
  });
}

export function useDocument(id: string | undefined) {
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return useQuery({
    queryKey: documentKeys.detail(tenantId, id ?? ""),
    queryFn: ({ signal }) => getDocument(id!, signal),
    enabled: Boolean(tenantId && id),
  });
}

function useApplyDocumentUpdate(projectId: string | undefined) {
  const qc = useQueryClient();
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  return (updated: DocumentDetail) => {
    qc.setQueryData(documentKeys.detail(tenantId, updated.id), updated);
    qc.invalidateQueries({ queryKey: documentKeys.detail(tenantId, updated.id) });
    qc.invalidateQueries({ queryKey: documentKeys.all(tenantId) });
    void projectId;
  };
}

export function useRegisterDocument(projectId: string | undefined) {
  const apply = useApplyDocumentUpdate(projectId);
  return useMutation({
    mutationFn: registerDocument,
    onSuccess: apply,
  });
}

export function useAddDocumentRevision(projectId: string | undefined) {
  const apply = useApplyDocumentUpdate(projectId);
  return useMutation({
    mutationFn: ({
      id,
      body,
    }: {
      id: string;
      body: Parameters<typeof addDocumentRevision>[1];
    }) => addDocumentRevision(id, body),
    onSuccess: apply,
  });
}

export function useRecordDocumentDecision(projectId: string | undefined) {
  const apply = useApplyDocumentUpdate(projectId);
  return useMutation({
    mutationFn: ({
      id,
      revisionId,
      body,
    }: {
      id: string;
      revisionId: string;
      body: Parameters<typeof recordDocumentDecision>[2];
    }) => recordDocumentDecision(id, revisionId, body),
    onSuccess: apply,
  });
}

export function useVoidDocument(projectId: string | undefined) {
  const apply = useApplyDocumentUpdate(projectId);
  return useMutation({
    mutationFn: (id: string) => voidDocument(id),
    onSuccess: apply,
  });
}
