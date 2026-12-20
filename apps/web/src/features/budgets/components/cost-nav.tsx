"use client";

import { useTranslations } from "next-intl";
import { ModuleTabs } from "@/components/shell/module-tabs";

export function CostNav() {
  const t = useTranslations("costNav");

  return (
    <ModuleTabs
      label={t("tabsLabel")}
      items={[
        { href: "/cost/budgets", label: t("tabBudgets") },
        { href: "/cost/financials", label: t("tabFinancials") },
        { href: "/cost/ledger", label: t("tabLedger") },
        { href: "/cost/periods", label: t("tabPeriods") },
        { href: "/cost/earned-value", label: t("tabEarnedValue") },
        { href: "/reporting/exceptions", label: t("tabExceptions") },
      ]}
    />
  );
}
