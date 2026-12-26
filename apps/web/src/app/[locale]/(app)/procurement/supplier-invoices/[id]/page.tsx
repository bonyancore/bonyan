import type { Metadata } from "next";
import { getTranslations } from "next-intl/server";
import { PageHeader } from "@/components/shell/page-header";
import { ProcurementNav } from "@/features/purchase-orders/components/procurement-nav";
import { SupplierInvoiceDetail } from "@/features/supplier-invoices/supplier-invoice-detail";

export const instant = false;
export const metadata: Metadata = { title: "Supplier Invoice" };

export default async function SupplierInvoiceDetailPage({ params }: PageProps<"/[locale]/procurement/supplier-invoices/[id]">) {
  const { id } = await params;
  const t = await getTranslations("procurementHome");
  const nav = await getTranslations("nav");
  return (
    <>
      <ProcurementNav />
      <PageHeader
        title={t("supplierInvoicesTitle")}
        subtitle={undefined}
        breadcrumbs={[
          { label: nav("home"), href: "/dashboard" },
          { label: nav("procurement"), href: "/procurement" },
          { label: t("supplierInvoicesTitle"), href: "/procurement/supplier-invoices" },
          { label: id },
        ]}
      />
      <SupplierInvoiceDetail id={id} />
    </>
  );
}
