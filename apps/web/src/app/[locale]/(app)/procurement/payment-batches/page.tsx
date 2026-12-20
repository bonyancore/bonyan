import type { Metadata } from "next";
import { getTranslations } from "next-intl/server";
import { PageHeader } from "@/components/shell/page-header";
import { ProcurementNav } from "@/features/purchase-orders/components/procurement-nav";
import { PaymentBatchesList } from "@/features/payment-batches/payment-batches-list";

export const instant = false;
export const metadata: Metadata = { title: "Payment Batches" };

export default async function PaymentBatchesPage() {
  const t = await getTranslations("procurementHome");
  const nav = await getTranslations("nav");
  return (
    <>
      <ProcurementNav />
      <PageHeader
        title={t("paymentBatchesTitle")}
        subtitle={t("paymentBatchesSubtitle")}
        breadcrumbs={[
          { label: nav("home"), href: "/dashboard" },
          { label: nav("procurement"), href: "/procurement" },
          { label: t("paymentBatchesTitle") },
        ]}
      />
      <PaymentBatchesList />
    </>
  );
}
