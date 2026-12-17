import type { Metadata } from "next";
import { getTranslations } from "next-intl/server";
import { PageHeader } from "@/components/shell/page-header";
import { ProcurementNav } from "@/features/purchase-orders/components/procurement-nav";
import { SuppliersList } from "@/features/suppliers/suppliers-list";

export const instant = false;
export async function generateMetadata(): Promise<Metadata> {
  const t = await getTranslations("suppliers");
  return { title: t("title") };
}

export default async function SuppliersPage() {
  const t = await getTranslations("suppliers");
  return (
    <>
      <ProcurementNav />
      <PageHeader title={t("title")} subtitle={t("subtitle")} />
      <SuppliersList />
    </>
  );
}
