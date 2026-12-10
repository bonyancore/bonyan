"use client";

import { useTranslations } from "next-intl";
import { ModuleTabs } from "@/components/shell/module-tabs";
import { systemTabs } from "@/config/navigation";
import { hasPermission, useEffectivePermissions } from "@/features/authorization";

export function SystemTabsNav() {
  const t = useTranslations("system");
  const permissions = useEffectivePermissions();

  const items = systemTabs
    .filter((tab) => !tab.permission || hasPermission(permissions, tab.permission))
    .map(({ slug, key }) => ({
      href: `/system/${slug}`,
      label: t(key),
    }));

  return <ModuleTabs label={t("tabsLabel")} items={items} />;
}
