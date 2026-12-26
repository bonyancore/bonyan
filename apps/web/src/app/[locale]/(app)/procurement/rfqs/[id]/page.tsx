import { Suspense } from "react";
import type { Metadata } from "next";
import { getTranslations } from "next-intl/server";
import { PageHeader } from "@/components/shell/page-header";
import { RequirePermission } from "@/features/auth/guard";
import { ProcurementNav } from "@/features/purchase-orders/components/procurement-nav";
import { RfqDetail } from "@/features/rfqs/components/rfq-detail";

export const instant = false;
export const metadata: Metadata = { title: "RFQ" };

export default async function RfqDetailPage({
  params,
}: PageProps<"/[locale]/procurement/rfqs/[id]">) {
  const { id } = await params;
  const t = await getTranslations("rfqs");
  const nav = await getTranslations("nav");

  return (
    <>
      <ProcurementNav />
      <PageHeader
        title={t("detailTitle")}
        subtitle={undefined}
        breadcrumbs={[
          { label: nav("home"), href: "/dashboard" },
          { label: nav("procurement"), href: "/procurement" },
          { label: t("title"), href: "/procurement/rfqs" },
          { label: id },
        ]}
      />
      <Suspense fallback={null}>
        <RequirePermission permission="procurement.rfq.view">
          <RfqDetail rfqId={id} />
        </RequirePermission>
      </Suspense>
    </>
  );
}
