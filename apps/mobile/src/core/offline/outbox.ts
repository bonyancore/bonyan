import Storage from 'expo-sqlite/kv-store';
import { Platform } from 'react-native';
import { create } from 'zustand';
import { createJSONStorage, persist } from 'zustand/middleware';

import { ApiError, apiRequest, NetworkError } from '@/core/api/client';

export type OutboxSyncStatus =
  | 'pending'
  | 'syncing'
  | 'synced'
  | 'retry_scheduled'
  | 'conflict'
  | 'failed';

export type OutboxErrorCategory =
  | 'network'
  | 'auth'
  | 'validation'
  | 'conflict'
  | 'server'
  | 'unknown';

export type OutboxEntityType =
  | 'site_request'
  | 'daily_report'
  | 'progress_entry'
  | 'goods_receipt'
  | 'file_link';

export interface OutboxRecord {
  localRecordId: string;
  tenantId: string;
  userId: string;
  projectId: string | null;
  entityType: OutboxEntityType;
  title: string;
  endpointPath: string;
  httpMethod: 'POST' | 'PATCH' | 'PUT';
  localEntityId: string;
  serverEntityId: string | null;
  operationType: 'create' | 'update' | 'submit' | 'link';
  payloadVersion: number;
  payloadJson: string;
  idempotencyKey: string;
  ifMatch: string | null;
  createdAt: string;
  updatedAt: string;
  retryCount: number;
  nextRetryAt: string | null;
  syncStatus: OutboxSyncStatus;
  lastErrorCategory: OutboxErrorCategory | null;
  lastErrorMessage: string | null;
}

export interface EnqueueOutboxInput {
  tenantId: string;
  userId: string;
  projectId: string | null;
  entityType: OutboxEntityType;
  title: string;
  endpointPath: string;
  httpMethod?: 'POST' | 'PATCH' | 'PUT';
  localEntityId?: string;
  operationType: 'create' | 'update' | 'submit' | 'link';
  payload: unknown;
  idempotencyKey?: string;
  ifMatch?: string | null;
}

export function generateClientUuid(): string {
  if (typeof crypto !== 'undefined' && typeof crypto.randomUUID === 'function') {
    return crypto.randomUUID();
  }
  return 'xxxxxxxx-xxxx-4xxx-yxxx-xxxxxxxxxxxx'.replace(/[xy]/g, (c) => {
    const r = (Math.random() * 16) | 0;
    const v = c === 'x' ? r : (r & 0x3) | 0x8;
    return v.toString(16);
  });
}

export function computeNextRetryIso(retryCount: number, nowMs = Date.now()): string {
  const backoffMs = Math.min(60_000, 1_000 * Math.pow(2, Math.max(0, retryCount)));
  return new Date(nowMs + backoffMs).toISOString();
}

export function scopeOutboxRecords(
  records: readonly OutboxRecord[],
  tenantId: string | null | undefined,
  userId: string | null | undefined,
): OutboxRecord[] {
  if (!tenantId || !userId) return [];
  return records.filter((r) => r.tenantId === tenantId && r.userId === userId);
}

const memoryFallback = new Map<string, string>();

const outboxStorage = createJSONStorage(() => ({
  getItem: (key) => {
    if (Platform.OS === 'web') return memoryFallback.get(key) ?? null;
    try {
      return Storage.getItemSync(key);
    } catch {
      return null;
    }
  },
  setItem: (key, value) => {
    if (Platform.OS === 'web') {
      memoryFallback.set(key, value);
      return;
    }
    try {
      Storage.setItemSync(key, value);
    } catch {}
  },
  removeItem: (key) => {
    if (Platform.OS === 'web') {
      memoryFallback.delete(key);
      return;
    }
    try {
      Storage.removeItemSync(key);
    } catch {}
  },
}));

export interface OfflineOutboxState {
  records: OutboxRecord[];
  isFlushing: boolean;
  enqueue: (input: EnqueueOutboxInput) => OutboxRecord;
  removeRecord: (localRecordId: string) => void;
  clearSyncedForOwner: (tenantId: string, userId: string) => void;
  flushForOwner: (tenantId: string | null | undefined, userId: string | null | undefined) => Promise<number>;
}

export const useOfflineOutboxStore = create<OfflineOutboxState>()(
  persist(
    (set, get) => ({
      records: [],
      isFlushing: false,

      enqueue: (input) => {
        const now = new Date().toISOString();
        const id = generateClientUuid();
        const record: OutboxRecord = {
          localRecordId: id,
          tenantId: input.tenantId,
          userId: input.userId,
          projectId: input.projectId,
          entityType: input.entityType,
          title: input.title,
          endpointPath: input.endpointPath,
          httpMethod: input.httpMethod ?? 'POST',
          localEntityId: input.localEntityId ?? id,
          serverEntityId: null,
          operationType: input.operationType,
          payloadVersion: 1,
          payloadJson: JSON.stringify(input.payload),
          idempotencyKey: input.idempotencyKey ?? generateClientUuid(),
          ifMatch: input.ifMatch ?? null,
          createdAt: now,
          updatedAt: now,
          retryCount: 0,
          nextRetryAt: null,
          syncStatus: 'pending',
          lastErrorCategory: null,
          lastErrorMessage: null,
        };
        set((s) => ({ records: [record, ...s.records] }));
        return record;
      },

      removeRecord: (localRecordId) => {
        set((s) => ({
          records: s.records.filter((r) => r.localRecordId !== localRecordId),
        }));
      },

      clearSyncedForOwner: (tenantId, userId) => {
        set((s) => ({
          records: s.records.filter(
            (r) =>
              !(r.tenantId === tenantId && r.userId === userId && r.syncStatus === 'synced'),
          ),
        }));
      },

      flushForOwner: async (tenantId, userId) => {
        if (!tenantId || !userId || get().isFlushing) return 0;
        set({ isFlushing: true });
        let syncedCount = 0;

        try {
          const nowMs = Date.now();
          const eligible = get().records.filter(
            (r) =>
              r.tenantId === tenantId &&
              r.userId === userId &&
              (r.syncStatus === 'pending' ||
                r.syncStatus === 'failed' ||
                (r.syncStatus === 'retry_scheduled' &&
                  (!r.nextRetryAt || Date.parse(r.nextRetryAt) <= nowMs))),
          );

          for (const item of eligible) {
            set((s) => ({
              records: s.records.map((r) =>
                r.localRecordId === item.localRecordId
                  ? { ...r, syncStatus: 'syncing', updatedAt: new Date().toISOString() }
                  : r,
              ),
            }));

            try {
              const parsedBody = item.payloadJson ? (JSON.parse(item.payloadJson) as unknown) : undefined;
              const res = await apiRequest<{ id?: string }>(item.endpointPath, {
                method: item.httpMethod,
                body: parsedBody,
                idempotencyKey: item.idempotencyKey,
                ifMatch: item.ifMatch ?? undefined,
              });
              syncedCount += 1;
              set((s) => ({
                records: s.records.map((r) =>
                  r.localRecordId === item.localRecordId
                    ? {
                        ...r,
                        syncStatus: 'synced',
                        serverEntityId: res.data?.id ?? r.serverEntityId,
                        nextRetryAt: null,
                        lastErrorCategory: null,
                        lastErrorMessage: null,
                        updatedAt: new Date().toISOString(),
                      }
                    : r,
                ),
              }));
            } catch (err) {
              const nowIso = new Date().toISOString();
              if (err instanceof ApiError) {
                if (err.status === 409 || err.status === 412 || err.status === 428) {
                  set((s) => ({
                    records: s.records.map((r) =>
                      r.localRecordId === item.localRecordId
                        ? {
                            ...r,
                            syncStatus: 'conflict',
                            lastErrorCategory: 'conflict',
                            lastErrorMessage: err.message,
                            updatedAt: nowIso,
                          }
                        : r,
                    ),
                  }));
                } else if (err.status >= 500) {
                  const nextCount = item.retryCount + 1;
                  set((s) => ({
                    records: s.records.map((r) =>
                      r.localRecordId === item.localRecordId
                        ? {
                            ...r,
                            retryCount: nextCount,
                            nextRetryAt: computeNextRetryIso(nextCount),
                            syncStatus: 'retry_scheduled',
                            lastErrorCategory: 'server',
                            lastErrorMessage: err.message,
                            updatedAt: nowIso,
                          }
                        : r,
                    ),
                  }));
                } else {
                  set((s) => ({
                    records: s.records.map((r) =>
                      r.localRecordId === item.localRecordId
                        ? {
                            ...r,
                            syncStatus: 'failed',
                            lastErrorCategory: err.status === 401 || err.status === 403 ? 'auth' : 'validation',
                            lastErrorMessage: err.message,
                            updatedAt: nowIso,
                          }
                        : r,
                    ),
                  }));
                }
              } else {
                const nextCount = item.retryCount + 1;
                const msg =
                  err instanceof NetworkError || err instanceof Error
                    ? err.message
                    : 'Network unavailable';
                set((s) => ({
                  records: s.records.map((r) =>
                    r.localRecordId === item.localRecordId
                      ? {
                          ...r,
                          retryCount: nextCount,
                          nextRetryAt: computeNextRetryIso(nextCount),
                          syncStatus: 'retry_scheduled',
                          lastErrorCategory: 'network',
                          lastErrorMessage: msg,
                          updatedAt: nowIso,
                        }
                      : r,
                  ),
                }));
              }
            }
          }
        } finally {
          set({ isFlushing: false });
        }

        return syncedCount;
      },
    }),
    {
      name: 'bonyan-offline-outbox',
      storage: outboxStorage,
      partialize: (s) => ({ records: s.records }),
    },
  ),
);
