import Storage from 'expo-sqlite/kv-store';
import { Platform } from 'react-native';
import { create } from 'zustand';
import { createJSONStorage, persist } from 'zustand/middleware';

import type { UserProfileResponse, WorkPackageSummary, ZoneSummary } from '@/core/api/contracts';

const MAX_RECENT_ZONES = 5;

export interface FieldContextState {
  ownerKey: string | null;
  selectedProjectId: string | null;
  selectedZoneId: string | null;
  selectedWorkPackageId: string | null;
  recentZoneIdsByProject: Record<string, string[]>;
  accessNotice: string | null;

  reconcileWithSession: (user: Pick<UserProfileResponse, 'tenantId' | 'id'> | null) => void;
  selectProject: (projectId: string | null) => void;
  selectZone: (zoneId: string | null) => void;
  selectWorkPackage: (workPackageId: string | null) => void;
  revalidateProjectAccess: (authorizedProjectIds: readonly string[]) => void;
  invalidateUnauthorizedProject: (projectId: string) => void;
  revalidateZones: (projectId: string, zones: readonly ZoneSummary[]) => void;
  revalidateWorkPackages: (projectId: string, packages: readonly WorkPackageSummary[]) => void;
  clearAccessNotice: () => void;
  clearContext: () => void;
}

const memoryFallback = new Map<string, string>();

const storage = createJSONStorage(() => ({
  getItem: (key) => {
    if (Platform.OS === 'web') {
      return memoryFallback.get(key) ?? null;
    }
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

function buildOwnerKey(user: Pick<UserProfileResponse, 'tenantId' | 'id'>): string {
  return `${user.tenantId}:${user.id}`;
}

export const useFieldContextStore = create<FieldContextState>()(
  persist(
    (set, get) => ({
      ownerKey: null,
      selectedProjectId: null,
      selectedZoneId: null,
      selectedWorkPackageId: null,
      recentZoneIdsByProject: {},
      accessNotice: null,

      reconcileWithSession: (user) => {
        if (!user) {
          set({
            ownerKey: null,
            selectedProjectId: null,
            selectedZoneId: null,
            selectedWorkPackageId: null,
            recentZoneIdsByProject: {},
            accessNotice: null,
          });
          return;
        }
        const nextOwner = buildOwnerKey(user);
        if (get().ownerKey !== nextOwner) {
          set({
            ownerKey: nextOwner,
            selectedProjectId: null,
            selectedZoneId: null,
            selectedWorkPackageId: null,
            recentZoneIdsByProject: {},
            accessNotice: null,
          });
        }
      },

      selectProject: (projectId) => {
        const current = get().selectedProjectId;
        if (current === projectId) {
          return;
        }
        set({
          selectedProjectId: projectId,
          selectedZoneId: null,
          selectedWorkPackageId: null,
          accessNotice: null,
        });
      },

      selectZone: (zoneId) => {
        const projectId = get().selectedProjectId;
        if (!projectId) {
          set({ selectedZoneId: null });
          return;
        }

        if (!zoneId) {
          set({ selectedZoneId: null });
          return;
        }

        const existingRecent = get().recentZoneIdsByProject[projectId] ?? [];
        const updatedRecent = [zoneId, ...existingRecent.filter((id) => id !== zoneId)].slice(
          0,
          MAX_RECENT_ZONES,
        );

        set((state) => ({
          selectedZoneId: zoneId,
          recentZoneIdsByProject: {
            ...state.recentZoneIdsByProject,
            [projectId]: updatedRecent,
          },
        }));
      },

      selectWorkPackage: (workPackageId) => {
        set({ selectedWorkPackageId: workPackageId });
      },

      revalidateProjectAccess: (authorizedProjectIds) => {
        const selected = get().selectedProjectId;
        if (!selected) return;
        if (!authorizedProjectIds.includes(selected)) {
          set({
            selectedProjectId: null,
            selectedZoneId: null,
            selectedWorkPackageId: null,
            accessNotice: 'project_access_revoked',
          });
        }
      },

      invalidateUnauthorizedProject: (projectId) => {
        if (get().selectedProjectId !== projectId) return;
        set({
          selectedProjectId: null,
          selectedZoneId: null,
          selectedWorkPackageId: null,
          accessNotice: 'project_access_revoked',
        });
      },

      revalidateZones: (projectId, zones) => {
        if (get().selectedProjectId !== projectId) return;
        const activeIds = new Set(
          zones.filter((z) => z.status.toLowerCase() !== 'archived').map((z) => z.id),
        );
        const selectedZone = get().selectedZoneId;
        const recent = get().recentZoneIdsByProject[projectId] ?? [];
        const prunedRecent = recent.filter((id) => activeIds.has(id));

        set((state) => ({
          selectedZoneId: selectedZone && activeIds.has(selectedZone) ? selectedZone : null,
          recentZoneIdsByProject: {
            ...state.recentZoneIdsByProject,
            [projectId]: prunedRecent,
          },
        }));
      },

      revalidateWorkPackages: (projectId, packages) => {
        if (get().selectedProjectId !== projectId) return;
        const activeIds = new Set(
          packages.filter((wp) => wp.status.toLowerCase() !== 'archived').map((wp) => wp.id),
        );
        const selectedWp = get().selectedWorkPackageId;
        if (selectedWp && !activeIds.has(selectedWp)) {
          set({ selectedWorkPackageId: null });
        }
      },

      clearAccessNotice: () => set({ accessNotice: null }),

      clearContext: () =>
        set({
          ownerKey: null,
          selectedProjectId: null,
          selectedZoneId: null,
          selectedWorkPackageId: null,
          recentZoneIdsByProject: {},
          accessNotice: null,
        }),
    }),
    {
      name: 'bonyan-field-context',
      storage,
      partialize: ({
        ownerKey,
        selectedProjectId,
        selectedZoneId,
        selectedWorkPackageId,
        recentZoneIdsByProject,
      }) => ({
        ownerKey,
        selectedProjectId,
        selectedZoneId,
        selectedWorkPackageId,
        recentZoneIdsByProject,
      }),
    },
  ),
);
