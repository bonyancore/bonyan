import { ApiError } from '@/core/api/client';
import { linkFileToEntity } from '@/features/files/api';
import type { PhotoAttachment } from '@/features/files/upload-manager';

export const SITE_REQUEST_ENTITY_TYPE = 'site_request';

const ACTIVE_STATUSES: ReadonlySet<PhotoAttachment['status']> = new Set([
  'preparing',
  'uploading',
  'completing',
  'scanning',
  'linking',
]);

export function busyPhotoCount(attachments: readonly PhotoAttachment[]): number {
  return attachments.filter((item) => ACTIVE_STATUSES.has(item.status)).length;
}

export function blockedPhotoCount(attachments: readonly PhotoAttachment[]): number {
  return attachments.filter((item) => item.status === 'failed' || item.status === 'cancelled')
    .length;
}

function isDuplicateLink(error: unknown): boolean {
  return error instanceof ApiError && (error.status === 409 || error.status === 412);
}

export async function linkAvailablePhotos(
  requestId: string,
  attachments: readonly PhotoAttachment[],
): Promise<string[]> {
  const linked: string[] = [];

  for (const attachment of attachments) {
    if (!attachment.fileId || attachment.linked || attachment.status !== 'available') {
      continue;
    }

    try {
      await linkFileToEntity(attachment.fileId, {
        entityType: SITE_REQUEST_ENTITY_TYPE,
        entityId: requestId,
        linkRole: 'evidence',
        caption: null,
      });
    } catch (error) {
      if (!isDuplicateLink(error)) {
        throw error;
      }
    }

    linked.push(attachment.localId);
  }

  return linked;
}
