import { notFound } from "next/navigation";
import { Suspense } from "react";
import { RequirePermission } from "@/features/auth/guard";
import { PurchaseOrderReconciliation } from "@/features/purchase-orders/components/purchase-order-reconciliation";

export const instant = false;

export default async function PurchaseOrderReconciliationPage({ params }: { params: Promise<{ id: string }> }) {
  const { id } = await params;
  if (!id) notFound();

  return (
    <Suspense fallback={null}>
      <RequirePermission permission="procurement.purchase_order.view">
        <PurchaseOrderReconciliation orderId={id} />
      </RequirePermission>
    </Suspense>
  );
}