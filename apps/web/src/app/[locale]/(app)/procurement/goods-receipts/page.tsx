import type { Metadata } from "next";
import { getTranslations } from "next-intl/server";
import { PageHeader } from "@/components/shell/page-header";
import { ProcurementNav } from "@/features/purchase-orders/components/procurement-nav";
import { GoodsReceiptsList } from "@/features/goods-receipts/goods-receipts-list";

export const instant = false;
export const metadata: Metadata = { title: "Goods Receipts" };

export default async function GoodsReceiptsPage() {
  const t = await getTranslations("procurementHome");
  const nav = await getTranslations("nav");
  return (
    <>
      <ProcurementNav />
      <PageHeader
        title={t("goodsReceiptsTitle")}
        subtitle={t("goodsReceiptsSubtitle")}
        breadcrumbs={[
          { label: nav("home"), href: "/dashboard" },
          { label: nav("procurement"), href: "/procurement" },
          { label: t("goodsReceiptsTitle") },
        ]}
      />
      <GoodsReceiptsList />
    </>
  );
}
