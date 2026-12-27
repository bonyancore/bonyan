"use client";

import { Bell } from "lucide-react";
import { useTranslations } from "next-intl";
import { Link } from "@/i18n/navigation";
import { useAuth } from "@/features/auth/auth-provider";
import { useNotificationStream, useUnreadNotificationCount } from "./queries";

export function NotificationBell() {
  const t = useTranslations("notifications");
  const { isAuthenticated } = useAuth();
  const { data: unreadCount = 0 } = useUnreadNotificationCount(isAuthenticated);
  useNotificationStream(isAuthenticated);

  return (
    <Link
      href="/system/notifications"
      aria-label={t("inboxAriaLabel", { count: unreadCount })}
      className="relative inline-flex h-9 w-9 items-center justify-center rounded-md border border-border bg-card text-foreground transition-colors hover:bg-hover focus-visible:outline-2 focus-visible:outline-primary"
    >
      <Bell className="h-4 w-4" aria-hidden="true" />
      {unreadCount > 0 ? (
        <span className="absolute -top-1 -end-1 inline-flex min-w-[18px] items-center justify-center rounded-full bg-danger-700 px-1 text-[10px] font-semibold leading-4 text-white">
          {unreadCount > 99 ? "99+" : unreadCount}
        </span>
      ) : null}
    </Link>
  );
}
