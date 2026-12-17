import { Suspense } from "react";
import { RequirePermission } from "@/features/auth/guard";
import { ProcurementNav } from "@/features/purchase-orders/components/procurement-nav";
import { PurchaseRequestCreateForm } from "@/features/purchase-requests/components/purchase-request-create-form";

export const instant = false;

export default async function EditPurchaseRequestPage({
  params,
}: {
  params: Promise<{ id: string }>;
}) {
  const { id } = await params;
  return (
    <>
      <ProcurementNav />
      <Suspense fallback={null}>
        <RequirePermission permission="procurement.purchase_request.create">
          <PurchaseRequestCreateForm requestId={id} />
        </RequirePermission>
      </Suspense>
    </>
  );
}
