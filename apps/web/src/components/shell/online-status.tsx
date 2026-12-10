"use client";

import { useTranslations } from "next-intl";
import { useSyncExternalStore } from "react";
import { Chip } from "@/components/ui/chip";
import { useAuthStore } from "@/features/auth/store";

const subscribe = (notify: () => void) => {
  window.addEventListener("online", notify);
  window.addEventListener("offline", notify);
  return () => {
    window.removeEventListener("online", notify);
    window.removeEventListener("offline", notify);
  };
};

export function OnlineStatus() {
  const t = useTranslations("topbar");
  const reconnecting = useAuthStore((s) => s.reconnecting);
  const online = useSyncExternalStore(
    subscribe,
    () => navigator.onLine,
    () => true,
  );

  if (!online) {
    return <Chip tone="danger">{t("offline")}</Chip>;
  }
  if (reconnecting) {
    return <Chip tone="warn">{t("reconnecting")}</Chip>;
  }
  return <Chip tone="ok">{t("online")}</Chip>;
}
