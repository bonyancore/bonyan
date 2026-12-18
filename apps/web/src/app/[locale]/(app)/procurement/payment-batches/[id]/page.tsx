import type { Metadata } from "next";
import { getTranslations } from "next-intl/server";
import { PageHeader } from "@/components/shell/page-header";
import { ProcurementNav } from "@/features/purchase-orders/components/procurement-nav";
import { PaymentBatchDetail } from "@/features/payment-batches/payment-batch-detail";

export const instant = false;
export const metadata: Metadata = { title: "Payment Batch" };

export default async function PaymentBatchDetailPage({ params }: PageProps<"/[locale]/procurement/payment-batches/[id]">) {
  const { id } = await params;
  const t = await getTranslations("procurementHome");
  const nav = await getTranslations("nav");
  return (
    <>
      <ProcurementNav />
      <PageHeader
        title={t("paymentBatchTitle")}
        subtitle={t("paymentBatchSubtitle")}
        breadcrumbs={[
          { label: nav("home"), href: "/dashboard" },
          { label: nav("procurement"), href: "/procurement" },
          { label: t("paymentBatchesTitle"), href: "/procurement/payment-batches" },
          { label: id },
        ]}
      />
      <PaymentBatchDetail batchId={id} />
    </>
  );
}
