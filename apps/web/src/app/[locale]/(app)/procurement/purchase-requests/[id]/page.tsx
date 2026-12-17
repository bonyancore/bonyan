import { Suspense } from "react";
import type { Metadata } from "next";
import { getTranslations } from "next-intl/server";
import { PageHeader } from "@/components/shell/page-header";
import { ProcurementNav } from "@/features/purchase-orders/components/procurement-nav";
import { RequirePermission } from "@/features/auth/guard";
import { PurchaseRequestDetail } from "@/features/purchase-requests/components/purchase-request-detail";

export const instant = false;
export async function generateMetadata(): Promise<Metadata> {
  const t = await getTranslations("purchaseRequests");
  return { title: t("detailTitle") };
}

export default async function PurchaseRequestDetailPage({
  params,
}: PageProps<"/[locale]/procurement/purchase-requests/[id]">) {
  const { id } = await params;
  const t = await getTranslations("purchaseRequests");
  return (
    <>
      <ProcurementNav />
      <PageHeader title={t("detailTitle")} subtitle={id} />
      <Suspense fallback={null}>
        <RequirePermission permission="procurement.purchase_request.view">
          <PurchaseRequestDetail requestId={id} />
        </RequirePermission>
      </Suspense>
    </>
  );
}
