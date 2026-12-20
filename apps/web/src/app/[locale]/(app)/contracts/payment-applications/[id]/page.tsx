import { Suspense } from "react";
import { RequirePermission } from "@/features/auth/guard";
import { PaymentApplicationDetail } from "@/features/contracts/components/payment-application-detail";

export const instant = false;

export default async function PaymentApplicationDetailPage({ params }: { params: Promise<{ id: string }> }) {
  const { id } = await params;
  return (
    <Suspense fallback={null}>
      <RequirePermission permission="contracts.payment_application.view">
        <PaymentApplicationDetail id={id} />
      </RequirePermission>
    </Suspense>
  );
}
