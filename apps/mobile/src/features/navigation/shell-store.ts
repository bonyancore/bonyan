import { create } from 'zustand';

export interface NavShellState {
  drawerOpen: boolean;
  quickCreateOpen: boolean;
  setDrawerOpen: (open: boolean) => void;
  setQuickCreateOpen: (open: boolean) => void;
}

export const useNavShellStore = create<NavShellState>((set) => ({
  drawerOpen: false,
  quickCreateOpen: false,
  setDrawerOpen: (open) => set({ drawerOpen: open }),
  setQuickCreateOpen: (open) => set({ quickCreateOpen: open }),
}));

/**
 * Evaluates whether the signed-in user holds any of the candidate backend permission codes.
 * When `permissions` is undefined (initial query still hydrating), `fallbackWhileLoading` is returned.
 */
export function canAnyPermission(
  permissions: readonly string[] | null | undefined,
  candidates: readonly string[],
  fallbackWhileLoading = true,
): boolean {
  if (!permissions) return fallbackWhileLoading;
  if (permissions.includes('*')) return true;
  return candidates.some((code) => permissions.includes(code));
}
