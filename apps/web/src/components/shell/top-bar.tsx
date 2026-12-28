"use client";

import { ChevronDown, LogOut, User } from "lucide-react";
import { useLocale, useTranslations } from "next-intl";
import { useEffect, useRef, useState } from "react";
import type { ReactNode } from "react";
import { useToast } from "@/components/ui/toast";
import { LocaleSwitcher } from "@/components/i18n/locale-switcher";
import { NotificationBell } from "@/features/notifications/notification-bell";
import { useActiveProject } from "@/features/projects/active-project";
import type { Locale } from "@/i18n/locales";
import { cn } from "@/lib/utils";
import { OnlineStatus } from "./online-status";
import { CommandMenu } from "./command-menu";
import { useAuth } from "@/features/auth/auth-provider";
import { getUserDisplayName } from "@/features/auth/store";

const segment = "flex flex-col justify-center border-e px-3 py-1.5 sm:px-4";
const label = "text-micro font-medium text-ink-600";
const value = "text-sm font-semibold";

export function TopBar({ dateSlot }: { dateSlot?: ReactNode }) {
  const t = useTranslations("topbar");
  const tNotifications = useTranslations("notifications");
  const locale = useLocale() as Locale;
  const { push } = useToast();
  const { projects, activeProject, activateProject, isSwitching } = useActiveProject();
  const { user, logout } = useAuth();
  const displayName = getUserDisplayName(user, locale);
  const [profileOpen, setProfileOpen] = useState(false);
  const profileRef = useRef<HTMLDivElement>(null);
  useEffect(() => {
    if (!profileOpen) {
      return;
    }
    const clickHandler = (e: MouseEvent) => {
      if (profileRef.current && !profileRef.current.contains(e.target as Node)) {
        setProfileOpen(false);
      }
    };
    const keyHandler = (e: KeyboardEvent) => {
      if (e.key === "Escape") {
        setProfileOpen(false);
      }
    };
    document.addEventListener("mousedown", clickHandler);
    document.addEventListener("keydown", keyHandler);
    return () => {
      document.removeEventListener("mousedown", clickHandler);
      document.removeEventListener("keydown", keyHandler);
    };
  }, [profileOpen]);

  const activeName = activeProject
    ? locale === "ar"
      ? activeProject.nameAr
      : (activeProject.nameEn ?? activeProject.nameAr)
    : t("noProject");

  return (
    <header className="flex min-h-14 items-stretch border-b bg-card">
      <div className={cn(segment, "relative min-w-0 flex-1 items-start text-start sm:max-w-52 sm:flex-none lg:max-w-72")}>
        <span className={label}>{t("project")}</span>
        {projects.length > 1 ? (
          <div className="relative flex items-center gap-1">
            <select
              aria-label={t("selectProject")}
              value={activeProject?.id ?? ""}
              disabled={isSwitching}
              aria-busy={isSwitching}
              onChange={(e) => {
                const nextId = e.target.value;
                void activateProject(nextId).then((ok) => {
                  if (!ok) {
                    push(tNotifications("projectSwitchError"), "danger");
                  }
                });
              }}
              className={cn(
                value,
                "max-w-full cursor-pointer appearance-none truncate bg-transparent pe-5 outline-none disabled:cursor-wait disabled:opacity-60",
              )}
            >
              {projects.map((p) => (
                <option key={p.id} value={p.id}>
                  {locale === "ar" ? p.nameAr : (p.nameEn ?? p.nameAr)}
                </option>
              ))}
            </select>
            <ChevronDown
              size={14}
              aria-hidden
              className="pointer-events-none absolute end-0 top-1/2 -translate-y-1/2"
            />
          </div>
        ) : (
          <span className={cn(value, "flex min-w-0 items-center gap-1 truncate")}>{activeName}</span>
        )}
      </div>
      <CommandMenu
        className={cn(
          "hidden min-w-0 flex-1 items-center border-e px-3 py-1.5 transition-colors hover:bg-hover sm:flex sm:px-4",
        )}
      />
      <div className={cn(segment, "hidden shrink-0 lg:flex")}>
        <span className={label}>{t("code")}</span>
        <span className={cn(value, "num")}>{activeProject?.code ?? "—"}</span>
      </div>
      <div className={cn(segment, "hidden shrink-0 lg:flex")}>
        <span className={label}>{t("date")}</span>
        {dateSlot}
      </div>
      <div className={cn(segment, "hidden shrink-0 xl:flex")}>
        <OnlineStatus />
      </div>
      <div className="flex shrink-0 items-center border-e px-3">
        <NotificationBell />
      </div>
      <div ref={profileRef} className="relative flex shrink-0 items-center border-e px-2">
        <button
          type="button"
          aria-haspopup="menu"
          aria-expanded={profileOpen}
          onClick={() => setProfileOpen((v) => !v)}
          className="flex items-center gap-2 rounded-md px-2 py-1.5 text-sm font-medium hover:bg-hover"
        >
          <User size={16} aria-hidden />
          <span className="hidden max-w-40 truncate lg:inline">{displayName || user?.email}</span>
          <ChevronDown size={14} aria-hidden />
        </button>
        {profileOpen ? (
          <div
            role="menu"
            className="absolute end-0 top-full z-50 mt-1 min-w-40 rounded-md border bg-card p-1 shadow-hair"
          >
            <button
              type="button"
              role="menuitem"
              onClick={() => {
                setProfileOpen(false);
                void logout();
              }}
              className="flex w-full items-center gap-2 rounded px-3 py-2 text-sm hover:bg-hover"
            >
              <LogOut size={14} aria-hidden />
              {t("signOut")}
            </button>
          </div>
        ) : null}
      </div>
      <div className="flex shrink-0 items-center px-3">
        <LocaleSwitcher />
      </div>
    </header>
  );
}
