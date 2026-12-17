import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';

import { NetworkError } from '@/core/api/client';
import { useAuthStore } from '@/core/auth/session-store';
import { generateClientUuid, useOfflineOutboxStore } from '@/core/offline/outbox';
import { queryKeys } from '@/core/query/keys';
import { linkFileToEntity } from '@/features/files/api';
import type { PhotoAttachment } from '@/features/files/upload-manager';

import {
  createGoodsReceipt,
  listGoodsReceipts,
  type CreateGoodsReceiptRequest,
  type GoodsReceiptDetails,
} from './api';

export function useGoodsReceiptsQuery(
  projectId: string | null | undefined,
  purchaseOrderId?: string | null,
  enabled = true,
) {
  const status = useAuthStore((s) => s.status);
  const user = useAuthStore((s) => s.user);

  return useQuery({
    queryKey: queryKeys.deliveries.list(user?.tenantId, user?.id, projectId, purchaseOrderId),
    queryFn: ({ signal }) => listGoodsReceipts(projectId!, purchaseOrderId, signal),
    enabled: enabled && status === 'authenticated' && Boolean(user?.tenantId && projectId),
    staleTime: 30_000,
  });
}

export function useCreateGoodsReceiptMutation() {
  const queryClient = useQueryClient();
  const user = useAuthStore((s) => s.user);
  const enqueue = useOfflineOutboxStore((s) => s.enqueue);

  return useMutation({
    mutationFn: async (params: {
      input: CreateGoodsReceiptRequest;
      photos?: readonly PhotoAttachment[];
      title: string;
    }): Promise<
      { mode: 'online'; receipt: GoodsReceiptDetails } | { mode: 'queued'; localId: string }
    > => {
      const idempotencyKey = params.input.clientRef || generateClientUuid();
      try {
        const receipt = await createGoodsReceipt(params.input, idempotencyKey);
        const readyPhotos = (params.photos ?? []).filter(
          (p) => p.fileId && (p.status === 'available' || p.status === 'linked') && !p.linked,
        );
        for (const photo of readyPhotos) {
          if (photo.fileId) {
            await linkFileToEntity(photo.fileId, {
              entityType: 'goods_receipt',
              entityId: receipt.id,
              linkRole: 'delivery_photo',
              caption: null,
            });
          }
        }
        return { mode: 'online', receipt };
      } catch (err) {
        if (err instanceof NetworkError && user?.tenantId && user?.id) {
          const queued = enqueue({
            tenantId: user.tenantId,
            userId: user.id,
            projectId: params.input.projectId,
            entityType: 'goods_receipt',
            title: params.title,
            endpointPath: '/api/v1/procurement/goods-receipts',
            httpMethod: 'POST',
            operationType: 'create',
            payload: params.input,
            idempotencyKey,
          });
          return { mode: 'queued', localId: queued.localRecordId };
        }
        throw err;
      }
    },
    onSuccess: (_data, variables) => {
      void queryClient.invalidateQueries({
        queryKey: queryKeys.deliveries.all(user?.tenantId, user?.id),
      });
      void queryClient.invalidateQueries({
        queryKey: queryKeys.purchaseOrders.detail(
          user?.tenantId,
          user?.id,
          variables.input.purchaseOrderId,
        ),
      });
    },
  });
}
