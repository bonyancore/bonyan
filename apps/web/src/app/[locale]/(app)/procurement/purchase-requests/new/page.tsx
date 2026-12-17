import { Suspense } from "react";
import type { Metadata } from "next";
import { getTranslations } from "next-intl/server";
import { RequirePermission } from "@/features/auth/guard";
import { ProcurementNav } from "@/features/purchase-orders/components/procurement-nav";
import { PurchaseRequestCreateForm } from "@/features/purchase-requests/components/purchase-request-create-form";

export const instant = false;
export async function generateMetadata(): Promise<Metadata> {
  const t = await getTranslations("purchaseRequests");
  return { title: t("createTitle") };
}

export default function NewPurchaseRequestPage() {
  return (
    <>
      <ProcurementNav />
      <Suspense fallback={null}>
        <RequirePermission permission="procurement.purchase_request.create">
          <PurchaseRequestCreateForm />
        </RequirePermission>
      </Suspense>
    </>
  );
}
