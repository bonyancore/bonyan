"use client";

import { useEffect } from "react";
import { systemTabs } from "@/config/navigation";
import { useAuth } from "@/features/auth/auth-provider";
import { useRouter } from "@/i18n/navigation";

export default function SystemPage() {
  const { isLoading, can } = useAuth();
  const router = useRouter();

  useEffect(() => {
    if (isLoading) return;
    const firstAllowed = systemTabs.find(
      (tab) =>
        !tab.hidden &&
        (!tab.permission ||
          (Array.isArray(tab.permission)
            ? tab.permission.some((p) => can(p as string))
            : can(tab.permission as string))),
    );
    router.replace(`/system/${firstAllowed?.slug ?? "notifications"}`);
  }, [isLoading, can, router]);

  return null;
}
