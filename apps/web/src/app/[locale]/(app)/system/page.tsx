"use client";

import { useEffect } from "react";
import { systemTabs } from "@/config/navigation";
import { hasPermission, useEffectivePermissions } from "@/features/authorization";
import { useAuth } from "@/features/auth/auth-provider";
import { useRouter } from "@/i18n/navigation";

export default function SystemPage() {
  const { isLoading } = useAuth();
  const permissions = useEffectivePermissions();
  const router = useRouter();

  useEffect(() => {
    if (isLoading) return;
    const firstAllowed = systemTabs.find(
      (tab) => !tab.permission || hasPermission(permissions, tab.permission),
    );
    router.replace(`/system/${firstAllowed?.slug ?? "notifications"}`);
  }, [isLoading, permissions, router]);

  return null;
}
