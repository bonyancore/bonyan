"use client";

import { useTranslations } from "next-intl";
import { ModuleTabs } from "@/components/shell/module-tabs";

export function ProcurementNav() {
  const t = useTranslations("procurementHome");

  return (
    <ModuleTabs
      label={t("tabsLabel")}
      items={[
        { href: "/procurement", label: t("tabOverview"), exact: true },
        { href: "/procurement/purchase-orders", label: t("tabPurchaseOrders") },
      ]}
    />
  );
}
