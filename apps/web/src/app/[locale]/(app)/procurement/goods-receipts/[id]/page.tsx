import type { Metadata } from "next";
import { getTranslations } from "next-intl/server";
import { PageHeader } from "@/components/shell/page-header";
import { ProcurementNav } from "@/features/purchase-orders/components/procurement-nav";
import { GoodsReceiptDetail } from "@/features/goods-receipts/goods-receipt-detail";

export const instant = false;
export async function generateMetadata(): Promise<Metadata> {
  const t = await getTranslations("procurementHome");
  return { title: t("goodsReceiptsTitle") };
}

export default async function GoodsReceiptDetailPage({ params }: PageProps<"/[locale]/procurement/goods-receipts/[id]">) {
  const { id } = await params;
  const t = await getTranslations("procurementHome");
  return (
    <>
      <ProcurementNav />
      <PageHeader title={t("goodsReceiptsTitle")} subtitle={id} />
      <GoodsReceiptDetail id={id} />
    </>
  );
}
