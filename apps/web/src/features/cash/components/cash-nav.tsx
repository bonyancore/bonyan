"use client";

import { useTranslations } from "next-intl";
import { ModuleTabs } from "@/components/shell/module-tabs";

export function CashNav() {
  const t = useTranslations("cashNav");

  return (
    <ModuleTabs
      label={t("tabsLabel")}
      items={[
        { href: "/cash/receivables", label: t("tabReceivables") },
        { href: "/cash/payables", label: t("tabPayables") },
        { href: "/cash/forecast", label: t("tabForecast") },
      ]}
    />
  );
}
