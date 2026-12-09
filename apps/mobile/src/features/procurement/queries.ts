import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';

import type { CreatePurchaseRequest, PurchaseRequestDetails } from '@/core/api/contracts';
import { useAuthStore } from '@/core/auth/session-store';
import { queryKeys } from '@/core/query/keys';
import { linkFileToEntity } from '@/features/files/api';
import type { PhotoAttachment } from '@/features/files/upload-manager';

import {
  createPurchaseRequest,
  fetchPurchaseRequestDetail,
  submitPurchaseRequest,
} from './api';
import { usePrDraftStore } from './draft-store';

export function usePurchaseRequestDetailQuery(id: string | null | undefined, enabled = true) {
  const status = useAuthStore((s) => s.status);
  const user = useAuthStore((s) => s.user);

  return useQuery({
    queryKey: queryKeys.purchaseRequests.detail(user?.tenantId, user?.id, id),
    queryFn: ({ signal }) => fetchPurchaseRequestDetail(id!, signal),
    enabled: enabled && status === 'authenticated' && Boolean(user?.tenantId && user?.id && id),
    staleTime: 30 * 1000,
  });
}

export interface SubmitSiteRequestInput {
  request: CreatePurchaseRequest;
  existingPrId: string | null;
  attachments: readonly PhotoAttachment[];
}

export function useCreateAndSubmitPurchaseRequestMutation() {
  const queryClient = useQueryClient();
  const user = useAuthStore((s) => s.user);
  const saveDraft = usePrDraftStore((s) => s.saveDraft);
  const clearDraft = usePrDraftStore((s) => s.clearDraft);

  return useMutation({
    mutationFn: async (input: SubmitSiteRequestInput): Promise<PurchaseRequestDetails> => {
      let prId = input.existingPrId;

      if (!prId) {
        const draft = await createPurchaseRequest(input.request);
        prId = draft.id;
        // Persist createdPrId so a retry after link/submit failure does not create a duplicate PR
        saveDraft(input.request.projectId, { createdPrId: prId });
      }

      const readyFiles = input.attachments.filter(
        (a) => a.fileId && (a.status === 'available' || a.status === 'linked') && !a.linked,
      );
      for (const file of readyFiles) {
        if (file.fileId) {
          await linkFileToEntity(file.fileId, {
            entityType: 'purchase_request',
            entityId: prId,
            linkRole: 'evidence',
            caption: null,
          });
        }
      }

      const submitted = await submitPurchaseRequest(prId);
      clearDraft(input.request.projectId);
      return submitted;
    },
    onSuccess: (data) => {
      queryClient.setQueryData(
        queryKeys.purchaseRequests.detail(user?.tenantId, user?.id, data.id),
        data,
      );
      void queryClient.invalidateQueries({
        queryKey: queryKeys.purchaseRequests.all(user?.tenantId, user?.id),
      });
    },
  });
}
