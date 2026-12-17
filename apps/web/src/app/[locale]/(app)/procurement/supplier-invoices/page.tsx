import type { Metadata } from "next";
import { getTranslations } from "next-intl/server";
import { PageHeader } from "@/components/shell/page-header";
import { ProcurementNav } from "@/features/purchase-orders/components/procurement-nav";
import { SupplierInvoicesList } from "@/features/supplier-invoices/supplier-invoices-list";

export const instant = false;
export async function generateMetadata(): Promise<Metadata> {
  const t = await getTranslations("procurementHome");
  return { title: t("supplierInvoicesTitle") };
}

export default async function SupplierInvoicesPage() {
  const t = await getTranslations("procurementHome");
  return (
    <>
      <ProcurementNav />
      <PageHeader title={t("supplierInvoicesTitle")} subtitle={t("supplierInvoicesSubtitle")} />
      <SupplierInvoicesList />
    </>
  );
}
