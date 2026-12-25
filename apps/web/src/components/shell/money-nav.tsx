"use client";

import { useTranslations } from "next-intl";
import { ModuleTabs } from "@/components/shell/module-tabs";

export function MoneyNav() {
  const t = useTranslations("moneyHub");

  return (
    <ModuleTabs
      label={t("tabsLabel")}
      items={[
        { href: "/money", label: t("tabFlow"), exact: true },
        { href: "/cost/financials", label: t("tabCost") },
        { href: "/cash/forecast", label: t("tabCash") },
        { href: "/contracts", label: t("tabContracts") },
        { href: "/contracts/payment-applications", label: t("tabPaymentApps") },
        { href: "/cash/receivables", label: t("tabReceivables") },
        { href: "/reporting/exceptions", label: t("tabReports") },
      ]}
    />
  );
}
