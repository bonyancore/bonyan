import Storage from 'expo-sqlite/kv-store';
import { Platform } from 'react-native';
import { create } from 'zustand';
import { createJSONStorage, persist } from 'zustand/middleware';

import type { DraftLine, SiteRequestDraft } from './draft';

export interface SiteRequestDraftState {
  ownerKey: string | null;
  draftsByProject: Record<string, SiteRequestDraft>;
  reconcileWithSession: (tenantId: string | null, userId: string | null) => void;
  startDraft: (draft: SiteRequestDraft) => void;
  replaceDraft: (draft: SiteRequestDraft) => void;
  saveDraft: (projectId: string, patch: Partial<SiteRequestDraft>) => void;
  updateLine: (projectId: string, key: string, patch: Partial<DraftLine>) => void;
  addLine: (projectId: string, line: DraftLine) => void;
  removeLine: (projectId: string, key: string) => void;
  clearDraft: (projectId: string) => void;
  clearAllDrafts: () => void;
}

const memoryFallback = new Map<string, string>();

const storage = createJSONStorage(() => ({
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

export const useSiteRequestDraftStore = create<SiteRequestDraftState>()(
  persist(
    (set, get) => ({
      ownerKey: null,
      draftsByProject: {},

      reconcileWithSession: (tenantId, userId) => {
        if (!tenantId || !userId) {
          set({ ownerKey: null, draftsByProject: {} });
          return;
        }
        const nextOwner = `${tenantId}:${userId}`;
        if (get().ownerKey !== nextOwner) {
          set({ ownerKey: nextOwner, draftsByProject: {} });
        }
      },

      startDraft: (draft) => {
        set((state) => {
          if (state.draftsByProject[draft.projectId]) return state;
          return {
            draftsByProject: { ...state.draftsByProject, [draft.projectId]: draft },
          };
        });
      },

      replaceDraft: (draft) => {
        set((state) => ({
          draftsByProject: { ...state.draftsByProject, [draft.projectId]: draft },
        }));
      },

      saveDraft: (projectId, patch) => {
        set((state) => {
          const existing = state.draftsByProject[projectId];
          if (!existing) return state;
          return {
            draftsByProject: {
              ...state.draftsByProject,
              [projectId]: { ...existing, ...patch, projectId, updatedAt: Date.now() },
            },
          };
        });
      },

      updateLine: (projectId, key, patch) => {
        set((state) => {
          const existing = state.draftsByProject[projectId];
          if (!existing) return state;
          return {
            draftsByProject: {
              ...state.draftsByProject,
              [projectId]: {
                ...existing,
                lines: existing.lines.map((line) =>
                  line.key === key ? { ...line, ...patch } : line,
                ),
                updatedAt: Date.now(),
              },
            },
          };
        });
      },

      addLine: (projectId, line) => {
        set((state) => {
          const existing = state.draftsByProject[projectId];
          if (!existing) return state;
          return {
            draftsByProject: {
              ...state.draftsByProject,
              [projectId]: {
                ...existing,
                lines: [...existing.lines, line],
                updatedAt: Date.now(),
              },
            },
          };
        });
      },

      removeLine: (projectId, key) => {
        set((state) => {
          const existing = state.draftsByProject[projectId];
          if (!existing) return state;
          return {
            draftsByProject: {
              ...state.draftsByProject,
              [projectId]: {
                ...existing,
                lines: existing.lines.filter((line) => line.key !== key),
                updatedAt: Date.now(),
              },
            },
          };
        });
      },

      clearDraft: (projectId) => {
        set((state) => {
          const next = { ...state.draftsByProject };
          delete next[projectId];
          return { draftsByProject: next };
        });
      },

      clearAllDrafts: () => set({ ownerKey: null, draftsByProject: {} }),
    }),
    {
      name: 'bonyan-site-request-drafts',
      storage,
      partialize: ({ ownerKey, draftsByProject }) => ({ ownerKey, draftsByProject }),
    },
  ),
);
