import { Suspense } from "react";
import { RequirePermission } from "@/features/auth/guard";
import { PaymentApplicationCreate } from "@/features/contracts/components/payment-application-create";

export const instant = false;

export default function NewPaymentApplicationPage() {
  return (
    <Suspense fallback={null}>
      <RequirePermission permission="contracts.payment_application.create">
        <PaymentApplicationCreate />
      </RequirePermission>
    </Suspense>
  );
}
