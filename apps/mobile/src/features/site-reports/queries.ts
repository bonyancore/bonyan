import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';

import { NetworkError } from '@/core/api/client';
import { useAuthStore } from '@/core/auth/session-store';
import { generateClientUuid, useOfflineOutboxStore } from '@/core/offline/outbox';
import { queryKeys } from '@/core/query/keys';
import { linkFileToEntity } from '@/features/files/api';
import type { PhotoAttachment } from '@/features/files/upload-manager';

import {
  createEditAndSubmitDailyReport,
  listDailyReports,
  type DailyReportDto,
  type EditDailyReportRequest,
} from './api';

export function useDailyReportsQuery(projectId: string | null | undefined, enabled = true) {
  const status = useAuthStore((s) => s.status);
  const user = useAuthStore((s) => s.user);

  return useQuery({
    queryKey: queryKeys.siteReports.list(user?.tenantId, user?.id, projectId),
    queryFn: ({ signal }) => listDailyReports(projectId!, signal),
    enabled: enabled && status === 'authenticated' && Boolean(user?.tenantId && projectId),
    staleTime: 30_000,
  });
}

export function useCreateDailyReportMutation() {
  const queryClient = useQueryClient();
  const user = useAuthStore((s) => s.user);
  const enqueue = useOfflineOutboxStore((s) => s.enqueue);

  return useMutation({
    mutationFn: async (params: {
      projectId: string;
      reportDate: string;
      details: EditDailyReportRequest;
      photos?: readonly PhotoAttachment[];
      submitNow?: boolean;
      title: string;
    }): Promise<
      { mode: 'online'; report: DailyReportDto } | { mode: 'queued'; localId: string }
    > => {
      const idempotencyKey = generateClientUuid();
      try {
        const report = await createEditAndSubmitDailyReport({
          projectId: params.projectId,
          reportDate: params.reportDate,
          details: params.details,
          submitNow: params.submitNow ?? true,
          idempotencyKey,
          onCreated: async (reportId) => {
            const readyPhotos = (params.photos ?? []).filter(
              (p) => p.fileId && (p.status === 'available' || p.status === 'linked') && !p.linked,
            );
            for (const photo of readyPhotos) {
              if (photo.fileId) {
                await linkFileToEntity(photo.fileId, {
                  entityType: 'daily_report',
                  entityId: reportId,
                  linkRole: 'site_photo',
                  caption: null,
                });
              }
            }
          },
        });
        return { mode: 'online', report };
      } catch (err) {
        if (err instanceof NetworkError && user?.tenantId && user?.id) {
          const queued = enqueue({
            tenantId: user.tenantId,
            userId: user.id,
            projectId: params.projectId,
            entityType: 'daily_report',
            title: params.title,
            endpointPath: '/api/v1/planning/daily-reports',
            httpMethod: 'POST',
            operationType: 'create',
            payload: {
              projectId: params.projectId,
              reportDate: params.reportDate,
            },
            idempotencyKey,
          });
          return { mode: 'queued', localId: queued.localRecordId };
        }
        throw err;
      }
    },
    onSuccess: (_data, variables) => {
      void queryClient.invalidateQueries({
        queryKey: queryKeys.siteReports.list(user?.tenantId, user?.id, variables.projectId),
      });
    },
  });
}
