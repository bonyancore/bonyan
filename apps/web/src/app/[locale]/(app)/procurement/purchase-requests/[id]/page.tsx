import { Suspense } from "react";
import type { Metadata } from "next";
import { getTranslations } from "next-intl/server";
import { PageHeader } from "@/components/shell/page-header";
import { ProcurementNav } from "@/features/purchase-orders/components/procurement-nav";
import { RequirePermission } from "@/features/auth/guard";
import { PurchaseRequestDetail } from "@/features/purchase-requests/components/purchase-request-detail";

export const instant = false;
export const metadata: Metadata = { title: "Purchase Request" };

export default async function PurchaseRequestDetailPage({
  params,
}: PageProps<"/[locale]/procurement/purchase-requests/[id]">) {
  const { id } = await params;
  const t = await getTranslations("purchaseRequests");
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
          { label: t("title"), href: "/procurement/purchase-requests" },
          { label: id },
        ]}
      />
      <Suspense fallback={null}>
        <RequirePermission permission="procurement.purchase_request.view">
          <PurchaseRequestDetail requestId={id} />
        </RequirePermission>
      </Suspense>
    </>
  );
}
