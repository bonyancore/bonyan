import type { Metadata } from "next";
import { getTranslations } from "next-intl/server";
import { PageHeader } from "@/components/shell/page-header";
import { ProcurementNav } from "@/features/purchase-orders/components/procurement-nav";
import { SuppliersList } from "@/features/suppliers/suppliers-list";

export const instant = false;
export const metadata: Metadata = { title: "Suppliers" };

export default async function SuppliersPage() {
  const t = await getTranslations("suppliers");
  const nav = await getTranslations("nav");
  return (
    <>
      <ProcurementNav />
      <PageHeader
        title={t("title")}
        subtitle={t("subtitle")}
        breadcrumbs={[
          { label: nav("home"), href: "/dashboard" },
          { label: nav("procurement"), href: "/procurement" },
          { label: t("title") },
        ]}
      />
      <SuppliersList />
    </>
  );
}
