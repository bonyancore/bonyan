import type { Metadata } from "next";
import { getTranslations } from "next-intl/server";
import { PageHeader } from "@/components/shell/page-header";
import { ProcurementNav } from "@/features/purchase-orders/components/procurement-nav";
import { PaymentBatchesList } from "@/features/payment-batches/payment-batches-list";

export const instant = false;
export async function generateMetadata(): Promise<Metadata> {
  const t = await getTranslations("procurementHome");
  return { title: t("paymentBatchesTitle") };
}

export default async function PaymentBatchesPage() {
  const t = await getTranslations("procurementHome");
  return (
    <>
      <ProcurementNav />
      <PageHeader title={t("paymentBatchesTitle")} subtitle={t("paymentBatchesSubtitle")} />
      <PaymentBatchesList />
    </>
  );
}
