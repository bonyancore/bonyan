"use client";

import { useTranslations } from "next-intl";
import { ModuleTabs } from "@/components/shell/module-tabs";
import { systemTabs } from "@/config/navigation";
import { useAuth } from "@/features/auth/auth-provider";

export function SystemTabsNav() {
  const t = useTranslations("system");
  const { can } = useAuth();

  const items = systemTabs
    .filter((tab) => !tab.hidden)
    .filter((tab) =>
      !tab.permission ||
      (Array.isArray(tab.permission)
                  ? tab.permission.some((p) => can(p as string))
        : can(tab.permission as string)),
    )
    .map(({ slug, key }) => ({
      href: `/system/${slug}`,
      label: t(key),
    }));

  return <ModuleTabs label={t("tabsLabel")} items={items} />;
}
