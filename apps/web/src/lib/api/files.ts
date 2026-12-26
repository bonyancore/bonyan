import { apiUpload } from "./client";
import { openapiRequest } from "./openapi";
import type { components } from "@contracts/openapi/v1";

export interface CreateUploadResponse {
  fileId: string;
  uploadSessionId: string;
  uploadUrl: string;
  expiresAt: string;
  requiredHeaders: Record<string, string>;
}

export interface CompleteUploadResponse {
  fileId: string;
  status: string;
  scanStatus: string;
}

export interface FileDownloadResponse {
  url: string;
  expiresAt: string;
  fileName: string;
}

export async function uploadPlatformFile(
  file: File,
  options: {
    projectId?: string | null;
    entityType?: string | null;
    entityId?: string | null;
    category?: string | null;
  } = {},
): Promise<CompleteUploadResponse> {
  const created = await openapiRequest("/api/v1/platform/files/uploads", "post", {
    body: {
      contentType: file.type || "application/octet-stream",
      sizeBytes: file.size,
      category: options.category ?? "evidence",
      originalName: file.name,
      sha256: null,
      clientRef: crypto.randomUUID(),
      projectId: options.projectId ?? null,
      entityType: options.entityType ?? null,
      entityId: options.entityId ?? null,
      visibility: "internal",
    },
  });

  const session = created.data as unknown as CreateUploadResponse;
  if (session.uploadUrl.startsWith("memory://")) {
    await apiUpload(`/api/v1/platform/files/uploads/${session.fileId}/content`, file, {
      "Content-Type": file.type || "application/octet-stream",
    });
  } else {
    const uploadRes = await fetch(session.uploadUrl, {
      method: "PUT",
      headers: {
        "Content-Type": file.type || "application/octet-stream",
        ...(session.requiredHeaders ?? {}),
      },
      body: file,
    });

    if (!uploadRes.ok) {
      throw new Error(`Upload failed with status ${uploadRes.status}`);
    }
  }

  const completed = await openapiRequest("/api/v1/platform/files/{id}/complete", "post", {
    pathParams: { id: session.fileId },
  });
  return completed.data as unknown as CompleteUploadResponse;
}

export type FileMetadataDto = components["schemas"]["FileMetadataDto"];

export async function listFilesByEntity(
  entityType: string,
  entityId: string,
  signal?: AbortSignal,
): Promise<FileMetadataDto[]> {
  const res = await openapiRequest("/api/v1/platform/files/by-entity", "get", {
    query: { entityType, entityId },
    signal,
  });
  return (res.data as unknown as FileMetadataDto[]) ?? [];
}

export async function getFileDownloadUrl(fileId: string): Promise<FileDownloadResponse> {
  const res = await openapiRequest("/api/v1/platform/files/{id}/download", "post", {
    pathParams: { id: fileId },
  });
  return res.data as unknown as FileDownloadResponse;
}

export async function deletePlatformFile(fileId: string): Promise<void> {
  await openapiRequest("/api/v1/platform/files/{id}", "delete", {
    pathParams: { id: fileId },
  });
}

export async function linkPlatformFile(
  fileId: string,
  body: {
    entityType: string;
    entityId: string;
    linkRole?: string | null;
    caption?: string | null;
  },
): Promise<void> {
  await openapiRequest("/api/v1/platform/files/{id}/links", "post", {
    pathParams: { id: fileId },
    body: {
      entityType: body.entityType,
      entityId: body.entityId,
      linkRole: body.linkRole ?? null,
      caption: body.caption ?? null,
    },
  });
}
