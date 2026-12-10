import assert from 'node:assert/strict';
import { describe, it } from 'node:test';

import { type PhotoAttachment, runPhotoUploadLifecycle, type UploadTransport } from '../upload-manager';

function makeAttachment(overrides: Partial<PhotoAttachment> = {}): PhotoAttachment {
  return {
    localId: 'local-1',
    uri: 'file:///photo.jpg',
    fileName: 'photo.jpg',
    contentType: 'image/jpeg',
    sizeBytes: 1024,
    sha256: 'abc123',
    status: 'preparing',
    progress: 0,
    fileId: null,
    bytesUploaded: false,
    uploadCompleted: false,
    linked: false,
    error: null,
    ...overrides,
  };
}

describe('runPhotoUploadLifecycle', () => {
  it('completes upload, scan polling, and entity link in order', async () => {
    const calls: string[] = [];
    let pollCount = 0;

    const transport: UploadTransport = {
      createUpload: async () => {
        calls.push('createUpload');
        return {
          fileId: 'file-1',
          uploadSessionId: 'sess-1',
          uploadUrl: 'https://storage.example/put',
          expiresAt: '2026-12-09T12:00:00Z',
          requiredHeaders: { 'x-amz-acl': 'private' },
        };
      },
      putBytes: async (_url, _uri, _headers, opts) => {
        calls.push('putBytes');
        opts.onProgress?.(0.5);
        opts.onProgress?.(1);
      },
      completeUpload: async () => {
        calls.push('completeUpload');
        return { fileId: 'file-1', status: 'scanning', scanStatus: 'pending' };
      },
      getMetadata: async () => {
        calls.push('getMetadata');
        pollCount += 1;
        return {
          id: 'file-1',
          originalName: 'photo.jpg',
          contentType: 'image/jpeg',
          sizeBytes: 1024,
          sha256: 'abc123',
          status: pollCount >= 2 ? 'available' : 'scanning',
          scanStatus: pollCount >= 2 ? 'clean' : 'pending',
          category: 'site_evidence',
          visibility: 'project',
          projectId: 'p1',
          legalHold: false,
          rowVersion: 1,
          createdAt: '2026-12-09T12:00:00Z',
        };
      },
      linkFile: async () => {
        calls.push('linkFile');
        return {
          id: 'link-1',
          fileId: 'file-1',
          entityType: 'purchase_request',
          entityId: 'pr-1',
          linkRole: 'evidence',
          caption: null,
          createdAt: '2026-12-09T12:00:00Z',
        };
      },
      sleep: async () => {},
    };

    const result = await runPhotoUploadLifecycle(makeAttachment(), transport, {
      projectId: 'p1',
      entityType: 'purchase_request',
      entityId: 'pr-1',
      onUpdate: () => {},
    });

    assert.equal(result.status, 'linked');
    assert.equal(result.linked, true);
    assert.deepEqual(calls, [
      'createUpload',
      'putBytes',
      'completeUpload',
      'getMetadata',
      'getMetadata',
      'linkFile',
    ]);
  });

  it('resumes from link step on retry without re-uploading bytes', async () => {
    const calls: string[] = [];
    let failLink = true;

    const transport: UploadTransport = {
      createUpload: async () => {
        calls.push('createUpload');
        return {
          fileId: 'file-1',
          uploadSessionId: 'sess-1',
          uploadUrl: 'https://storage.example/put',
          expiresAt: '2026-12-09T12:00:00Z',
          requiredHeaders: {},
        };
      },
      putBytes: async () => {
        calls.push('putBytes');
      },
      completeUpload: async () => {
        calls.push('completeUpload');
        return { fileId: 'file-1', status: 'available', scanStatus: 'clean' };
      },
      getMetadata: async () => {
        calls.push('getMetadata');
        return {
          id: 'file-1',
          originalName: 'photo.jpg',
          contentType: 'image/jpeg',
          sizeBytes: 1024,
          sha256: 'abc123',
          status: 'available',
          scanStatus: 'clean',
          category: 'site_evidence',
          visibility: 'project',
          projectId: 'p1',
          legalHold: false,
          rowVersion: 1,
          createdAt: '2026-12-09T12:00:00Z',
        };
      },
      linkFile: async () => {
        calls.push('linkFile');
        if (failLink) {
          failLink = false;
          throw new Error('Temporary link error');
        }
        return {
          id: 'link-1',
          fileId: 'file-1',
          entityType: 'purchase_request',
          entityId: 'pr-1',
          linkRole: 'evidence',
          caption: null,
          createdAt: '2026-12-09T12:00:00Z',
        };
      },
      sleep: async () => {},
    };

    const firstTry = await runPhotoUploadLifecycle(makeAttachment(), transport, {
      projectId: 'p1',
      entityType: 'purchase_request',
      entityId: 'pr-1',
      onUpdate: () => {},
    });

    assert.equal(firstTry.status, 'failed');
    assert.equal(firstTry.bytesUploaded, true);
    assert.equal(firstTry.uploadCompleted, true);
    assert.equal(firstTry.linked, false);

    calls.length = 0;
    const retry = await runPhotoUploadLifecycle(firstTry, transport, {
      projectId: 'p1',
      entityType: 'purchase_request',
      entityId: 'pr-1',
      onUpdate: () => {},
    });

    assert.equal(retry.status, 'linked');
    assert.deepEqual(calls, ['getMetadata', 'linkFile']);
  });
});
