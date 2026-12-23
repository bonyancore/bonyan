"use client";

import { navItems, type NavItemConfig } from "@/config/navigation";
import { useAuth } from "@/features/auth/auth-provider";
import { useEntitlements } from "@/features/entitlements";

/**
 * Navigation items the current user may see.
 * - Hidden items are never shown.
 * - Permission-gated items require at least one listed permission.
 * - Module items are hidden when the module is NotEnabled/Suspended.
 * - If entitlement/auth data has not loaded, items stay visible so the
 *   navigation never flashes empty.
 */
export function useVisibleNavItems(): readonly NavItemConfig[] {
  const { data: entitlements } = useEntitlements();
  const { can, isAuthenticated } = useAuth();

  return navItems.filter((item) => {
    if (item.hidden) {
      return false;
    }
    if (item.permission) {
      const perms: string[] = Array.isArray(item.permission)
        ? [...(item.permission as readonly string[])]
        : [item.permission as string];
      if (!perms.some((p) => can(p)) && isAuthenticated) {
        return false;
      }
      // Before auth resolves, keep items visible to avoid flashing empty.
      if (!isAuthenticated && perms.length > 0) {
        return true;
      }
    }
    if (!item.moduleCode || !entitlements?.modules) {
      return true;
    }
    const mod = entitlements.modules.find((m) => m.moduleCode === item.moduleCode);
    if (!mod) {
      return true;
    }
    return mod.effectiveStatus !== "NotEnabled" && mod.effectiveStatus !== "Suspended";
  });
}
