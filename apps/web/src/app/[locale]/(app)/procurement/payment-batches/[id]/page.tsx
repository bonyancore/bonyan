import type { Metadata } from "next";
import { getTranslations } from "next-intl/server";
import { PageHeader } from "@/components/shell/page-header";
import { ProcurementNav } from "@/features/purchase-orders/components/procurement-nav";
import { PaymentBatchDetail } from "@/features/payment-batches/payment-batch-detail";

export const instant = false;
export async function generateMetadata(): Promise<Metadata> {
  const t = await getTranslations("procurementHome");
  return { title: t("paymentBatchTitle") };
}

export default async function PaymentBatchDetailPage({ params }: PageProps<"/[locale]/procurement/payment-batches/[id]">) {
  const { id } = await params;
  const t = await getTranslations("procurementHome");
  return (
    <>
      <ProcurementNav />
      <PageHeader title={t("paymentBatchTitle")} subtitle={t("paymentBatchSubtitle")} />
      <PaymentBatchDetail batchId={id} />
    </>
  );
}
