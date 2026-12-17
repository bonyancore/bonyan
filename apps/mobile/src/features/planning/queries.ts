import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';

import { NetworkError } from '@/core/api/client';
import { useAuthStore } from '@/core/auth/session-store';
import { generateClientUuid, useOfflineOutboxStore } from '@/core/offline/outbox';
import { queryKeys } from '@/core/query/keys';
import { linkFileToEntity } from '@/features/files/api';
import type { PhotoAttachment } from '@/features/files/upload-manager';

import {
  createAndSubmitSiteRequest,
  fetchProjectSchedule,
  fetchWorkPackageStages,
  listSiteRequests,
  type CreateSiteRequestInput,
  type SiteRequestDto,
} from './api';

export function useProjectScheduleQuery(projectId: string | null | undefined, enabled = true) {
  const status = useAuthStore((s) => s.status);
  const user = useAuthStore((s) => s.user);

  return useQuery({
    queryKey: queryKeys.schedules.byProject(user?.tenantId, user?.id, projectId),
    queryFn: ({ signal }) => fetchProjectSchedule(projectId!, signal),
    enabled: enabled && status === 'authenticated' && Boolean(user?.tenantId && projectId),
    staleTime: 60_000,
  });
}

export function useWorkPackageStagesQuery(
  projectId: string | null | undefined,
  workPackageId: string | null | undefined,
  enabled = true,
) {
  const status = useAuthStore((s) => s.status);
  const user = useAuthStore((s) => s.user);

  return useQuery({
    queryKey: queryKeys.schedules.stages(user?.tenantId, user?.id, projectId, workPackageId),
    queryFn: ({ signal }) => fetchWorkPackageStages(projectId!, workPackageId!, signal),
    enabled:
      enabled &&
      status === 'authenticated' &&
      Boolean(user?.tenantId && projectId && workPackageId),
    staleTime: 60_000,
  });
}

export function useSiteRequestsQuery(projectId: string | null | undefined, enabled = true) {
  const status = useAuthStore((s) => s.status);
  const user = useAuthStore((s) => s.user);

  return useQuery({
    queryKey: queryKeys.siteRequests.list(user?.tenantId, user?.id, projectId),
    queryFn: ({ signal }) => listSiteRequests(projectId!, signal),
    enabled: enabled && status === 'authenticated' && Boolean(user?.tenantId && projectId),
    staleTime: 30_000,
  });
}

export function useCreateSiteRequestMutation() {
  const queryClient = useQueryClient();
  const user = useAuthStore((s) => s.user);
  const enqueue = useOfflineOutboxStore((s) => s.enqueue);

  return useMutation({
    mutationFn: async (params: {
      input: CreateSiteRequestInput;
      attachments?: PhotoAttachment[];
      title: string;
    }): Promise<{ mode: 'online'; record: SiteRequestDto } | { mode: 'queued'; localId: string }> => {
      const idempotencyKey = params.input.clientRequestId || generateClientUuid();
      try {
        const record = await createAndSubmitSiteRequest(params.input, idempotencyKey);
        const readyPhotos = (params.attachments ?? []).filter(
          (a) => a.fileId && (a.status === 'available' || a.status === 'linked') && !a.linked,
        );
        for (const photo of readyPhotos) {
          await linkFileToEntity(photo.fileId!, {
            entityType: 'site_request',
            entityId: record.id,
            linkRole: 'evidence',
            caption: null,
          });
        }
        return { mode: 'online', record };
      } catch (err) {
        if (err instanceof NetworkError && user?.tenantId && user?.id) {
          const queued = enqueue({
            tenantId: user.tenantId,
            userId: user.id,
            projectId: params.input.projectId,
            entityType: 'site_request',
            title: params.title,
            endpointPath: '/api/v1/planning/site-requests',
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
    onSuccess: (_res, variables) => {
      void queryClient.invalidateQueries({
        queryKey: queryKeys.siteRequests.list(user?.tenantId, user?.id, variables.input.projectId),
      });
    },
  });
}
