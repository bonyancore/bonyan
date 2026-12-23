import { Suspense } from "react";
import { RequirePermission } from "@/features/auth/guard";
import { GuaranteeDetail } from "@/features/contracts/components/guarantee-detail";

export const instant = false;

export default async function GuaranteeDetailPage({ params }: { params: Promise<{ id: string }> }) {
  const { id } = await params;
  return (
    <Suspense fallback={null}>
      <RequirePermission permission="contracts.guarantee.view">
        <GuaranteeDetail id={id} />
      </RequirePermission>
    </Suspense>
  );
}
