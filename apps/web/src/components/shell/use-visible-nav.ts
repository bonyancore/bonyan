"use client";

import { navItems, type NavItemConfig } from "@/config/navigation";
import { useEntitlements } from "@/features/entitlements";

/**
 * Module navigation items the current tenant is entitled to.
 * An item without a module code is always visible. If entitlement data has not
 * loaded yet, every item stays visible so navigation never flashes empty.
 */
export function useVisibleNavItems(): readonly NavItemConfig[] {
  const { data: entitlements } = useEntitlements();

  return navItems.filter((item) => {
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
