import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';

import { NetworkError } from '@/core/api/client';
import { useAuthStore } from '@/core/auth/session-store';
import { generateClientUuid, useOfflineOutboxStore } from '@/core/offline/outbox';
import { queryKeys } from '@/core/query/keys';
import { linkFileToEntity } from '@/features/files/api';
import type { PhotoAttachment } from '@/features/files/upload-manager';

import {
  createProgressEntry,
  listProgressEntries,
  type CreateProgressEntryInput,
  type ProgressEntryDto,
} from './api';

export function useProgressEntriesQuery(projectId: string | null | undefined, enabled = true) {
  const status = useAuthStore((s) => s.status);
  const user = useAuthStore((s) => s.user);

  return useQuery({
    queryKey: queryKeys.progress.list(user?.tenantId, user?.id, projectId),
    queryFn: ({ signal }) => listProgressEntries(projectId!, signal),
    enabled: enabled && status === 'authenticated' && Boolean(user?.tenantId && projectId),
    staleTime: 30_000,
  });
}

export function useCreateProgressEntryMutation() {
  const queryClient = useQueryClient();
  const user = useAuthStore((s) => s.user);
  const enqueue = useOfflineOutboxStore((s) => s.enqueue);

  return useMutation({
    mutationFn: async (params: {
      projectId: string;
      input: CreateProgressEntryInput;
      photos?: readonly PhotoAttachment[];
      title: string;
    }): Promise<
      { mode: 'online'; entry: ProgressEntryDto } | { mode: 'queued'; localId: string }
    > => {
      const idempotencyKey = generateClientUuid();
      try {
        const entry = await createProgressEntry(params.input, idempotencyKey);
        const readyPhotos = (params.photos ?? []).filter(
          (p) => p.fileId && (p.status === 'available' || p.status === 'linked') && !p.linked,
        );
        for (const photo of readyPhotos) {
          if (photo.fileId) {
            await linkFileToEntity(photo.fileId, {
              entityType: 'progress_entry',
              entityId: entry.id,
              linkRole: 'progress_photo',
              caption: null,
            });
          }
        }
        return { mode: 'online', entry };
      } catch (err) {
        if (err instanceof NetworkError && user?.tenantId && user?.id) {
          const queued = enqueue({
            tenantId: user.tenantId,
            userId: user.id,
            projectId: params.projectId,
            entityType: 'progress_entry',
            title: params.title,
            endpointPath: '/api/v1/planning/progress-entries',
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
        queryKey: queryKeys.progress.list(user?.tenantId, user?.id, variables.projectId),
      });
      void queryClient.invalidateQueries({
        queryKey: queryKeys.reporting.all(user?.tenantId, user?.id),
      });
    },
  });
}
