"use client";

import { useAuthStore } from "@/features/auth/store";
import { hasAnyPermission, hasPermission } from "../application/permission-checker";

export function useCan(permission: string): boolean {
  const permissions = useAuthStore((s) => s.user?.permissions);
  return hasPermission(permissions, permission);
}

export function useCanAny(required: readonly string[]): boolean {
  const permissions = useAuthStore((s) => s.user?.permissions);
  return hasAnyPermission(permissions, required);
}
