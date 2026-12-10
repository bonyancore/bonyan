import { NetworkError } from '@/core/api/client';
import type {
  CompleteUploadResponse,
  CreateFileLinkRequest,
  CreateUploadRequest,
  CreateUploadResponse,
  FileDownloadResponse,
  FileLinkDto,
  FileMetadataDto,
} from '@/core/api/contracts';
import { openapiRequest } from '@/core/api/openapi';

export async function createFileUpload(
  body: CreateUploadRequest,
  signal?: AbortSignal,
): Promise<CreateUploadResponse> {
  const { data } = await openapiRequest<
    '/api/v1/platform/files/uploads',
    'post',
    CreateUploadResponse
  >('/api/v1/platform/files/uploads', 'post', { body, signal });
  return data;
}

export async function completeFileUpload(
  fileId: string,
  signal?: AbortSignal,
): Promise<CompleteUploadResponse> {
  const { data } = await openapiRequest<
    '/api/v1/platform/files/{id}/complete',
    'post',
    CompleteUploadResponse
  >('/api/v1/platform/files/{id}/complete', 'post', {
    pathParams: { id: fileId },
    signal,
  });
  return data;
}

export async function fetchFileMetadata(
  fileId: string,
  signal?: AbortSignal,
): Promise<FileMetadataDto> {
  const { data } = await openapiRequest<
    '/api/v1/platform/files/{id}',
    'get',
    FileMetadataDto
  >('/api/v1/platform/files/{id}', 'get', {
    pathParams: { id: fileId },
    signal,
  });
  return data;
}

export async function requestFileDownloadUrl(
  fileId: string,
  signal?: AbortSignal,
): Promise<FileDownloadResponse> {
  const { data } = await openapiRequest<
    '/api/v1/platform/files/{id}/download',
    'post',
    FileDownloadResponse
  >('/api/v1/platform/files/{id}/download', 'post', {
    pathParams: { id: fileId },
    signal,
  });
  return data;
}

export async function linkFileToEntity(
  fileId: string,
  body: CreateFileLinkRequest,
  signal?: AbortSignal,
): Promise<FileLinkDto> {
  const { data } = await openapiRequest<
    '/api/v1/platform/files/{id}/links',
    'post',
    FileLinkDto
  >('/api/v1/platform/files/{id}/links', 'post', {
    pathParams: { id: fileId },
    body,
    signal,
  });
  return data;
}

export async function fetchFileLinks(
  fileId: string,
  signal?: AbortSignal,
): Promise<FileLinkDto[]> {
  const { data } = await openapiRequest<
    '/api/v1/platform/files/{id}/links',
    'get',
    { items: FileLinkDto[] }
  >('/api/v1/platform/files/{id}/links', 'get', {
    pathParams: { id: fileId },
    signal,
  });
  return data.items;
}

export async function deleteFile(fileId: string, signal?: AbortSignal): Promise<void> {
  await openapiRequest('/api/v1/platform/files/{id}', 'delete', {
    pathParams: { id: fileId },
    signal,
  });
}

/**
 * Uploads raw file bytes directly to the short-lived pre-signed PUT URL
 * (bypassing JSON API transport), with progress and AbortSignal cancellation.
 */
export async function uploadBytesToPresignedUrl(
  uploadUrl: string,
  fileUri: string,
  requiredHeaders: Record<string, string>,
  options: {
    onProgress?: (progress: number) => void;
    signal?: AbortSignal;
  } = {},
): Promise<void> {
  const { onProgress, signal } = options;

  if (signal?.aborted) {
    throw new NetworkError('Upload cancelled.', { isCancelled: true });
  }

  const fileRes = await fetch(fileUri, { signal });
  const blob = await fileRes.blob();

  await new Promise<void>((resolve, reject) => {
    const xhr = new XMLHttpRequest();
    xhr.open('PUT', uploadUrl);

    for (const [key, value] of Object.entries(requiredHeaders)) {
      xhr.setRequestHeader(key, value);
    }

    const onAbort = () => {
      xhr.abort();
      reject(new NetworkError('Upload cancelled.', { isCancelled: true }));
    };

    if (signal) {
      signal.addEventListener('abort', onAbort, { once: true });
    }

    xhr.upload.onprogress = (event) => {
      if (event.lengthComputable && event.total > 0) {
        onProgress?.(Math.min(1, Math.max(0, event.loaded / event.total)));
      }
    };

    xhr.onload = () => {
      signal?.removeEventListener('abort', onAbort);
      if (xhr.status >= 200 && xhr.status < 300) {
        onProgress?.(1);
        resolve();
      } else {
        reject(new NetworkError(`Object storage upload failed (${xhr.status}).`));
      }
    };

    xhr.onerror = () => {
      signal?.removeEventListener('abort', onAbort);
      reject(new NetworkError('Network error during file upload.'));
    };

    xhr.ontimeout = () => {
      signal?.removeEventListener('abort', onAbort);
      reject(new NetworkError('File upload timed out.', { isTimeout: true }));
    };

    xhr.send(blob);
  });
}
