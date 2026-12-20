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
        { href: "/procurement/rfqs", label: t("tabRfqs") },
        { href: "/procurement/purchase-requests", label: t("tabPurchaseRequests") },
        { href: "/procurement/purchase-orders", label: t("tabPurchaseOrders") },
        { href: "/procurement/goods-receipts", label: t("tabGoodsReceipts") },
        { href: "/procurement/return-notes", label: t("tabReturnNotes") },
        { href: "/procurement/supplier-invoices", label: t("tabSupplierInvoices") },
        { href: "/procurement/payment-batches", label: t("tabPaymentBatches") },
        { href: "/procurement/suppliers", label: t("tabSuppliers") },
      ]}
    />
  );
}
