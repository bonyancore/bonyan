import type {
  CompleteUploadResponse,
  CreateFileLinkRequest,
  CreateUploadRequest,
  CreateUploadResponse,
  FileLinkDto,
  FileMetadataDto,
} from '@/core/api/contracts';

export type AttachmentUploadStatus =
  | 'preparing'
  | 'uploading'
  | 'completing'
  | 'scanning'
  | 'available'
  | 'linking'
  | 'linked'
  | 'failed'
  | 'cancelled';

export interface PhotoAttachment {
  localId: string;
  uri: string;
  fileName: string;
  contentType: string;
  sizeBytes: number;
  sha256: string;
  status: AttachmentUploadStatus;
  progress: number;
  fileId: string | null;
  bytesUploaded: boolean;
  uploadCompleted: boolean;
  linked: boolean;
  error: string | null;
}

export interface UploadTransport {
  createUpload: (req: CreateUploadRequest, signal?: AbortSignal) => Promise<CreateUploadResponse>;
  putBytes: (
    uploadUrl: string,
    fileUri: string,
    requiredHeaders: Record<string, string>,
    options: { onProgress?: (progress: number) => void; signal?: AbortSignal },
  ) => Promise<void>;
  completeUpload: (fileId: string, signal?: AbortSignal) => Promise<CompleteUploadResponse>;
  getMetadata: (fileId: string, signal?: AbortSignal) => Promise<FileMetadataDto>;
  linkFile: (
    fileId: string,
    req: CreateFileLinkRequest,
    signal?: AbortSignal,
  ) => Promise<FileLinkDto>;
  sleep?: (ms: number) => Promise<void>;
}

export interface RunPhotoUploadOptions {
  projectId: string | null;
  category?: string;
  visibility?: string;
  entityType?: string;
  entityId?: string;
  linkRole?: string;
  caption?: string;
  signal?: AbortSignal;
  maxScanPolls?: number;
  scanPollIntervalMs?: number;
  onUpdate: (patch: Partial<PhotoAttachment>) => void;
}

const defaultSleep = (ms: number) => new Promise<void>((resolve) => setTimeout(resolve, ms));

/**
 * Executes or resumes the Platform Files upload + scan + link lifecycle without
 * orphaning uploaded files or duplicating entity links on retry.
 */
export async function runPhotoUploadLifecycle(
  attachment: PhotoAttachment,
  transport: UploadTransport,
  options: RunPhotoUploadOptions,
): Promise<PhotoAttachment> {
  let current: PhotoAttachment = { ...attachment, error: null };
  const update = (patch: Partial<PhotoAttachment>) => {
    current = { ...current, ...patch };
    options.onUpdate(patch);
  };

  const sleep = transport.sleep ?? defaultSleep;
  const maxPolls = options.maxScanPolls ?? 10;
  const pollIntervalMs = options.scanPollIntervalMs ?? 1500;

  try {
    // Step 1 & 2: Create upload session + PUT bytes directly to pre-signed URL
    if (!current.bytesUploaded) {
      update({ status: 'uploading', progress: 0 });
      const session = await transport.createUpload(
        {
          contentType: current.contentType,
          sizeBytes: current.sizeBytes,
          category: options.category ?? 'site_evidence',
          originalName: current.fileName,
          sha256: current.sha256,
          clientRef: current.localId,
          projectId: options.projectId,
          entityType: options.entityType ?? null,
          entityId: options.entityId ?? null,
          visibility: options.visibility ?? 'project',
        },
        options.signal,
      );

      update({ fileId: session.fileId });

      await transport.putBytes(session.uploadUrl, current.uri, session.requiredHeaders, {
        onProgress: (progress) => update({ progress }),
        signal: options.signal,
      });

      update({ bytesUploaded: true, progress: 1 });
    }

    if (!current.fileId) {
      throw new Error('Upload session did not return a fileId.');
    }

    // Step 3: Complete upload to trigger virus/malware scan
    if (!current.uploadCompleted) {
      update({ status: 'completing' });
      const completed = await transport.completeUpload(current.fileId, options.signal);
      update({
        uploadCompleted: true,
        status: completed.status === 'available' ? 'available' : 'scanning',
      });
    }

    // Step 4: Poll metadata until file is available (or quarantined/failed)
    if (current.status !== 'available' && !current.linked) {
      update({ status: 'scanning' });
      let available = false;
      for (let attempt = 0; attempt < maxPolls; attempt += 1) {
        if (options.signal?.aborted) {
          throw new Error('Upload cancelled.');
        }
        const meta = await transport.getMetadata(current.fileId, options.signal);
        if (meta.status === 'available') {
          available = true;
          update({ status: 'available' });
          break;
        }
        if (meta.status === 'quarantined' || meta.status === 'failed') {
          throw new Error(`File scan failed (${meta.scanStatus || meta.status}).`);
        }
        await sleep(pollIntervalMs);
      }

      if (!available) {
        throw new Error('File scan timed out. Tap retry to check status.');
      }
    }

    // Step 5: Link available file to target business record (idempotent guard via `linked`)
    if (options.entityType && options.entityId && !current.linked) {
      update({ status: 'linking' });
      await transport.linkFile(
        current.fileId,
        {
          entityType: options.entityType,
          entityId: options.entityId,
          linkRole: options.linkRole ?? 'evidence',
          caption: options.caption ?? null,
        },
        options.signal,
      );
      update({ linked: true, status: 'linked' });
    }

    return current;
  } catch (err) {
    if (options.signal?.aborted) {
      update({ status: 'cancelled', error: null });
    } else {
      update({
        status: 'failed',
        error: err instanceof Error ? err.message : 'Upload failed.',
      });
    }
    return current;
  }
}
