"use client";

import { useTranslations } from "next-intl";
import { ModuleTabs } from "@/components/shell/module-tabs";

export function SiteNav() {
  const t = useTranslations("siteNav");

  return (
    <ModuleTabs
      label={t("tabsLabel")}
      items={[
        { href: "/site", label: t("tabOverview"), exact: true },
        { href: "/site/requests", label: t("tabRequests") },
        { href: "/site/daily-reports", label: t("tabDailyReports") },
        { href: "/site/progress", label: t("tabProgress") },
        { href: "/site/schedule", label: t("tabSchedule") },
        { href: "/site/settings", label: t("tabSettings") },
      ]}
    />
  );
}
