import Storage from 'expo-sqlite/kv-store';
import { Platform } from 'react-native';
import { create } from 'zustand';
import { createJSONStorage, persist } from 'zustand/middleware';

export interface SitePurchaseRequestDraft {
  projectId: string;
  requestMode?: 'site_request' | 'purchase_request';
  zoneId: string | null;
  workPackageId: string | null;
  costCodeId: string | null;
  itemDescription: string;
  quantity: string;
  estimatedUnitPrice?: string;
  unitCode: string | null;
  neededByDate: string; // YYYY-MM-DD
  priority: 'normal' | 'urgent';
  notes: string;
  createdPrId: string | null;
  updatedAt: number;
}

export interface PrDraftStoreState {
  ownerKey: string | null;
  draftsByProject: Record<string, SitePurchaseRequestDraft>;
  reconcileWithSession: (tenantId: string | null, userId: string | null) => void;
  saveDraft: (projectId: string, patch: Partial<SitePurchaseRequestDraft>) => void;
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

export function defaultNeededByDate(): string {
  const d = new Date(Date.now() + 24 * 60 * 60 * 1000);
  return d.toISOString().slice(0, 10);
}

export const usePrDraftStore = create<PrDraftStoreState>()(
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

      saveDraft: (projectId, patch) => {
        set((state) => {
          const existing = state.draftsByProject[projectId] ?? {
            projectId,
            zoneId: null,
            workPackageId: null,
            costCodeId: null,
            itemDescription: '',
            quantity: '',
            unitCode: null,
            neededByDate: defaultNeededByDate(),
            priority: 'normal' as const,
            notes: '',
            createdPrId: null,
            updatedAt: Date.now(),
          };
          return {
            draftsByProject: {
              ...state.draftsByProject,
              [projectId]: {
                ...existing,
                ...patch,
                projectId,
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
      name: 'bonyan-pr-drafts',
      storage,
      partialize: ({ ownerKey, draftsByProject }) => ({ ownerKey, draftsByProject }),
    },
  ),
);
