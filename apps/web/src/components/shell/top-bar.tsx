"use client";

import { ChevronDown } from "lucide-react";
import { useLocale, useTranslations } from "next-intl";
import type { ReactNode } from "react";
import { LocaleSwitcher } from "@/components/i18n/locale-switcher";
import { NotificationBell } from "@/features/notifications/notification-bell";
import { useActiveProject } from "@/features/projects/active-project";
import type { Locale } from "@/i18n/locales";
import { cn } from "@/lib/utils";
import { OnlineStatus } from "./online-status";
import { SearchBox } from "./search-box";

const segment = "flex flex-col justify-center border-e px-3 py-1.5 sm:px-5";
const label = "text-micro font-medium text-ink-600";
const value = "text-sm font-semibold";

export function TopBar({ dateSlot }: { dateSlot?: ReactNode }) {
  const t = useTranslations("topbar");
  const locale = useLocale() as Locale;
  const { projects, activeProject, setActiveProjectId } = useActiveProject();

  const activeName = activeProject
    ? locale === "ar"
      ? activeProject.nameAr
      : (activeProject.nameEn ?? activeProject.nameAr)
    : t("noProject");

  return (
    <header className="flex min-h-14 items-stretch border-b bg-card">
      <div className={cn(segment, "relative min-w-0 flex-1 items-start text-start transition-colors hover:bg-accent lg:flex-none")}>
        <span className={label}>{t("project")}</span>
        {projects.length > 1 ? (
          <div className="relative flex items-center gap-1">
            <select
              aria-label={t("selectProject")}
              value={activeProject?.id ?? ""}
              onChange={(e) => setActiveProjectId(e.target.value)}
              className={cn(
                value,
                "cursor-pointer appearance-none bg-transparent pe-5 outline-none",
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
          <span className={cn(value, "flex items-center gap-1")}>{activeName}</span>
        )}
      </div>
      <SearchBox className={cn(segment, "hidden sm:flex")} />
      <span className="flex-1" />
      <div className={cn(segment, "hidden lg:flex")}>
        <span className={label}>{t("code")}</span>
        <span className={cn(value, "num")}>{activeProject?.code ?? "—"}</span>
      </div>
      <div className={cn(segment, "hidden sm:flex")}>
        <span className={label}>{t("date")}</span>
        {dateSlot}
      </div>
      <div className={cn(segment, "hidden xl:flex")}>
        <OnlineStatus />
      </div>
      <div className="flex items-center gap-2 px-3">
        <NotificationBell />
      </div>
      <div className="flex items-center px-3 sm:px-5">
        <LocaleSwitcher />
      </div>
    </header>
  );
}
