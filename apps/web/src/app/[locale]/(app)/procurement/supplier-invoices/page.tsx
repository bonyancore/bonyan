import type { Metadata } from "next";
import { getTranslations } from "next-intl/server";
import { PageHeader } from "@/components/shell/page-header";
import { ProcurementNav } from "@/features/purchase-orders/components/procurement-nav";
import { SupplierInvoicesList } from "@/features/supplier-invoices/supplier-invoices-list";

export const instant = false;
export const metadata: Metadata = { title: "Supplier Invoices" };

export default async function SupplierInvoicesPage() {
  const t = await getTranslations("procurementHome");
  const nav = await getTranslations("nav");
  return (
    <>
      <ProcurementNav />
      <PageHeader
        title={t("supplierInvoicesTitle")}
        subtitle={t("supplierInvoicesSubtitle")}
        breadcrumbs={[
          { label: nav("home"), href: "/dashboard" },
          { label: nav("procurement"), href: "/procurement" },
          { label: t("supplierInvoicesTitle") },
        ]}
      />
      <SupplierInvoicesList />
    </>
  );
}
