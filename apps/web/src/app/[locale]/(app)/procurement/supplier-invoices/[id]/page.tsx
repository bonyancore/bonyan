import type { Metadata } from "next";
import { getTranslations } from "next-intl/server";
import { PageHeader } from "@/components/shell/page-header";
import { ProcurementNav } from "@/features/purchase-orders/components/procurement-nav";
import { SupplierInvoiceDetail } from "@/features/supplier-invoices/supplier-invoice-detail";

export const instant = false;
export async function generateMetadata(): Promise<Metadata> {
  const t = await getTranslations("procurementHome");
  return { title: t("supplierInvoicesTitle") };
}

export default async function SupplierInvoiceDetailPage({ params }: PageProps<"/[locale]/procurement/supplier-invoices/[id]">) {
  const { id } = await params;
  const t = await getTranslations("procurementHome");
  return (
    <>
      <ProcurementNav />
      <PageHeader title={t("supplierInvoicesTitle")} subtitle={id} />
      <SupplierInvoiceDetail id={id} />
    </>
  );
}
