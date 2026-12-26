import type { Metadata } from "next";
import { getTranslations } from "next-intl/server";
import { PageHeader } from "@/components/shell/page-header";
import { ProcurementNav } from "@/features/purchase-orders/components/procurement-nav";
import { GoodsReceiptDetail } from "@/features/goods-receipts/goods-receipt-detail";

export const instant = false;
export const metadata: Metadata = { title: "Goods Receipt" };

export default async function GoodsReceiptDetailPage({ params }: PageProps<"/[locale]/procurement/goods-receipts/[id]">) {
  const { id } = await params;
  const t = await getTranslations("procurementHome");
  const nav = await getTranslations("nav");
  return (
    <>
      <ProcurementNav />
      <PageHeader
        title={t("goodsReceiptsTitle")}
        subtitle={undefined}
        breadcrumbs={[
          { label: nav("home"), href: "/dashboard" },
          { label: nav("procurement"), href: "/procurement" },
          { label: t("goodsReceiptsTitle"), href: "/procurement/goods-receipts" },
          { label: id },
        ]}
      />
      <GoodsReceiptDetail id={id} />
    </>
  );
}
